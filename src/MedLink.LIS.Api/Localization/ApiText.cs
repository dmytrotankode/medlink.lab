using System.Globalization;
using System.Resources;

namespace MedLink.LIS.Api.Localization;

public sealed class ApiText
{
    private static readonly ResourceManager Rm = new("MedLink.LIS.Api.Localization.ApiText", typeof(ApiText).Assembly);

    private ApiText() { }

    public static string Text(string key) =>
        Rm.GetString(key, CultureInfo.CurrentUICulture) ?? throw new InvalidOperationException($"Resource key '{key}' is missing in ApiText.resx");

    public static string Format(string key, params object?[] args) => string.Format(CultureInfo.InvariantCulture, Text(key), args);

    public static class Errors
    {
        public static string NotFoundTitle => Text("Errors.NotFound.Title");
        public static string NotFoundDetail => Text("Errors.NotFound.Detail");
        public static string TenantRequiredTitle => Text("Errors.TenantRequired.Title");
        public static string TenantRequiredDetail => Text("Errors.TenantRequired.Detail");
        public static string SaveFailedTitle => Text("Errors.SaveFailed.Title");
        public static string SaveFailedDetail => Text("Errors.SaveFailed.Detail");
        public static string InternalTitle => Text("Errors.Internal.Title");
        public static string InternalDetail => Text("Errors.Internal.Detail");
        public static string ValidationTitle => Text("Errors.Validation.Title");
        public static string ValidationDetail => Text("Errors.Validation.Detail");
        public static string UnauthorizedTitle => Text("Errors.Unauthorized.Title");
        public static string UnauthorizedDetail => Text("Errors.Unauthorized.Detail");
        public static string NoProfileTitle => Text("Errors.NoProfile.Title");
        public static string NoProfileDetail => Text("Errors.NoProfile.Detail");
        public static string OperationDeniedTitle => Text("Errors.OperationDenied.Title");
        public static string ConflictTitle => Text("Errors.Conflict.Title");
        public static string ForbiddenTitle => Text("Errors.Forbidden.Title");
        public static string ConnectorUnauthorizedTitle => Text("Errors.ConnectorUnauthorized.Title");
    }

    public static class Common
    {
        public static string Patient => Text("Common.Patient");
        public static string Mis => Text("Common.Mis");
    }

    public static class GlobalAdmin
    {
        public static string ForbiddenOrganization => Text("GlobalAdmin.Forbidden.Organization");
        public static string ForbiddenMisAddress => Text("GlobalAdmin.Forbidden.MisAddress");
        public static string ForbiddenEmployee => Text("GlobalAdmin.Forbidden.Employee");
        public static string ValidationOrganizationNotSpecified => Text("GlobalAdmin.Validation.OrganizationNotSpecified");
        public static string ValidationOrganizationIdInvalid => Text("GlobalAdmin.Validation.OrganizationIdInvalid");
        public static string ValidationOrganizationMissing => Text("GlobalAdmin.Validation.OrganizationMissing");
        public static string ValidationEmployeeNotFound => Text("GlobalAdmin.Validation.EmployeeNotFound");
        public static string ValidationLoginRequired => Text("GlobalAdmin.Validation.LoginRequired");
        public static string ValidationEdrpouMissing => Text("GlobalAdmin.Validation.EdrpouMissing");
        public static string ValidationOwnerRoleWithoutLogin => Text("GlobalAdmin.Validation.OwnerRoleWithoutLogin");
        public static string ValidationOwnerLoginWithoutRole => Text("GlobalAdmin.Validation.OwnerLoginWithoutRole");
        public static string MessageOrganizationArchived => Text("GlobalAdmin.Message.OrganizationArchived");
        public static string MessageOwnerRoleNotAssigned => Text("GlobalAdmin.Message.OwnerRoleNotAssigned");
        public static string MessageOwnerLoginUnknown => Text("GlobalAdmin.Message.OwnerLoginUnknown");
    }

    public static class Mis
    {
        public static string ValidationOrganizationMissing => Text("Mis.Validation.OrganizationMissing");
        public static string ValidationOrganizationMissingInMis => Text("Mis.Validation.OrganizationMissingInMis");
        public static string ValidationOrganizationNotSpecified => Text("Mis.Validation.OrganizationNotSpecified");
        public static string ValidationAddressRequired => Text("Mis.Validation.AddressRequired");
        public static string ValidationAddressInvalid => Text("Mis.Validation.AddressInvalid");
        public static string MessageAddressNotConfigured => Text("Mis.Message.AddressNotConfigured");
        public static string MessageUnreadOrganization => Text("Mis.Message.UnreadOrganization");
        public static string MessageTimeoutReason => Text("Mis.Message.TimeoutReason");
        public static string MessageInvalidResponseReason => Text("Mis.Message.InvalidResponseReason");
        public static string MessageUnreachableReason => Text("Mis.Message.UnreachableReason");
        public static string MessageUnknownProvider => Text("Mis.Message.UnknownProvider");
        public static string MessageMisRequestFailed(int status) => Format("Mis.Message.RequestFailed", status);
        public static string ValidationOrganizationNotFound => Text("Mis.Validation.OrganizationNotFound");
        public static string ValidationOwnerNotFound => Text("Mis.Validation.OwnerNotFound");
        public static string ValidationDepartmentTypeMissing => Text("Mis.Validation.DepartmentTypeMissing");
        public static string MessageDefaultAddressCaption => Text("Mis.Message.DefaultAddressCaption");
    }

    public static class Api
    {
        public static string FallbackFrontendNotBuilt => Text("Api.Fallback.FrontendNotBuilt");
    }

    public static class Swagger
    {
        public static string ApiTitle => Text("Swagger.ApiTitle");
        public static string DocumentTitle => Text("Swagger.DocumentTitle");
        public static string ApiDescription => Text("Swagger.ApiDescription");
    }

    public static class Verify
    {
        public static string PageTitle => Text("Verify.PageTitle");
        public static string Authentic => Text("Verify.Authentic");
        public static string NotFound => Text("Verify.NotFound");
        public static string OrderNumberLabel => Text("Verify.OrderNumberLabel");
        public static string ReleasedAtLabel => Text("Verify.ReleasedAtLabel");
        public static string LabLabel => Text("Verify.LabLabel");
        public static string InvalidToken => Text("Verify.InvalidToken");
    }

    public static class Portal
    {
        public static string PatientNotLinked => Text("Portal.PatientNotLinked");
    }
}
