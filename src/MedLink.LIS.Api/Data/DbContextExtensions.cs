using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data;

public static class DbContextExtensions
{
    public const string UserSetting = "app.user_id";
    public const string ConnectorApiKeyHashSetting = "app.connector_api_key_hash";
    public const string ConnectorInstallKeySetting = "app.connector_install_key";
    public const string VerifyTokenSetting = "app.verify_token";
    public const string TenantEnumerationSetting = "app.tenant_enumeration";
    public const string QueueAccessCodeSetting = "app.queue_access_code";
    public const string PartnerKeyHashSetting = "app.partner_key_hash";
    public const string PortalPatientSetting = "app.portal_patient_id";
    private const string LookupSavepoint = "lis_lookup";
    private const string TenantSavepoint = "lis_tenant";

    public static Task<TResult> RunAsUserAsync<TResult>(this LisDbContext db, string identityUserId, Func<Task<TResult>> query, CancellationToken ct = default)
        => RunAsLookupAsync(db, UserSetting, identityUserId, query, ct);

    public static Task<TResult> RunAsConnectorApiKeyHashAsync<TResult>(this LisDbContext db, string apiKeyHash, Func<Task<TResult>> query, CancellationToken ct = default)
        => RunAsLookupAsync(db, ConnectorApiKeyHashSetting, apiKeyHash, query, ct);

    public static Task<TResult> RunAsConnectorInstallKeyAsync<TResult>(this LisDbContext db, string installKey, Func<Task<TResult>> query, CancellationToken ct = default)
        => RunAsLookupAsync(db, ConnectorInstallKeySetting, installKey, query, ct);

    public static Task<TResult> RunAsVerifyTokenAsync<TResult>(this LisDbContext db, string verifyToken, Func<Task<TResult>> query, CancellationToken ct = default)
        => RunAsLookupAsync(db, VerifyTokenSetting, verifyToken, query, ct);

    public static Task<TResult> RunAsQueueAccessCodeAsync<TResult>(this LisDbContext db, string accessCode, Func<Task<TResult>> query, CancellationToken ct = default)
        => RunAsLookupAsync(db, QueueAccessCodeSetting, accessCode, query, ct);

    public static Task<TResult> RunAsPartnerKeyHashAsync<TResult>(this LisDbContext db, string keyHash, Func<Task<TResult>> query, CancellationToken ct = default)
        => RunAsLookupAsync(db, PartnerKeyHashSetting, keyHash, query, ct);

    public static Task<TResult> RunAsPortalPatientAsync<TResult>(this LisDbContext db, string patientId, Func<Task<TResult>> query, CancellationToken ct = default)
        => RunAsLookupAsync(db, PortalPatientSetting, patientId, query, ct);

    public static Task<TResult> RunAsTenantEnumerationAsync<TResult>(this LisDbContext db, Func<Task<TResult>> query, CancellationToken ct = default)
        => RunAsLookupAsync(db, TenantEnumerationSetting, "on", query, ct);

