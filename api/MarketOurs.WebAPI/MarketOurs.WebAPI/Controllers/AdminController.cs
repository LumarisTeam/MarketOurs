using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.DTOs;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Services;
using MarketOurs.WebAPI.Schools;

namespace MarketOurs.WebAPI.Controllers;

[ApiController]
[Route("[controller]")]
[Authorize(Roles = "Admin")]
public class AdminController(
    IAdminService adminService, ISchoolMembershipStore members, ISchoolContextAccessor school) : ControllerBase
{
    [HttpGet("overview")]
    public async Task<ActionResult<ApiResponse<AdminOverviewDto>>> GetOverview()
    {
        var overview = await adminService.GetOverviewAsync();
        // 日志与黑名单是全平台数据，校管理员不可见。
        (overview.TotalLogs, overview.ErrorLogs, overview.BlacklistHits, overview.CacheHits) = (0, 0, 0, 0);
        return Ok(ApiResponse<AdminOverviewDto>.Success(overview, "获取管理概览成功"));
    }

    /// <summary>
    /// 冻结或恢复本校成员。旧入口的管理员是校管理员，只能改变成员状态，不能停用平台账号。
    /// </summary>
    [HttpPut("users/{id}/status")]
    public async Task<ActionResult<ApiResponse<UserDto>>> UpdateUserStatus(string id,
        [FromBody] UpdateUserStatusRequest request)
    {
        var member = await members.SetSuspendedAsync(school.RequireActor(), school.Current!.SchoolId!, id, !request.IsActive,
            "legacy-admin", HttpContext.TraceIdentifier, HttpContext.RequestAborted);
        return Ok(ApiResponse<UserDto>.Success(new UserDto
        {
            Id = member.Id, Name = member.Name, Avatar = member.Avatar, CreatedAt = member.JoinedAt,
            Role = member.Role == SchoolMemberRole.SchoolAdmin ? "Admin" : "User", IsActive = member.Status == SchoolMemberStatus.Active
        }, "更新用户状态成功"));
    }
}
