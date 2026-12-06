using System.Text;

namespace MedLink.ExternalSandbox.Modules;

/// <summary>
/// Приймач вебхуків подій і rest-hook FHIR ЛІС для демо-підписок екрана «Інтеграції» (/mis/hooks/{name}): приймає будь-яку подію,
/// відповідає 200 і записує її в журнал модуля МІС (запит потрапляє туди через ExchangeMiddleware). Підпис не перевіряється —
/// у кожної демо-підписки власний секрет; перевірка підпису МІС — на /mis/events.
/// </summary>
public static class HooksModule
{
    public static void Map(WebApplication app)
    {
        app.MapPost("/mis/hooks/{name}", async (string name, HttpRequest r) =>
        {
            using var reader = new StreamReader(r.Body, Encoding.UTF8);
            var body = await reader.ReadToEndAsync();
            var ev = r.Headers["X-MedLink-Event"].FirstOrDefault() ?? (body.Contains("\"resourceType\"", StringComparison.Ordinal) ? "FHIR" : "");
            return Results.Json(new { received = true, hook = name, @event = ev, bytes = Encoding.UTF8.GetByteCount(body) });
        });
    }
}
