// Права доступу (FR-TND-014) поверх прав операцій: перевірка за шаблоном маршруту, без змін у контролерах.
//  * {orderTestId} — дослідження чужого підрозділу лабораторії недоступне (читання, введення, верифікація, повтор);
//  * група функцій (партії, мікробіологія, патоморфологія, калібрування, ВКЯ, реагенти) — лише ролям з правил групи;
//  * довідник dictionaries/{name}… — дія з даними (перегляд/створення/зміна/видалення) за прапорцями ролі;
//  * звіт reports/{type}, reports/cumulative/{patientId} — лише ролям з правил звіту.
// Без правил і для адміністратора лабораторії фільтр нічого не робить; системний контекст (без співробітника) не обмежується.
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MedLink.LIS.Api.Infrastructure;

public sealed class AccessRulesFilter : IAsyncActionFilter
{
    private const string Prefix = "api/v1/lab/";
    private readonly AccessControlService _access;
    private readonly ICurrentEmployee _current;

    public AccessRulesFilter(AccessControlService access, ICurrentEmployee current) { _access = access; _current = current; }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (_current.IsResolved)
        {
            var values = context.RouteData.Values;
            var method = context.HttpContext.Request.Method;
            var write = !HttpMethods.IsGet(method) && !HttpMethods.IsHead(method);
            var template = (context.ActionDescriptor.AttributeRouteInfo?.Template ?? "").Trim('/').ToLowerInvariant();

            if (values.TryGetValue("orderTestId", out var id) && id is string orderTestId && !string.IsNullOrWhiteSpace(orderTestId))
                await _access.AssertOrderTestAsync(orderTestId);

            var group = RightsGroups.ForRoute(template);
            if (group != null) await _access.AssertGroupAsync(group, write);

            var route = template.StartsWith(Prefix, StringComparison.Ordinal) ? template[Prefix.Length..] : null;
            if (route is "dictionaries/{name}" or "dictionaries/{name}/{id}" or "dictionaries/{name}/export" && values.TryGetValue("name", out var n) && n is string name)
            {
                var action = HttpMethods.IsPost(method) ? DictionaryAction.Create : HttpMethods.IsPut(method) ? DictionaryAction.Update
                    : HttpMethods.IsDelete(method) ? DictionaryAction.Delete : DictionaryAction.Read;
                await _access.AssertDictionaryAsync(name, action);
            }
            else if (route == "reports/{type}" && values.TryGetValue("type", out var t) && t is string type)
                await _access.AssertReportAsync(type);
            else if (route == "reports/cumulative/{patientid}")
                await _access.AssertReportAsync("cumulative");
        }
        await next();
    }
}
