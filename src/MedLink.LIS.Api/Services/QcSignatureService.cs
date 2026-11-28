// Електронні підписи співробітників у документах якості (FR-GAP-042): ПІБ, посада, час, значення підпису, хеш знімка документа.
// Без КЕП — для внутрішніх документів (протоколи ВКЯ, звіти невизначеності/Sigma, раунди ЗОЯ, зіставність, валідація методик, журнали).
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class QcSignRequest
{
    public string DocumentType { get; set; } = "";
    public string DocumentId { get; set; } = "";
    /// <summary>PERFORMED | REVIEWED | APPROVED (типово PERFORMED).</summary>
    public string? Meaning { get; set; }
    public string? Comment { get; set; }
}

public sealed class QcSignatureService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;

    public QcSignatureService(LisDbContext db, IAuditService audit, ICurrentEmployee current) { _db = db; _audit = audit; _current = current; }

    public static string Hash(object? snapshot)
    {
        var text = snapshot as string ?? JsonSerializer.Serialize(snapshot);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text ?? ""))).ToLowerInvariant();
    }

    /// <summary>Підпис поточного співробітника (без збереження — у транзакції виклику). Повторний підпис з тим самим значенням тим самим співробітником не дублюється.</summary>
    public async Task<LabQcSignature> SignAsync(string documentType, string documentId, string meaning, object? snapshot, string? comment = null)
    {
        if (!QcSignatureDocuments.All.Contains(documentType)) throw ValidationException.Field("documentType", "Невідомий тип документа: " + documentType);
        if (!QcSignatureDocuments.Meanings.Contains(meaning)) throw ValidationException.Field("meaning", "Значення підпису: PERFORMED, REVIEWED або APPROVED");
        if (string.IsNullOrWhiteSpace(_current.EmployeeId)) throw new ForbiddenSignatureException();
        var existing = _db.QcSignatures.Local.FirstOrDefault(s => s.DocumentType == documentType && s.DocumentId == documentId && s.EmployeeId == _current.EmployeeId && s.Meaning == meaning)
            ?? await _db.QcSignatures.FirstOrDefaultAsync(s => s.DocumentType == documentType && s.DocumentId == documentId && s.EmployeeId == _current.EmployeeId && s.Meaning == meaning);
        if (existing != null) return existing;
        var employee = await _db.Employees.AsNoTracking().Include(e => e.LabSettings).FirstOrDefaultAsync(e => e.Id == _current.EmployeeId);
        var role = (employee?.LabRoles.Count > 0 ? employee.LabRoles : _current.LabRoles).FirstOrDefault(); // FB: кілька лабораторних ролей — у підписі перша
        var sig = new LabQcSignature
        {
            DocumentType = documentType, DocumentId = documentId, Meaning = meaning, EmployeeId = _current.EmployeeId,
            FullName = employee?.Caption ?? _current.FullName ?? _current.EmployeeId,
            Position = employee?.LabSettings?.PositionName ?? RoleCaption(role),
            LabRole = role, SignedAt = DateTime.UtcNow, ContentHash = Hash(snapshot), Comment = comment
        };
        _db.QcSignatures.Add(sig);
        _audit.Log("SIGN", "lab_qc_signature", sig.Id, null, new { documentType, documentId, meaning, sig.FullName, sig.Position, sig.ContentHash });
        return sig;
    }

    public async Task<List<LabQcSignature>> ListAsync(string documentType, string documentId) =>
        await _db.QcSignatures.AsNoTracking().Where(s => s.DocumentType == documentType && s.DocumentId == documentId).OrderBy(s => s.SignedAt).ToListAsync();

    /// <summary>Рядок підпису для друкованого протоколу.</summary>
    public static string Line(LabQcSignature s) =>
        $"{QcSignatureDocuments.MeaningLabel(s.Meaning)}: {s.FullName}" + (string.IsNullOrEmpty(s.Position) ? "" : $", {s.Position}") + $", {s.SignedAt:dd.MM.yyyy HH:mm} UTC (ел. підпис, SHA-256 {s.ContentHash[..12]}…)";

    public static string? RoleCaption(string? role) => role switch
    {
        "LAB_ADMIN" => "Адміністратор лабораторії", "LAB_DOCTOR" => "Лікар-лаборант", "LAB_TECHNICIAN" => "Фельдшер-лаборант",
        "PHLEBOTOMIST" => "Медсестра пункту забору", "REGISTRAR" => "Реєстратор", "COURIER" => "Кур'єр", "LOGISTICS_MAN" => "Логіст",
        "PATHOLOGIST" => "Лікар-патологоанатом", "HISTOTECHNICIAN" => "Лаборант-гістолог", "SENIOR_NURSE" => "Старша медсестра",
        "PATHOLOGY_REGISTRAR" => "Реєстратор прийому патоморфології", "FINANCIER" => "Фінансист",
        "LAB_HEAD" => "Завідувач лабораторії", "QUALITY_MANAGER" => "Менеджер якості", "BACTERIOLOGIST" => "Лікар-бактеріолог", "AUDITOR" => "Аудитор", _ => role
    };
}

public sealed class ForbiddenSignatureException : LisException
{
    public ForbiddenSignatureException() : base(403, "Підпис неможливий", "Підписати документ може лише ідентифікований співробітник") { }
}
