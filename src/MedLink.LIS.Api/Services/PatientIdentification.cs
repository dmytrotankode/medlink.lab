// Ідентифікація пацієнта при заборі за двома ідентифікаторами (FR-GAP-002, ISO 15189 7.2.6):
// ПІБ + дата народження (NAME_DOB, звіряється з карткою) або ПІБ + документ (NAME_DOCUMENT). Спосіб фіксується в пробі.
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;

namespace MedLink.LIS.Api.Services;

public static class PatientIdentification
{
    public const string NameDob = "NAME_DOB", NameDocument = "NAME_DOCUMENT";
    public static readonly string[] Methods = { NameDob, NameDocument };

    /// <summary>Перевіряє ідентифікацію з чек-листа забору; повертає спосіб або null (не вказано й налаштування не вимагає).</summary>
    public static string? Verify(CollectChecklist? checklist, OrdPatient? patient, bool required)
    {
        var method = checklist?.IdMethod?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(method))
        {
            if (required) throw ValidationException.Field("checklist.idMethod", "Ідентифікуйте пацієнта за двома ідентифікаторами: ПІБ + дата народження (NAME_DOB) або ПІБ + документ (NAME_DOCUMENT)");
            return null;
        }
        if (!Methods.Contains(method)) throw ValidationException.Field("checklist.idMethod", "Спосіб ідентифікації: NAME_DOB або NAME_DOCUMENT");
        if (method == NameDob)
        {
            if (checklist!.BirthDate == null) throw ValidationException.Field("checklist.birthDate", "Вкажіть дату народження, яку назвав пацієнт");
            if (patient?.Birthday is { } bd && bd.Date != checklist.BirthDate.Value.Date)
                throw new ConflictException("Дата народження, названа пацієнтом, не збігається з карткою — забір зупинено до з'ясування особи пацієнта") { Code = "PATIENT_ID_MISMATCH" };
        }
        else if (string.IsNullOrWhiteSpace(checklist!.DocumentType) || string.IsNullOrWhiteSpace(checklist.DocumentNumber))
            throw ValidationException.Field("checklist.documentNumber", "Вкажіть тип і номер документа, за яким ідентифіковано пацієнта");
        return method;
    }
}
