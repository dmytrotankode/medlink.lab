// Політика верифікації лабораторії (рішення 1 наради з ХОКЛ 04.12.2026): режим OFF / PRECHECK / FULL, групові дії, хто верифікує.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class VerificationPolicyService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;

    public VerificationPolicyService(LisDbContext db, IAuditService audit, ICurrentEmployee current) { _db = db; _audit = audit; _current = current; }

    /// <summary>Ефективний режим лабораторії (з урахуванням призупинення).</summary>
    public static string EffectiveMode(LabSettings? s) => VerificationPolicy.EffectiveMode(s?.AutoverifyMode, s?.AutoverifySuspended ?? false);

    public static VerificationSettingsDto ToDto(LabSettings s) => new()
    {
        AutoverifyMode = AutoverifyModes.Normalize(s.AutoverifyMode), Suspended = s.AutoverifySuspended, SuspendReason = s.AutoverifySuspendReason, SuspendedAt = s.AutoverifySuspendedAt,
        AbnormalInGroup = GroupPolicies.Normalize(s.VerifyAbnormalInGroup), ManualInGroup = GroupPolicies.Normalize(s.VerifyManualInGroup), CleanOrdersBulk = s.VerifyCleanOrdersBulk,
        SelfPolicy = AllowPolicy(s.VerifySelfPolicy), OwnCorrection = AllowPolicy(s.VerifyOwnCorrection), RequireDoctorVerification = s.RequireDoctorVerification
    };

    private static string AllowPolicy(string? v) => string.Equals(v?.Trim(), "FORBID", StringComparison.OrdinalIgnoreCase) ? "FORBID" : "ALLOW_MARKED";

    public async Task<VerificationSettingsDto> GetAsync() => ToDto(await _db.LabSettingsAsync() ?? new LabSettings());

    public async Task<VerificationSettingsDto> UpdateAsync(VerificationSettingsDto req)
    {
        var mode = AutoverifyModes.All.FirstOrDefault(m => string.Equals(m, req.AutoverifyMode?.Trim(), StringComparison.OrdinalIgnoreCase))
                   ?? throw ValidationException.Field("autoverifyMode", "Режим автоверифікації: OFF, PRECHECK або FULL");
        var s = await _db.Settings.FirstOrDefaultAsync();
        if (s == null) { s = new LabSettings(); _db.Settings.Add(s); }
        var before = ToDto(s);
        var modeChanged = before.AutoverifyMode != mode;
        var suspendChanged = before.Suspended != req.Suspended;
        if ((modeChanged || suspendChanged) && string.IsNullOrWhiteSpace(req.Reason))
            throw ValidationException.Field("reason", "Вкажіть причину зміни режиму автоверифікації");
        var reason = req.Reason?.Trim();
        if (reason is { Length: > 512 }) reason = reason[..512];

        s.AutoverifyMode = mode;
        if (suspendChanged)
        {
            s.AutoverifySuspended = req.Suspended;
            s.AutoverifySuspendedAt = req.Suspended ? DateTime.UtcNow : null;
            s.AutoverifySuspendedBy = req.Suspended ? _current.EmployeeId : null;
            s.AutoverifySuspendReason = req.Suspended ? reason : null;
        }
        s.VerifyAbnormalInGroup = GroupPolicies.Normalize(req.AbnormalInGroup);
        s.VerifyManualInGroup = GroupPolicies.Normalize(req.ManualInGroup);
        s.VerifyCleanOrdersBulk = req.CleanOrdersBulk;
        s.VerifySelfPolicy = AllowPolicy(req.SelfPolicy);
        s.VerifyOwnCorrection = AllowPolicy(req.OwnCorrection);
        s.RequireDoctorVerification = req.RequireDoctorVerification;
        var after = ToDto(s);
        if (modeChanged) _audit.Log("VERIFICATION_MODE_CHANGED", "lab_settings", s.Id, new { autoverifyMode = before.AutoverifyMode }, new { autoverifyMode = mode }, reason);
        if (suspendChanged) _audit.Log(req.Suspended ? "AUTOVERIFY_SUSPENDED" : "AUTOVERIFY_RESUMED", "lab_settings", s.Id, null, new { scope = "LAB" }, reason);
        if (System.Text.Json.JsonSerializer.Serialize(before) != System.Text.Json.JsonSerializer.Serialize(after))
            _audit.Log("VERIFICATION_SETTINGS_CHANGED", "lab_settings", s.Id, before, after, reason);
        await _db.SaveChangesAsync();
        return after;
    }
}
