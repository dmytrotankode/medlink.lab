using System.Security.Claims;
using Core.Base.Attributes;
using Core.Mvc.Filters;
using Core.Services;
using MedLink.LIS.Api.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MedLink.LIS.Api.Filters;

public class ApiAuthorizationFilter : IAsyncAuthorizationFilter
{
    public const string NotAuthorizedTitle = ApiUnauthorizedResponseWriter.UnauthorizedTitle;
    public const string NotAuthorizedDetail = ApiUnauthorizedResponseWriter.UnauthorizedDetail;
    public const string NoProfileTitle = "Помилка авторизації";
    public const string NoProfileDetail = "Авторизований користувач не має профілю безпеки або строк дії сесії минув. Увійдіть повторно";

    private readonly ILogger<ApiAuthorizationFilter> _logger;

    public ApiAuthorizationFilter(ILogger<ApiAuthorizationFilter> logger)
    {
        _logger = logger;
    }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var isAllowApiCall = context.ActionDescriptor.EndpointMetadata.Any(item => item is AllowApiCallAttribute);
        var isAllowAnonymous = context.ActionDescriptor.EndpointMetadata.Any(item => item is AllowAnonymousAttribute);

        if (!isAllowAnonymous && isAllowApiCall)
        {
            var isApiAuthenticated = context.HttpContext?.User?.Identity?.IsAuthenticated;
            if (!isApiAuthenticated.HasValue || !isApiAuthenticated.Value)
            {
                context.Result = new CustomAuthenticationRequiredResult(NotAuthorizedDetail, NotAuthorizedTitle);
                _logger.LogError("Caller not authenticated.");
                return;
            }
        }

        if (!isAllowAnonymous && !isAllowApiCall)
        {
            var path = context.HttpContext?.Request?.Path.Value ?? "n/a";
            var isAuthenticated = context.HttpContext?.User?.Identity?.IsAuthenticated ?? false;
            if (!isAuthenticated)
            {
                context.Result = new CustomAuthenticationRequiredResult(NotAuthorizedDetail, NotAuthorizedTitle);
                _logger.LogError("Authorization failed. Caller not authenticated. path={Path}", path);
                return;
            }

            var tokenSubject = context.HttpContext?.User?.FindFirst("sub")?.Value
                               ?? context.HttpContext?.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value
                               ?? "n/a";
            var userService = context.HttpContext!.RequestServices.GetRequiredService<IUserInfoService>();
            var userInfo = await userService.GetCurrentUserInfoAsync();
            if (userInfo == null || string.IsNullOrEmpty(userInfo.Id))
            {
                context.Result = new CustomUnauthorizedResult(NotAuthorizedDetail, NotAuthorizedTitle);
                _logger.LogError("Authorization failed. User id is empty. path={Path}; tokenSub={TokenSub}; userId={UserId}", path, tokenSubject, userInfo?.Id);
            }
            else if (userInfo.ProfileId == Guid.Empty)
            {
                context.Result = new CustomUnauthorizedResult(NoProfileDetail, NoProfileTitle);
                _logger.LogError("Authorization failed. Empty profile. path={Path}; tokenSub={TokenSub}; userId={UserId}", path, tokenSubject, userInfo.Id);
            }
        }
    }
}
