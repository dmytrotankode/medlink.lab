using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services.Notifications;
using MedLink.LIS.Core.Barcodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MedLink.LIS.Tests.Api.EhealthKit;

namespace MedLink.LIS.Tests.Api;

/// <summary>
/// Оформлені HTML-листи (стиль MedLink): пацієнту «результати готові», код входу до кабінету, ескалація критичного результату завідувачу.
/// Лист — multipart/alternative: текстова частина без змін (за нею відео й поштові клієнти без HTML знаходять посилання та код),
/// HTML — кнопка й QR-код (PNG, вбудований через Content-ID) з тим самим посиланням; конфіденційність — як у ConfidentialPolicy.
/// </summary>
public class HtmlMailApiTests : IClassFixture<NotifyApiFactory>
{
    private const string Lab = "/api/v1/lab";
    // ті самі вирази, якими сценарій відео дістає посилання й код із листа
    private static readonly Regex LinkRx = new(@"посиланням:\s*(https?://[^\s<>""]+)");
    private static readonly Regex CodeRx = new(@"(?:код|Код|code)[^0-9]{0,60}(\d{6})");

    private readonly NotifyApiFactory _f;
    public HtmlMailApiTests(NotifyApiFactory f) => _f = f;
    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private NotificationDispatcher Dispatcher => _f.Services.GetRequiredService<NotificationDispatcher>();

    /// <summary>Текст HTML так, як його показує поштовий клієнт у текстовому вигляді (без тегів, з розкодованими сутностями).</summary>
    private static string Rendered(string html) =>
        WebUtility.HtmlDecode(Regex.Replace(Regex.Replace(html, @"<(title|style)[^>]*>.*?</\1>", " ", RegexOptions.Singleline), "<[^>]+>", " "));