    private static async Task<TResult> RunAsLookupAsync<TResult>(LisDbContext db, string setting, string value, Func<Task<TResult>> query, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is { } current)
        {
            await current.CreateSavepointAsync(LookupSavepoint, ct);
            try
            {
                await SetLocalAsync(db, TenantSession.TenantSetting, "", ct);
                await SetLocalAsync(db, setting, value, ct);
                return await query();
            }
            finally
            {
                await current.RollbackToSavepointAsync(LookupSavepoint, CancellationToken.None);
            }
        }
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await SetLocalAsync(db, TenantSession.TenantSetting, "", ct);
        await SetLocalAsync(db, setting, value, ct);
        var result = await query();
        await transaction.CommitAsync(CancellationToken.None);
        return result;
    }

    public static async Task RunInTenantAsync(this LisDbContext db, Func<Task> action, CancellationToken ct = default)
    {
        var tenantId = TenantIds.Require(db.Tenant.TenantId);
        if (db.Database.CurrentTransaction is { } current)
        {
            var previous = await CurrentSettingAsync(db, TenantSession.TenantSetting, ct);
            if (previous == tenantId)
            {
                await action();
                return;
            }
            await current.CreateSavepointAsync(TenantSavepoint, ct);
            try
            {
                await SetLocalAsync(db, TenantSession.TenantSetting, tenantId, ct);
                await action();
            }
            catch
            {
                await current.RollbackToSavepointAsync(TenantSavepoint, CancellationToken.None);
                throw;
            }
            await current.ReleaseSavepointAsync(TenantSavepoint, ct);
            await SetLocalAsync(db, TenantSession.TenantSetting, previous, ct);
            return;
        }
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await action();
        await transaction.CommitAsync(CancellationToken.None);
    }

    public static async Task<TResult> RunInTenantAsync<TResult>(this LisDbContext db, Func<Task<TResult>> action, CancellationToken ct = default)
    {
        TResult result = default!;
        await db.RunInTenantAsync(async () => { result = await action(); }, ct);
        return result;
    }

    public static async Task RunAsTenantAsync(this LisDbContext db, string tenantId, Func<Task> action, CancellationToken ct = default)
    {
        using var tenant = db.Tenant.RunAs(tenantId);
        using var division = db.Division.RunAs(null);
        await db.RunInTenantAsync(action, ct);
    }

    public static async Task<TResult> RunAsTenantAsync<TResult>(this LisDbContext db, string tenantId, Func<Task<TResult>> action, CancellationToken ct = default)
    {
        using var tenant = db.Tenant.RunAs(tenantId);
        using var division = db.Division.RunAs(null);
        return await db.RunInTenantAsync(action, ct);
    }

    public static async Task<LabSettings?> LabSettingsAsync(this LisDbContext db)
    {
        var settings = await db.Settings.AsNoTracking().FirstOrDefaultAsync();
        if (settings == null) return null;
        var requisites = await db.Requisites.AsNoTracking().FirstOrDefaultAsync();
        if (requisites != null)
        {
            settings.Name = requisites.LegalName; settings.Edrpou = requisites.Edrpou; settings.Address = requisites.Address; settings.Phone = requisites.Phone;
            settings.Email = requisites.Email; settings.LicenseNumber = requisites.LicenseNumber; settings.LogoBase64 = requisites.LogoUrl;
        }
        var tenant = await db.TenantSettings.AsNoTracking().Select(t => new { t.ReportLanguage, t.EhealthClientId, t.EhealthLegalEntityId }).FirstOrDefaultAsync();
        if (!string.IsNullOrWhiteSpace(tenant?.ReportLanguage)) settings.ReportLanguage = tenant.ReportLanguage;
        settings.EhealthClientId = tenant?.EhealthClientId;
        settings.EhealthLegalEntityId = tenant?.EhealthLegalEntityId;
        return settings;
    }

    public static async Task<string> EnumRecordIdAsync(this LisDbContext db, string enumType, string code) =>
        await db.EnumRecords.AsNoTracking().Where(r => r.EnumType == enumType && r.Code == code).Select(r => r.Id).SingleOrDefaultAsync()
        ?? throw new InvalidOperationException($"cmn_enum_record {enumType}/{code} не знайдено");

    public static async Task<string> ReferralCategoryIdAsync(this LisDbContext db, string code) =>
        await db.ReferralCategories.AsNoTracking().Where(c => c.Code == code).Select(c => c.Id).SingleOrDefaultAsync()
        ?? throw new InvalidOperationException($"ehe_medical_referral_category {code} не знайдено");

    public static async Task<int> NextIdentityIdAsync(this LisDbContext db, string table) =>
        await db.Database.SqlQueryRaw<int>("SELECT nextval(pg_get_serial_sequence({0}, 'id'))::int AS \"Value\"", table).SingleAsync();

    private static Task SetLocalAsync(LisDbContext db, string setting, string value, CancellationToken ct) =>
        db.Database.ExecuteSqlRawAsync("SELECT set_config({0}, {1}, true)", new object[] { setting, value }, ct);

    private static Task<string> CurrentSettingAsync(LisDbContext db, string setting, CancellationToken ct) =>
        db.Database.SqlQueryRaw<string>("SELECT coalesce(current_setting({0}, true), '') AS \"Value\"", setting).SingleAsync(ct);
}
