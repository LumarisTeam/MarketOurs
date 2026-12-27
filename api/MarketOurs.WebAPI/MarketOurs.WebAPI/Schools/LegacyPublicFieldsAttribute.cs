using System.Collections;
using MarketOurs.Data.DTOs;
using MarketOurs.WebAPI.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Security.Claims;

namespace MarketOurs.WebAPI.Schools;

/// <summary>旧接口保留字段结构，但审核备注与审核人只对作者本人和本校管理员有值。</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class LegacyPublicFieldsAttribute : Attribute, IResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        var user = context.HttpContext.User;
        if (user.IsInRole("Admin") || context.Result is not ObjectResult { Value: { } value }) return;
        var data = value.GetType().GetProperty(nameof(ApiResponse<object>.Data))?.GetValue(value);
        Clear(data, user.FindFirstValue(ClaimTypes.NameIdentifier));
    }

    public void OnResultExecuted(ResultExecutedContext context) { }

    private static void Clear(object? data, string? memberId)
    {
        switch (data)
        {
            case PostDto post when post.UserId != memberId:
                (post.AiReason, post.AiReviewedOn, post.ReviewedOn, post.ReviewedBy) = (null, null, null, null);
                break;
            case TeacherCommentItem item when item.UserId != memberId:
                (item.AiReason, item.AiReviewedOn, item.ReviewedOn, item.ReviewedBy) = (null, null, null, null);
                break;
            case CommentDto comment:
                if (comment.UserId != memberId)
                    (comment.AiReason, comment.AiReviewedOn, comment.ReviewedOn, comment.ReviewedBy) = (null, null, null, null);
                Clear(comment.RepliedComments, memberId);
                break;
            case PagedResultDto<PostDto> posts: Clear(posts.Items, memberId); break;
            case PagedResultDto<CommentDto> comments: Clear(comments.Items, memberId); break;
            case PagedResultDto<TeacherCommentItem> reviews: Clear(reviews.Items, memberId); break;
            case IEnumerable list and not string:
                foreach (var item in list) Clear(item, memberId);
                break;
        }
    }
}
