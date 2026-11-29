using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Core.Data;
using Core.Services;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Dto.Ehealth.ehd.NotMappedDto;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Ehealth;

namespace MedLink.LIS.Tests.Api;

public class EhealthAuthContractTests
{
    private sealed class IdentityOnly : IUserInfoService
    {
        private readonly UserInfo _user;
        public IdentityOnly(string id) => _user = new UserInfo { Id = id };
        public BaseUserInfo SystemUser => _user;
        public BaseUserInfo GetCurrentUserInfo() => _user;
        public Task<BaseUserInfo> GetCurrentUserInfoAsync() => Task.FromResult<BaseUserInfo>(_user);
        public BaseUserInfo GetUserInfo(string userId) => _user;
        public Task<BaseUserInfo> GetUserInfoAsync(string userId) => Task.FromResult<BaseUserInfo>(_user);
        public bool UpdateUserInfo(string id, Guid personId, Guid userId, Guid profileId) => true;
        public bool UpdateCurrentUserInfo(Guid personId, Guid userId, Guid profileId) => true;
        public void DeleteCurrentUserInfo() { }
        public void DeleteUserInfo(string userId) { }
    }

    private sealed class EmployeeMarker : ICurrentEmployee
    {
        public EmployeeMarker(string id) => EmployeeId = id;
        public string EmployeeId { get; }
        public string? FullName => null;
        public IReadOnlyList<string> LabRoles { get; } = Array.Empty<string>();
        public Guid ProfileId => Guid.Empty;
        public string? DepartmentId => null;
        public string? Ip => null;
        public bool IsResolved => true;
        public void Set(OrgEmployee? employee, string requestedId, string? ip, Guid profileId = default) { }
    }

    private static HttpResponseMessage Json(int status, string json) =>
        new((HttpStatusCode)status) { Content = new StringContent(json, new UTF8Encoding(false), "application/json") };

    [Fact]
    public async Task Specialist_outpatient_auth_sends_the_organization_and_the_identity_user()
    {
        var options = new EhealthOptions
        {
            Provider = EhealthModes.MedLinkSdk,
            MedLink = new EhealthMedLinkSdkOptions { BaseUrl = "https://ehealth-service.test/" }
        };
        var handler = new EhealthContractTests.StubHandler((req, _) => req.RequestUri!.AbsolutePath.Contains("EhealthUILink", StringComparison.Ordinal)
            ? Json(200, """{"scopes":"job:read","client_id":"6f1b2a80-3c4d-4e5f-8a9b-0c1d2e3f4a5b","redirect_uri":"https://lis.test/cb"}""")
            : Json(200, "\"ok\""));
        var client = new EhealthClient(new EhealthContractTests.StubFactory(handler), options, new EhealthContractTests.CapturingLog(), new StaticEhealthTokenProvider(options),
            new EmployeeMarker("employee-9"), null, new FixedEhealthIdentity("org-esoz-1"), new IdentityOnly("identity-77"));

        await client.GetAuthLinkAsync("SPECIALIST", "OUTPATIENT");
        Assert.Equal("/auth/EhealthUILink/SPECIALIST?isReorganized=false&ownerType=OUTPATIENT", handler.Requests[0].Url);
        Assert.Equal(("org-esoz-1", "identity-77"), (handler.Requests[0].ClientId, handler.Requests[0].UserId));
        Assert.NotEqual("employee-9", handler.Requests[0].UserId);

        await client.AuthByCodeAsync("code-1", "SPECIALIST");
        Assert.Equal("SPECIALIST", JsonNode.Parse(handler.Requests[1].Body)!["role_name"]!.GetValue<string>());

        var missing = await Assert.ThrowsAsync<EhealthException>(() => client.GetAuthLinkAsync());
        Assert.Contains(EhealthClient.MissingRoleMessage, missing.Message);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public void Reorganized_flag_stays_false_because_legal_entity_status_is_not_stored()
    {
        var profile = new LaboratoryEhealthProfile { RoleName = "SPECIALIST", TypeCode = "OUTPATIENT", OwnerType = "OUTPATIENT" };
        Assert.False(profile.IsReorganized);
        Assert.False(new EhealthInfoDto().IsReorganized);
    }
}
