// Політика доступу: чи може поточний співробітник (з обраного профілю безпеки) виконати операцію за правами профілю.
// Повертає 403 ProblemDetails з українським текстом.
using Core.Data;
using Core.Security;
using Core.Services;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Filters;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Domain;

public interface IRolePolicy
{
    bool Can(string operationName);
    /// <summary>Кидає OperationDeniedException, якщо профіль поточного користувача не має права на операцію.</summary>
    void Require(string operationName);
    /// <summary>Перевірка дії машини станів для сутності (409 статус / 403 право на операцію).</summary>
    ActionRule Ensure(string entity, string action, string currentStatus, string? objectLabel = null);
    List<AllowedActionDto> AllowedActions(string entity, string status);
}

public sealed class RolePolicy : IRolePolicy
{
    private readonly ICurrentEmployee _current;
    private readonly IUserInfoService _userService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly LisDbContext _db;
    private readonly Dictionary<string, bool> _checked = new();
    private readonly Dictionary<string, UserInfo> _actors = new();
    private LabSettings? _clinic;

    public RolePolicy(ICurrentEmployee current, IUserInfoService userService, IHttpContextAccessor httpContextAccessor, LisDbContext db)
    {
        _current = current;
        _userService = userService;
        _httpContextAccessor = httpContextAccessor;
        _db = db;
    }

    public bool Can(string operationName)
    {
        if (!_current.IsResolved) return false;
        // ключ — співробітник і операція: службові дії стенду в одному запиті виконують робот і лікар верифікації
        var key = _current.EmployeeId + "|" + operationName;
        if (_checked.TryGetValue(key, out var allowed)) return allowed;
        allowed = TryAssert(CurrentUser(), operationName);
        _checked[key] = allowed;
        return allowed;
    }

    public void Require(string operationName)
    {
        if (!_current.IsResolved)
            throw new ForbiddenException(NotResolvedMessage(_current));
        if (Can(operationName)) return;
        var profileId = CurrentUser()?.ProfileId ?? Guid.Empty;
        var profileCaption = _db.SecurityProfiles!.AsNoTracking().Where(p => p.Id == profileId).Select(p => p.Caption).FirstOrDefault();
        throw new OperationDeniedException(ApiAuthorizationFilter.OperationDeniedDetail(operationName, profileCaption));
    }

    public ActionRule Ensure(string entity, string action, string currentStatus, string? objectLabel = null)
    {
        if (!_current.IsResolved)
            throw new ForbiddenException(NotResolvedMessage(_current));
        if (ClosedLocked(entity, action, currentStatus))
            throw new ConflictException($"{objectLabel ?? "Замовлення"} закрите (видане): за правилами клініки результати закритого замовлення не змінюються і в роботу воно не повертається. Зняти заборону може адміністратор: «Налаштування лабораторії» → «Заборона запису в закриті».") { Code = "ORDER_CLOSED" };
        var rule = LisStateMachine.EnsureStatus(entity, action, currentStatus, objectLabel);
        if (!TechnicianVerifies(entity, action)) Require(rule.Operation);
        return rule;
    }

    public List<AllowedActionDto> AllowedActions(string entity, string status)
    {
        var list = LisStateMachine.AllowedActions(entity, status, Can);
        if (!_current.IsResolved) return list;
        if (TechnicianVerifies(entity, TestActions.Verify) && !list.Any(a => a.Action == TestActions.Verify))
            list.AddRange(LisStateMachine.AllowedActions(entity, status, _ => true).Where(a => a.Action == TestActions.Verify));
        if (ClosedLocked(entity, OrderActions.Reopen, status)) list.RemoveAll(a => a.Action == OrderActions.Reopen);
        return list;
    }

    private LabSettings Clinic => _clinic ??= _db.Settings.AsNoTracking().FirstOrDefault() ?? new LabSettings();

    private bool TechnicianVerifies(string entity, string action) =>
        _current.LabRoles.Contains(LabRoles.Technician) && action == TestActions.Verify && (entity == LisEntities.OrderTest || entity == LisEntities.Order) && !Clinic.RequireDoctorVerification;

    private bool ClosedLocked(string entity, string action, string status) =>
        entity == LisEntities.Order && action == OrderActions.Reopen && status == OrderStatuses.Released && Clinic.LockClosedOrders;

    private BaseUserInfo? CurrentUser() =>
        _current.IsResolved && _current.IsServiceActor ? ServiceActor()
        : _httpContextAccessor.HttpContext == null ? _userService.SystemUser : _userService.GetCurrentUserInfo();

    /// <summary>
    /// Службовий актор стенду (робот стенду, лікар верифікації нічної прокрутки) діє з правами своїх профілів безпеки, а не користувача запиту:
    /// виклик автоматики анонімний (лише ключ стенду), а з пульта — права людини, що натиснула кнопку.
    /// </summary>
    private UserInfo ServiceActor()
    {
        var id = _current.EmployeeId;
        if (_actors.TryGetValue(id, out var cached)) return cached;
        var userId = Guid.TryParse(id, out var g) ? g : Guid.Empty;
        var profileId = _current.ProfileId != Guid.Empty ? _current.ProfileId
            : _db.UserProfiles!.AsNoTracking().Where(l => l.UserId == userId && l.RecordState != global::Core.Base.Data.RecordState.Deleted).OrderBy(l => l.Id).Select(l => l.ProfileId).FirstOrDefault();
        var user = new UserInfo { Id = id, UserId = userId, ProfileId = profileId, Rights = _db.GetUserRights(profileId, userId) };
        _actors[id] = user;
        return user;
    }

    private static bool TryAssert(BaseUserInfo? userInfo, string operationName)
    {
        if (userInfo == null || userInfo is UserInfo { Rights: null }) return false;
        try
        {
            userInfo.AssertCanExecuteOperation(operationName);
            return true;
        }
        catch (NoRightsException)
        {
            return false;
        }
    }

    private static string NotResolvedMessage(ICurrentEmployee current) => string.IsNullOrEmpty(current.EmployeeId)
        ? "Співробітника не визначено: увійдіть і оберіть профіль (api/account/authenticate/)"
        : $"Співробітника '{current.EmployeeId}' обраного профілю не знайдено";
}

/// <summary>Політика для технічного актора (коннектор) — усі дії дозволені.</summary>
public sealed class SystemRolePolicy : IRolePolicy
{
    private static readonly UserInfo SystemUser = new() { Rights = new UserApplicationRights(true) };

    public bool Can(string operationName)
    {
        SystemUser.AssertCanExecuteOperation(operationName);
        return true;
    }

    public void Require(string operationName) => SystemUser.AssertCanExecuteOperation(operationName);

    public ActionRule Ensure(string entity, string action, string currentStatus, string? objectLabel = null)
    {
        var rule = LisStateMachine.EnsureStatus(entity, action, currentStatus, objectLabel);
        Require(rule.Operation);
        return rule;
    }

    public List<AllowedActionDto> AllowedActions(string entity, string status) => LisStateMachine.AllowedActions(entity, status, Can);
}
