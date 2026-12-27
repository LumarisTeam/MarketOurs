using System.Net;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Background;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;

namespace MarketOurs.Test.Integration;

/// <summary>
/// Supplies dependencies missing from legacy hand-built integration fixtures. Every
/// external service here is explicitly offline; real database/Redis registrations
/// and existing fixture-specific mocks remain untouched.
/// </summary>
internal static class OfflineLegacyTestDependencies
{
    public static void AddOfflineLegacyTestDependencies(this IServiceCollection services)
    {
        if (services.Any(item => item.ServiceType == typeof(IUserService)) ||
            services.Any(item => item.ServiceType == typeof(ILoginService)))
        {
            services.TryAddSingleton<ISmsService>(_ => new OfflineSmsService());
            services.TryAddSingleton(new SmsConfig
            {
                Signature = "SyntheticIntegrationTest",
                Endpoint = "invalid.invalid"
            });
        }

        if (services.Any(item => item.ServiceType == typeof(ILoginService)))
            services.TryAddSingleton(new JwtConfig());

        if (services.Any(item => item.ServiceType == typeof(IPostService)))
        {
            // Upload keys use the fixture's existing real cache and ephemeral Redis,
            // never a production registration. Storage is intentionally strict:
            // unexpected external uploads/deletes fail instead of fabricating success.
            services.TryAddScoped<UploadKeyService>();
            services.TryAddSingleton<IStorageService>(_ => new Mock<IStorageService>(MockBehavior.Strict).Object);
        }

        if (services.Any(item => item.ServiceType == typeof(IPostService)) ||
            services.Any(item => item.ServiceType == typeof(ICommentService)))
        {
            services.TryAddSingleton<IIpLocationService>(_ => new OfflineIpLocationService());
            services.TryAddSingleton<IHttpContextAccessor>(_ =>
            {
                var accessor = new Mock<IHttpContextAccessor>(MockBehavior.Strict);
                accessor.SetupGet(value => value.HttpContext).Returns((HttpContext?)null);
                return accessor.Object;
            });
        }

        if (services.Any(item => item.ServiceType == typeof(ICommentService)))
            services.TryAddSingleton<NotificationMessageQueue>();

        services.AddLegacyXauatScope();
    }

    /// <summary>这些用例验证旧版入口，对应生产中固定 xauat 的白名单作用域。</summary>
    public static void AddLegacyXauatScope(this IServiceCollection services) =>
        services.TryAddScoped<ISchoolContextAccessor>(_ =>
        {
            var school = new SchoolContextAccessor();
            school.Bind(SchoolContext.LegacyXauat);
            return school;
        });

    private sealed class OfflineSmsService : ISmsService
    {
        public async Task<SmsResponse> RequestAsync(string action, SmsModel data)
        {
            // The phone-only reset fixture really sends this request. Model the
            // provider response in memory, with no HTTP client, credentials or I/O.
            if (action != "sms.message.send" || data is not UniSmsModel message ||
                string.IsNullOrWhiteSpace(message.To) || message.Signature != "SyntheticIntegrationTest" ||
                message.TemplateId != "pub_verif_ttl3" || !message.TemplateData.ContainsKey("code") ||
                !message.TemplateData.ContainsKey("ttl"))
                throw new InvalidOperationException("Unexpected synthetic SMS request.");

            using var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"code":"0","message":"OK","data":{}}""")
            };
            return await UniResponse.CreateAsync(response);
        }
    }

    private sealed class OfflineIpLocationService : IIpLocationService
    {
        public string GetClientIpAndLocation(HttpContext context, out string? ip)
        {
            ip = null;
            return "未知";
        }
    }
}
