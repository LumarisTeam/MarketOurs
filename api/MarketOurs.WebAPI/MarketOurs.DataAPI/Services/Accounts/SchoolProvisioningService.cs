using System.Security.Cryptography;

using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Exceptions;
using Microsoft.Extensions.Logging;

using MarketOurs.DataAPI.Services.Storage;

namespace MarketOurs.DataAPI.Services.Accounts;

/// <summary>学校文件存储的准备与核验。</summary>
public interface ISchoolStorageProvisioner
{
    /// <summary>检查存储可用并准备 schools/{SchoolId}/ 前缀；失败抛出异常。可重复执行。</summary>
    Task PrepareAsync(string schoolId, CancellationToken ct);

    /// <summary>核验匿名与外校无法访问私有原图、缩略图和直链。</summary>
    Task<PrivateStorageReadiness> VerifyPrivateAccessAsync(string schoolId, CancellationToken ct);
}

/// <summary>
/// 按实际部署的私有存储逐校核验：写入一个探针对象，确认可经应用读回、匿名直链不可达，再删除。
/// 每次进入 Pilot 或 Active 都重新执行；存储未配置、位于公开目录或结果不明时一律视为未就绪。
/// </summary>
public sealed class PrivateStorageProvisioner(IPrivateObjectStore storage, ILogger<PrivateStorageProvisioner> logger) : ISchoolStorageProvisioner
{
    public async Task PrepareAsync(string schoolId, CancellationToken ct)
    {
        var key = Probe(schoolId);
        await SaveProbeAsync(key, ct);
        if (!await storage.DeleteAsync(key, ct)) throw new InvalidOperationException("storage probe could not be removed");
    }

    public async Task<PrivateStorageReadiness> VerifyPrivateAccessAsync(string schoolId, CancellationToken ct)
    {
        var key = Probe(schoolId);
        try
        {
            await SaveProbeAsync(key, ct);
            try
            {
                await using (var stream = await storage.OpenAsync(key, ct))
                {
                    if (stream == null) return new PrivateStorageReadiness(false, "探针对象无法读回");
                    using var reader = new StreamReader(stream);
                    if (await reader.ReadToEndAsync(ct) != "probe") return new PrivateStorageReadiness(false, "探针对象内容不符");
                }

                return await storage.FindPublicExposureAsync(key, ct) is { } exposure
                    ? new PrivateStorageReadiness(false, exposure)
                    : new PrivateStorageReadiness(true, "private-object-verified");
            }
            finally
            {
                await storage.DeleteAsync(key, CancellationToken.None);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Private storage verification failed for school {SchoolId}", schoolId);
            return new PrivateStorageReadiness(false, ex is BusinessException ? ex.Message : $"私有存储核验失败：{ex.GetType().Name}");
        }
    }

    private static string Probe(string schoolId) => $"schools/{schoolId}/probe/{Guid.NewGuid():N}.txt";

    private async Task SaveProbeAsync(string key, CancellationToken ct)
    {
        using var probe = new MemoryStream("probe"u8.ToArray());
        await storage.SaveAsync(key, probe, "text/plain", ct);
    }
}

public interface ISchoolProvisioningService
{
    Task<ProvisioningView> InitializeAsync(PlatformCommand command, string schoolId, string templateId, int expectedVersion, CancellationToken ct = default);
    Task<PlatformSchoolView> PilotAsync(PlatformCommand command, string schoolId, int expectedVersion, string acceptanceRecord, CancellationToken ct = default);
    Task<PlatformSchoolView> ActivateAsync(PlatformCommand command, string schoolId, int expectedVersion, string acceptanceRecord, CancellationToken ct = default);
    Task<InvitationView> InviteAdminAsync(PlatformCommand command, string schoolId, string email, DateTime expiresAt, CancellationToken ct = default);
}

/// <summary>
/// 开校编排：模板在数据库事务内一次写入，外部存储检查在事务外执行。
/// 任一步失败学校保持 Draft 并记录重试位置；再次执行只补未完成的步骤。
/// </summary>
public sealed class SchoolProvisioningService(
    IPlatformSchoolStore schools,
    ISchoolStorageProvisioner storage,
    IEmailService email,
    ILogger<SchoolProvisioningService> logger) : ISchoolProvisioningService
{
    public async Task<ProvisioningView> InitializeAsync(PlatformCommand command, string schoolId, string templateId,
        int expectedVersion, CancellationToken ct = default)
    {
        var template = SchoolTemplate.Find(templateId) ?? throw new BusinessException(ErrorCode.ParameterValidationFailed, "未知模板", 400, null);
        var operation = await schools.BeginProvisioningAsync(command, schoolId, template, expectedVersion, ct);
        // 幂等重放：操作已经结束或正由原请求执行，直接返回其进度。
        if (operation.Status != SchoolProvisioningStatus.Running || operation.UpdatedAt != operation.CreatedAt) return operation;

        var step = "template";
        try
        {
            await schools.ApplyTemplateAsync(operation.OperationId, template, ct);
            step = "storage";
            await storage.PrepareAsync(schoolId, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "School {SchoolId} provisioning failed at {Step}", schoolId, step);
            // 只对外保存错误类别；即使请求已取消也要落下失败位置。
            return await schools.FinishProvisioningAsync(operation.OperationId, step, $"{step}: {ex.GetType().Name}", CancellationToken.None);
        }

        return await schools.FinishProvisioningAsync(operation.OperationId, null, null, CancellationToken.None);
    }

    public Task<PlatformSchoolView> PilotAsync(PlatformCommand command, string schoolId, int expectedVersion, string acceptanceRecord, CancellationToken ct = default) =>
        OpenAsync(command, schoolId, SchoolStatus.Pilot, expectedVersion, acceptanceRecord, ct);

    public Task<PlatformSchoolView> ActivateAsync(PlatformCommand command, string schoolId, int expectedVersion, string acceptanceRecord, CancellationToken ct = default) =>
        OpenAsync(command, schoolId, SchoolStatus.Active, expectedVersion, acceptanceRecord, ct);

    private async Task<PlatformSchoolView> OpenAsync(PlatformCommand command, string schoolId, SchoolStatus target, int expectedVersion, string record, CancellationToken ct) =>
        await schools.TransitionAsync(command, schoolId, target, expectedVersion, record, resume: false,
            await storage.VerifyPrivateAccessAsync(schoolId, ct), ct);

    public async Task<InvitationView> InviteAdminAsync(PlatformCommand command, string schoolId, string address, DateTime expiresAt, CancellationToken ct = default)
    {
        var recipient = SchoolDigests.NormalizeContact(address);
        if (!System.Net.Mail.MailAddress.TryCreate(recipient, out var parsed) || parsed.Address != recipient)
            throw new BusinessException(ErrorCode.ParameterFormatError, "邮箱格式无效", 400, null);
        var school = await schools.GetAsync(schoolId, ct);
        var code = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        var (invitation, created) = await schools.CreateAdminInvitationAsync(command, schoolId, recipient, expiresAt, code, ct);
        if (!created) return invitation;
        // 邀请已提交后才发送；失败时平台重新签发，未送达的邀请到期自动失效。
        if (!await email.SendEmailWithTemplateAsync(recipient, "MarketOurs - 校管理员邀请", EmailTemplates.AdminInvitation, new { school = school.Name, code }))
            throw new BusinessException(ErrorCode.EmailSendFailed, "邀请已建立但邮件发送失败，请重新签发", 502, null);
        return invitation;
    }
}
