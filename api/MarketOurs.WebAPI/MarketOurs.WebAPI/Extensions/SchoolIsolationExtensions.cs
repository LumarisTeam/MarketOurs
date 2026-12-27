using MarketOurs.Data;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Services.Accounts;
using MarketOurs.DataAPI.Services.Background;
using MarketOurs.DataAPI.Services.Schools;
using MarketOurs.DataAPI.Services.Storage;
using MarketOurs.WebAPI.Schools;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MarketOurs.WebAPI.Extensions;

public static class SchoolIsolationExtensions
{
    /// <summary>
    /// 注册学校隔离。原始上下文池只存在于 <see cref="MarketContextPool"/> 中；
    /// 容器中的 IDbContextFactory 是作用域服务，没有绑定学校时拒绝创建会话。
    /// </summary>
    public static IServiceCollection AddSchoolIsolation(this IServiceCollection services,
        Action<IServiceProvider, DbContextOptionsBuilder> configure, int poolSize = 64)
    {
        services.AddSingleton(provider =>
        {
            var builder = new DbContextOptionsBuilder<MarketContext>();
            builder.UseApplicationServiceProvider(provider);
            configure(provider, builder);
            return new MarketContextPool(builder.Options, poolSize);
        });
        services.AddSingleton<ISchoolDirectory, SchoolDirectory>();
        services.AddScoped<ISchoolContextAccessor, SchoolContextAccessor>();
        services.AddScoped<IDbContextFactory<MarketContext>, SchoolDbContextFactory>();
        services.AddScoped<ISchoolViewerResolver, SchoolViewerResolver>();
        services.AddScoped<ISchoolContentService, SchoolContentService>();
        services.AddScoped<ISchoolFeatureReader, SchoolFeatureReader>();

        // 受控流程的专用存储：只有它们能打开平台或跨账号的写会话。
        services.AddSingleton<ISessionStateStore, SessionStateStore>();
        services.AddSingleton<ISchoolEnrollmentStore, SchoolEnrollmentStore>();
        services.AddSingleton<IAccountStore, AccountStore>();
        services.AddSingleton<IPlatformSchoolStore, PlatformSchoolStore>();
        services.AddSingleton(SchoolCreationGate.FromEnvironment());
        services.AddSingleton<ISchoolMembershipStore, SchoolMembershipStore>();
        services.AddSingleton<ITransferStore, TransferStore>();

        services.AddScoped<ISessionService, SessionService>();
        services.AddScoped<IAuthFlowStore, AuthFlowStore>();
        services.AddScoped<IOAuthStateStore, OAuthStateStore>();
        services.AddScoped<ISchoolAuthService, SchoolAuthService>();
        services.AddScoped<ISchoolProvisioningService, SchoolProvisioningService>();
        services.AddScoped<ISchoolStorageProvisioner, PrivateStorageProvisioner>();

        services.AddSingleton<ISchoolEventStore, SchoolEventStore>();
        services.AddSingleton<IDeviceBindingStore, DeviceBindingStore>();
        services.AddScoped<ISchoolCommunityService, SchoolCommunityService>();
        services.AddScoped<IAttachmentService, AttachmentService>();
        services.AddSingleton(SchoolQuotaConfig.FromEnvironment());
        services.AddSingleton<SchoolQuotaFallback>();
        services.AddScoped<SchoolQuotaService>();
        services.AddSingleton<SchoolTraffic>();
        services.AddSingleton<SchoolMonitor>();
        services.TryAddScoped<MarketOurs.DataAPI.Services.ImageProcessingService>();
        services.AddScoped<SchoolEventHandler>();
        services.AddSingleton(PrivateStorageConfig.FromEnvironment());
        services.AddSingleton<IPrivateObjectStore>(provider => provider.GetRequiredService<PrivateStorageConfig>().Provider.ToLowerInvariant() switch
        {
            "local" => ActivatorUtilities.CreateInstance<LocalPrivateObjectStore>(provider),
            "s3" => ActivatorUtilities.CreateInstance<S3PrivateObjectStore>(provider),
            _ => new UnavailablePrivateObjectStore()
        });
        services.AddAuthorizationBuilder();
        services.Configure<AuthorizationOptions>(SchoolPolicies.Configure);
        return services;
    }

    /// <summary>必须位于 UseRouting 之后、UseAuthentication 之前。</summary>
    public static IApplicationBuilder UseSchoolResolution(this IApplicationBuilder app) =>
        app.UseMiddleware<SchoolResolutionMiddleware>();
}
