using System.Collections.Frozen;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Services.Schools;
using MarketOurs.WebAPI.Controllers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace MarketOurs.WebAPI.Schools;

/// <summary>标记以路由 slug 选择学校的新版控制器。</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class SchoolRouteAttribute : Attribute
{
    /// <summary>筹备中的学校仅对接受定向管理员邀请开放。</summary>
    public bool AllowDraft { get; init; }
}

/// <summary>标记不绑定学校的平台或账号控制器；访问校内数据会直接失败。</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class PlatformRouteAttribute : Attribute;

public static class SchoolHttpContextExtensions
{
    /// <summary>本次请求由路由解析出的学校。</summary>
    public static SchoolDirectoryEntry RequireSchool(this HttpContext http) =>
        http.Features.Get<SchoolDirectoryEntry>() ?? throw new SchoolContextMissingException("没有学校上下文");

    public static string RequireSessionId(this System.Security.Claims.ClaimsPrincipal user) =>
        user.FindFirst(DataAPI.Services.Accounts.SessionClaims.SessionId)?.Value ?? throw new AuthException(ErrorCode.Unauthorized, "未授权");

    public static SchoolActor RequireActor(this ISchoolContextAccessor accessor) =>
        accessor.Actor ?? throw new AuthException(ErrorCode.Unauthorized, "请先登录本校");
}

/// <summary>
/// 在认证之前按端点确定本次请求的学校。学校只来自路由模板中的 slug；
/// 请求体、查询参数、Header 与客户端偏好都不参与，也没有默认学校。
/// </summary>
public sealed class SchoolResolutionMiddleware(RequestDelegate next)
{
    public const string RoutePrefix = "v2/s/{slug}/";

    /// <summary>
    /// 旧版无校入口白名单，固定对应 xauat。新增控制器不会自动加入；
    /// 平台控制器（缓存、日志、IP 黑名单）不绑定学校，访问校内数据会直接失败。
    /// </summary>
    public static readonly FrozenSet<Type> LegacyXauatControllers = new[]
    {
        typeof(AdminController), typeof(AuthController), typeof(CommentController), typeof(FileController),
        typeof(FollowController), typeof(NotificationController), typeof(PostController), typeof(PostTagController),
        typeof(ReportController), typeof(TeacherCommentController), typeof(UserController)
    }.ToFrozenSet();

    public async Task InvokeAsync(HttpContext http, ISchoolContextAccessor accessor, ISchoolDirectory directory)
    {
        var endpoint = http.GetEndpoint();
        if (endpoint?.Metadata.GetMetadata<SchoolRouteAttribute>() is { } route)
        {
            var slug = http.GetRouteValue("slug") as string;
            var school = string.IsNullOrEmpty(slug) ? null : await directory.FindBySlugAsync(slug, http.RequestAborted);
            Measure(http, school);
            switch (school?.Status)
            {
                case SchoolStatus.Pilot or SchoolStatus.Active:
                case SchoolStatus.Draft when route.AllowDraft:
                    http.Features.Set(school);
                    accessor.Bind(SchoolContext.FromDirectory(school));
                    await RequireQuotaAsync(http, school);
                    break;
                case SchoolStatus.Suspended:
                    throw new BusinessException(ErrorCode.SchoolSuspended, "该学校已暂停服务", 403, null);
                default: // 未知、筹备中与已归档的学校不区分，避免暴露目录
                    throw new ResourceAccessException(ErrorCode.SchoolNotFound, "学校不存在或未开放");
            }
        }
        else if (endpoint?.Metadata.GetMetadata<ControllerActionDescriptor>() is { } action &&
                 LegacyXauatControllers.Contains(action.ControllerTypeInfo.AsType()))
        {
            accessor.Bind(SchoolContext.LegacyXauat);
            await GuardLegacyAsync(http, action, await directory.FindByIdAsync(XauatSchool.Id, http.RequestAborted));
        }

        await next(http);
    }

    /// <summary>旧入口同样服从 xauat 的当前状态与可见范围；平台策略端点除外。</summary>
    private static async Task GuardLegacyAsync(HttpContext http, ControllerActionDescriptor action, SchoolDirectoryEntry? school)
    {
        Measure(http, school);
        if (school == null || http.GetEndpoint()!.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => SchoolPolicies.IsPlatform(a.Policy))) return;
        if (school.Status is not (SchoolStatus.Active or SchoolStatus.Pilot))
            throw new BusinessException(ErrorCode.SchoolSuspended, "该学校已暂停服务", 403, null);
        await RequireQuotaAsync(http, school);
        var type = action.ControllerTypeInfo.AsType();
        // 登录、注册与注册头像不属于校内内容。
        if (school.ReadPolicy == SchoolReadPolicy.Public || type == typeof(AuthController) || type == typeof(FileController)) return;
        if (!(await http.AuthenticateAsync()).Succeeded) throw new AuthException(ErrorCode.Unauthorized, "请先登录本校");
    }

    private static async Task RequireQuotaAsync(HttpContext http, SchoolDirectoryEntry school)
    {
        if (http.RequestServices.GetService<SchoolQuotaService>() is not { } quota || await quota.TryRequestAsync(school)) return;
        http.Response.Headers.RetryAfter = "60";
        throw new BusinessException(ErrorCode.TooManyRequests, "本校请求过多，请稍后再试", 429, null);
    }

    /// <summary>响应完成后按学校、动作与结果计数。未知学校合并为一个标签，避免无限增长。</summary>
    private static void Measure(HttpContext http, SchoolDirectoryEntry? school)
    {
        if (http.RequestServices.GetService<SchoolTraffic>() is not { } traffic) return;
        var action = http.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        var name = action == null ? "other" : $"{action.ControllerName}.{action.ActionName}";
        http.Response.OnCompleted(() =>
        {
            traffic.Record(school?.Id ?? "unknown", name, http.Response.StatusCode);
            return Task.CompletedTask;
        });
    }
}
