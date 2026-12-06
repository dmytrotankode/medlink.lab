// Ключ автоматики стенду (нічна задача сервера, диригент пісочниці): заголовок X-MedLink-Stand-Key = Lab:StandConsole:AutomationKey.
// Діє лише за Lab:StandConsole:Enabled=true і заданого ключа (інакше маршрутів немає — 404) і лише на stand-console/automation/*.
using System.Security.Cryptography;
using System.Text;
using MedLink.LIS.Api.Services.Stand;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MedLink.LIS.Api.Infrastructure;

public sealed class StandAutomationKeyFilter : IAsyncActionFilter
{
    private readonly IConfiguration _cfg;
    public StandAutomationKeyFilter(IConfiguration cfg) => _cfg = cfg;

    public static bool KeyMatches(string? expected, string? actual)
    {
        if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(actual)) return false;
        var a = SHA256.HashData(Encoding.UTF8.GetBytes(expected));
        var b = SHA256.HashData(Encoding.UTF8.GetBytes(actual.Trim()));
        return CryptographicOperations.FixedTimeEquals(a, b);
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var options = StandOptions.From(_cfg);
        if (!options.Enabled || options.AutomationKey == null)
        {
            context.Result = new NotFoundResult();
            return;
        }
        var key = context.HttpContext.Request.Headers[StandOptions.AutomationHeader].FirstOrDefault();
        if (!KeyMatches(options.AutomationKey, key))
            throw new LisException(401, "Немає доступу", $"Відсутній або недійсний заголовок {StandOptions.AutomationHeader}") { Code = "STAND_KEY_INVALID" };
        await next();
    }
}
