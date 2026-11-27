// Пакет 3.6. Права: MailCardsRead (перегляд), MailCardsProcess (опитування, статус, направлення), MailCardsReply (відповідь), EhealthPartyMapManage (ручне зіставлення, персона).
// FR-TND-020: пошта й РМК; FR-TND-037: пам'ять зіставлення лікаря/організації з е-направлення, створення персони в ЄСОЗ через MedLink
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class MailCardUpdateRequest { public string? Status { get; set; } public string? AssigneeId { get; set; } public string? PayerId { get; set; } public string? Note { get; set; } }
public sealed class MailReplyRequest { public string? Subject { get; set; } public string Body { get; set; } = ""; }
public sealed class MailCreateOrderRequest { public string AttachmentId { get; set; } = ""; public MisReferralRequest Referral { get; set; } = new(); }
public sealed class PartyMapRequest { public string Kind { get; set; } = ""; public string EhealthId { get; set; } = ""; public string LocalId { get; set; } = ""; public string? Name { get; set; } }

public sealed class MailController : LisControllerBase
{
    private readonly MailCardService _svc;
    public MailController(MailCardService svc) => _svc = svc;

    /// <summary>Реєстр РМК вхідних листів лабораторної скриньки.</summary>
    [OperationRight(nameof(ApplicationOperations.MailCardsRead))]
    [HttpGet("mail/cards")]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] string? search) => Ok(await _svc.ListAsync(status, search));
    [OperationRight(nameof(ApplicationOperations.MailCardsRead))]
    [HttpGet("mail/cards/{id}")]
    public async Task<IActionResult> Get(string id) => Ok(await _svc.GetAsync(id));
    [OperationRight(nameof(ApplicationOperations.MailCardsProcess))]
    [HttpPut("mail/cards/{id}")]
    public async Task<IActionResult> Update(string id, [FromBody] MailCardUpdateRequest r) => Ok(await _svc.UpdateAsync(id, r.Status, r.AssigneeId, r.PayerId, r.Note));
    [OperationRight(nameof(ApplicationOperations.MailCardsRead))]
    [HttpGet("mail/cards/{id}/attachments/{attachmentId}")]
    public async Task<IActionResult> Attachment(string id, string attachmentId)
    {
        var a = await _svc.AttachmentAsync(id, attachmentId);
        return File(a.Content, a.ContentType, a.FileName);
    }
    /// <summary>Прочитати скриньку (IMAP) і створити РМК за новими листами.</summary>
    [OperationRight(nameof(ApplicationOperations.MailCardsProcess))]
    [HttpPost("mail/poll")]
    public async Task<IActionResult> Poll(CancellationToken ct) => Ok(await _svc.PollAsync(ct));
    /// <summary>Створити направлення з вкладеного файлу картки.</summary>
    [OperationRight(nameof(ApplicationOperations.MailCardsProcess))]
    [HttpPost("mail/cards/{id}/create-order")]
    public async Task<IActionResult> CreateOrder(string id, [FromBody] MailCreateOrderRequest r, [FromServices] MisReferralService referrals) => StatusCode(201, await _svc.CreateOrderAsync(id, r.AttachmentId, r.Referral, referrals));
    [OperationRight(nameof(ApplicationOperations.MailCardsReply))]
    [HttpPost("mail/cards/{id}/reply")]
    public async Task<IActionResult> Reply(string id, [FromBody] MailReplyRequest r) => Ok(await _svc.ReplyAsync(id, r.Subject, r.Body));
}

public sealed class EhealthPartyController : LisControllerBase
{
    private readonly EhealthPartyService _svc;
    public EhealthPartyController(EhealthPartyService svc) => _svc = svc;

    [OperationRight(nameof(ApplicationOperations.ReferralsRead))]
    [HttpGet("ehealth/party-map")]
    public async Task<IActionResult> List([FromQuery] string? kind) => Ok(await _svc.ListAsync(kind));
    [OperationRight(nameof(ApplicationOperations.ReferralsRead))]
    [HttpGet("ehealth/party-map/resolve")]
    public async Task<IActionResult> Resolve([FromQuery] string kind, [FromQuery] string? ehealthId, [FromQuery] string? name) => Ok(await _svc.ResolveAsync(kind, ehealthId, name));
    [OperationRight(nameof(ApplicationOperations.EhealthPartyMapManage))]
    [HttpPut("ehealth/party-map")]
    public async Task<IActionResult> Remember([FromBody] PartyMapRequest r) => Ok(await _svc.RememberAsync(r.Kind, r.EhealthId, r.LocalId, r.Name));
    [OperationRight(nameof(ApplicationOperations.EhealthPartyMapManage))]
    [HttpDelete("ehealth/party-map/{id}")]
    public async Task<IActionResult> Delete(string id) { await _svc.DeleteAsync(id); return NoContent(); }
    /// <summary>Створити персону пацієнта в ЄСОЗ через MedLink, якщо її там немає (самозвернення).</summary>
    [OperationRight(nameof(ApplicationOperations.EhealthPartyMapManage))]
    [HttpPost("ehealth/persons/ensure")]
    public async Task<IActionResult> EnsurePerson([FromBody] EnsurePersonRequest r) => Ok(await _svc.EnsurePersonAsync(r.PatientId));
}

public sealed class EnsurePersonRequest { public string PatientId { get; set; } = ""; }