    private static void AssertQr(CapturedHtml h, string expectedUrl)
    {
        Assert.Contains($"src=\"cid:{EmailComposer.QrCid}\"", h.Html);
        var qr = Assert.Single(h.Images, i => i.ContentId == EmailComposer.QrCid);
        Assert.Equal("image/png", qr.MediaType);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, qr.Content.Take(4).ToArray());
        Assert.Equal(QrPng.Render(expectedUrl, 5, 3), qr.Content); // QR кодує саме посилання кнопки
    }

    /// <summary>Значення поля картки листа за назвою («» — поля немає).</summary>
    private static string Cell(string html, string label) =>
        WebUtility.HtmlDecode(Regex.Match(html, ">" + Regex.Escape(label) + "</td><td[^>]*>([^<]*)<").Groups[1].Value);

    private static string ButtonHref(string html) =>
        WebUtility.HtmlDecode(Regex.Match(html, "<a href=\"([^\"]+)\"[^>]*data-role=\"primary-button\"").Groups[1].Value);

    [Fact]
    public void Qr_png_is_a_valid_image_of_the_encoded_size()
    {
        var png = QrPng.Render("https://lab.example.org/portal/x", 4, 2);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png.Take(8).ToArray());
        var size = QrEncoder.Encode("https://lab.example.org/portal/x").GetLength(0);
        var width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
        Assert.Equal((size + 4) * 4, width);
    }

    [Fact]
    public void Header_shows_the_svg_logo_as_png_and_falls_back_to_the_lab_name_without_a_logo()
    {
        const string svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 240 120\"><rect width=\"240\" height=\"120\" rx=\"24\" fill=\"#2f6f9f\"/></svg>";
        var (png, error) = EmailComposer.RasterizeSvg(svg);
        Assert.Null(error);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png.Take(4).ToArray());
        var width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
        var height = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
        Assert.Equal(120, height); // 40 pt при 216 dpi
        Assert.Equal(240, width);  // пропорції viewBox

        var withLogo = new EmailComposer(new EmailBrand("Обласна клінічна лікарня", null, null, "data:image/svg+xml;base64," + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(svg))))
            .Title("Заголовок").Build();
        var logo = Assert.Single(withLogo.Images, i => i.ContentId == EmailComposer.LogoCid);
        Assert.Equal("image/png", logo.ContentType);
        Assert.Contains($"src=\"cid:{EmailComposer.LogoCid}\"", withLogo.Html);
        Assert.Contains("Обласна клінічна лікарня", withLogo.Html);

        // без логотипу або з непридатним — шапка з назвою лабораторії, без зображення
        foreach (var none in new[] { null, "", "data:image/svg+xml;base64,@@@", "data:text/plain;base64,QUJD" })
        {
            var plain = new EmailComposer(new EmailBrand("Обласна клінічна лікарня", null, null, none)).Title("Заголовок").Build();
            Assert.DoesNotContain(plain.Images, i => i.ContentId == EmailComposer.LogoCid);
            Assert.DoesNotContain("cid:" + EmailComposer.LogoCid, plain.Html);
            Assert.Contains("Обласна клінічна лікарня", plain.Html);
        }
    }

    [Fact]
    public async Task Results_ready_mail_has_a_button_and_qr_with_the_portal_link_and_keeps_the_plain_text_part()
    {
        await _f.Db(async db =>
        {
            await db.Notifications.ExecuteDeleteAsync();
            await db.NotifyChannelSettings.ExecuteDeleteAsync();
            var p = await db.Patients.FirstAsync(x => x.Id == Patient);
            p.SubscribedToNotifications = true; p.Email = "html.patient@example.org"; p.Phone = null;
            // логотип у реквізитах — SVG (як на стенді): у листі він має бути PNG
            var req = await db.Requisites.FirstOrDefaultAsync(r => r.TenantId == db.CurrentTenantId);
            if (req == null) db.Requisites.Add(req = new MedLink.LIS.Api.Data.Entities.TnRequisites { TenantId = db.CurrentTenantId });
            req.LegalName = "Обласна клінічна лікарня";
            req.LogoUrl = "data:image/svg+xml;base64," + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(
                "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 120 120\"><rect width=\"120\" height=\"120\" rx=\"24\" fill=\"#2f6f9f\"/></svg>"));
            return await db.SaveChangesAsync();
        });
        await _f.Db(async db =>
        {
            await NotifyQueue.EnqueueAsync(db, Patient, null, NotifyChannels.Email, NotifyTemplates.ResultReady, $"/portal/{Patient}/orders/o1", "html-ready-" + Guid.NewGuid(), DateTime.UtcNow.AddMinutes(-1));
            return await db.SaveChangesAsync();
        });
        _f.Smtp.Sent.Clear();
        await Dispatcher.RunDueAsync(null, default, _f.TenantId);

        var mail = Assert.Single(_f.Smtp.Sent);
        Assert.StartsWith("Результати", mail.Subject);
        // текстова частина: посилання знаходиться тим самим виразом
        var link = LinkRx.Match(mail.Body).Groups[1].Value;
        Assert.StartsWith($"https://lab.example.org/portal/{Patient}/orders/o1?access=", link);

        var h = _f.Smtp.Html[mail];
        Assert.Equal(link, ButtonHref(h.Html));
        Assert.Contains("Переглянути результати", h.Html);
        AssertQr(h, link);
        // і в HTML, як його показує поштовий клієнт, посилання знаходиться тим самим виразом
        Assert.Equal(link, LinkRx.Match(Rendered(h.Html)).Groups[1].Value);
        Assert.Contains("Результати готові", h.Html);
        var logo = Assert.Single(h.Images, i => i.ContentId == EmailComposer.LogoCid);
        Assert.Equal(("image/png", (byte)0x89), (logo.MediaType, logo.Content[0]));
        Assert.Contains($"src=\"cid:{EmailComposer.LogoCid}\"", h.Html);
        Assert.Contains("Обласна клінічна лікарня", h.Html); // назва — з реквізитів, навіть без рядка налаштувань лабораторії
        foreach (var hidden in new[] { "RESULT_READY", "демо", "тест", "MedLink.LIS" }) Assert.DoesNotContain(hidden, h.Html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Portal_code_mail_shows_the_code_prominently_and_both_parts_match_the_code_pattern()
    {
        await _f.Db(async db =>
        {
            await db.NotifyChannelSettings.ExecuteDeleteAsync();
            var p = await db.Patients.FirstAsync(x => x.Id == Patient);
            p.Email = "html.otp@example.org"; p.Phone = null;
            return await db.SaveChangesAsync();
        });
        _f.Smtp.Sent.Clear();
        var sent = await Json(await _f.CreateClient().PostAsJsonAsync($"{Lab}/portal-auth/code", new { contact = "html.otp@example.org" }));
        Assert.Equal("EMAIL", S(sent["channel"]));
        var mail = Assert.Single(_f.Smtp.Sent);
        var code = CodeRx.Match(mail.Body).Groups[1].Value;
        Assert.Equal(6, code.Length);
        var h = _f.Smtp.Html[mail];
        Assert.Matches($"data-role=\"code\"[^>]*>{code}<", h.Html);
        Assert.Equal(code, CodeRx.Match(Rendered(h.Html)).Groups[1].Value);
        Assert.DoesNotContain("<img src=\"cid:" + EmailComposer.QrCid, h.Html);
    }

    [Fact]
    public async Task Escalation_mail_to_the_head_has_an_order_card_button_and_qr_and_masks_anonymous_orders()
    {
        await _f.Db(async db =>
        {
            await db.Notifications.ExecuteDeleteAsync();
            var head = await db.Employees.Include(x => x.Person).FirstAsync(x => x.Id == DemoDataSeeder.Admin);
            head.Person!.Email = "head.html@example.org"; head.Person.Phone = null;
            var doctor = await db.Employees.Include(x => x.Person).FirstAsync(x => x.Id == DemoDataSeeder.Doctor);
            doctor.Person!.Email = "doctor.html@example.org"; doctor.Person.Phone = null;
            return await db.SaveChangesAsync();
        });
        var patient = await _f.Db(db => db.Patients.AsNoTracking().FirstAsync(p => p.Id == Patient));
        var admin = Admin;
        await Json(await admin.PutAsJsonAsync($"{Lab}/settings/lab", new { criticalNotifyEnabled = true, criticalEscalationMinutes = 30, criticalEscalationEmployeeId = DemoDataSeeder.Admin }));
        var reg = _f.As(DemoDataSeeder.Registrar); var tech = _f.As(DemoDataSeeder.Technician);
        var o = await Json(await reg.PostAsJsonAsync($"{Lab}/orders", new { patientId = Patient, doctorId = DemoDataSeeder.Doctor, testIds = new[] { "GLU" } }));
        var orderId = S(o["id"]); var orderNumber = S(o["orderNumber"]);
        var barcode = S(o["samples"]![0]!["barcode"]);
        await Json(await tech.PostAsJsonAsync($"{Lab}/samples/{barcode}/collect", new { volumeMl = 4.0 }));
        await Json(await tech.PostAsJsonAsync($"{Lab}/samples/{barcode}/receive", new { }));
        var testId = S(o["tests"]![0]!["id"]);
        await Json(await tech.PutAsJsonAsync($"{Lab}/results/{testId}", new { numericValue = 31.0 }));
        await _f.Db(async db => { var r = await db.Results.SingleAsync(x => x.OrderTestId == testId); r.Flag = "CRIT_HIGH"; r.NormLow = 3.9; r.NormHigh = 6.1; r.ReferenceDisplay = ""; return await db.SaveChangesAsync(); });

        await Json(await admin.PostAsJsonAsync($"{Lab}/critical-alerts/run", new { }));
        _f.Clock.Advance(TimeSpan.FromMinutes(31));
        await Json(await admin.PostAsJsonAsync($"{Lab}/critical-alerts/run", new { }));
        var headRow = await _f.Db(db => db.Notifications.AsNoTracking().SingleAsync(n => n.OrderId == orderId && n.RecipientType == NotifyRecipients.Head && n.Channel == NotifyChannels.Email));

        _f.Smtp.Sent.Clear();
        await Dispatcher.RunDueAsync(_f.Clock.GetUtcNow().UtcDateTime, default, _f.TenantId);
        var mail = Assert.Single(_f.Smtp.Sent, m => m.To[0].Address == "head.html@example.org");
        Assert.StartsWith("Ескалація", mail.Subject);
        Assert.Contains("Відкрити в ЛІС: https://lab.example.org/", mail.Body); // текстова частина — як раніше
        var h = _f.Smtp.Html[mail];
        var orderUrl = $"https://lab.example.org/laboratory/orders/{orderId}";
        Assert.Equal(orderUrl, ButtonHref(h.Html));
        Assert.Contains("Відкрити замовлення", h.Html);
        AssertQr(h, orderUrl);
        var text = Rendered(h.Html);
        Assert.Contains("№" + orderNumber, text);
        Assert.Matches(@"^31([,.]0+)? ", Cell(h.Html, "Результат"));
        Assert.Contains("критично високе", Cell(h.Html, "Результат"));
        Assert.Contains("3,9 – 6,1", text);
        Assert.Contains("Завідувач КДЛ", text);
        Assert.Contains(patient.LastName!, text);
        if (!string.IsNullOrWhiteSpace(patient.Name)) Assert.DoesNotContain(patient.Name!, text); // лише ініціали
        Assert.DoesNotContain("CRIT_HIGH", text);
        // лікарю — теж оформлений лист із кнопкою підтвердження
        var toDoctor = _f.Smtp.Sent.First(m => m.To[0].Address == "doctor.html@example.org");
        Assert.Contains("Підтвердити ознайомлення", _f.Smtp.Html[toDoctor].Html);

        // анонімне замовлення: пацієнт — кодом, значення — «конфіденційно», без інтервалу
        await _f.Db(async db =>
        {
            var ord = await db.Orders.FirstAsync(x => x.Id == orderId);
            ord.IsAnonymous = true; ord.AnonymousCode = "A-26-00077";
            var n = await db.Notifications.FirstAsync(x => x.Id == headRow.Id);
            n.Status = NotifyStatuses.Queued; n.NextAttemptAt = null;
            return await db.SaveChangesAsync();
        });
        _f.Smtp.Sent.Clear();
        await Dispatcher.RunDueAsync(_f.Clock.GetUtcNow().UtcDateTime, default, _f.TenantId);
        var maskedHtml = _f.Smtp.Html[Assert.Single(_f.Smtp.Sent)].Html;
        var masked = Rendered(maskedHtml);
        Assert.Contains("Анонімно A-26-00077", masked);
        Assert.Contains("конфіденційно", masked);
        Assert.DoesNotContain(patient.LastName!, masked);
        Assert.Equal("конфіденційно", Cell(maskedHtml, "Результат"));
        Assert.Equal("", Cell(maskedHtml, "Референтний інтервал"));
        Assert.DoesNotContain("3,9", masked);
    }
}
