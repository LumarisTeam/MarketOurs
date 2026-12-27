using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Services.Accounts;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MarketOurs.WebAPI.Schools;

public enum SchoolFeature { TeacherReviews, HotList }

/// <summary>功能关闭时，接口、搜索与列表一并视为不存在；在读取任何缓存之前核对。</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireSchoolFeatureAttribute(SchoolFeature feature) : Attribute, IAsyncResourceFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var features = await context.HttpContext.RequestServices.GetRequiredService<ISchoolFeatureReader>()
            .GetAsync(context.HttpContext.RequestAborted);
        var enabled = feature switch
        {
            SchoolFeature.TeacherReviews => features.TeacherReviews,
            SchoolFeature.HotList => features.HotList,
            _ => false
        };
        if (!enabled) throw new ResourceAccessException(ErrorCode.SchoolFeatureDisabled, "本校未启用该功能");
        await next();
    }
}
