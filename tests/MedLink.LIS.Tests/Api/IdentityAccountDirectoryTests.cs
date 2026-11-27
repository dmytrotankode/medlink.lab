using System.Net;
using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace MedLink.LIS.Tests.Api;

public sealed class IdentityAccountDirectoryTests
{
    private const string ExistingId = "11111111-1111-4111-8111-111111111111";
    private const string CreatedId = "22222222-2222-4222-8222-222222222222";

    [Fact]
    public async Task Existing_login_is_linked_without_a_second_account()
    {
        var handler = new Script();
        handler.When("GetIdByLogin", _ => Json(HttpStatusCode.OK, ExistingId));
        handler.When("GetUserOwners", _ => new StringContent("[]", Encoding.UTF8, "application/json"));
        handler.When("GetUserInfo", _ => new StringContent("""{"fullName":"Коваленко Марія Петрівна","email":"maria@example.test","phoneNumber":"+380501112233","userLogin":"maria"}""", Encoding.UTF8, "application/json"));
        var directory = Directory(handler);

        var link = await directory.EnsureAsync(Draft("maria", password: null, email: null));

        Assert.Equal(ExistingId, link.UserId);
        Assert.True(link.AlreadyExisted);
        Assert.Equal("maria@example.test", link.Email);
        Assert.Equal("+380501112233", link.Phone);
        Assert.Equal("Коваленко", link.LastName);
        Assert.Equal("Марія", link.FirstName);
        Assert.Equal("Петрівна", link.MiddleName);
        Assert.DoesNotContain(handler.Calls, c => c.Path.Contains("MisUsers/Create", StringComparison.Ordinal));
        Assert.DoesNotContain(handler.Calls, c => c.Path.Contains("MisUsers/Update", StringComparison.Ordinal));
        Assert.Contains(handler.Calls, c => c.Path.Contains("SetOwnerUser", StringComparison.Ordinal) && c.Path.Contains("subjectId=43215678", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Missing_login_creates_an_account_and_does_not_send_the_plain_password()
    {
        var handler = new Script();
        handler.When("GetIdByLogin", _ => new HttpResponseMessage(HttpStatusCode.NotFound));
        handler.When("Create", body =>
        {
            using var doc = JsonDocument.Parse(body);
            var password = doc.RootElement.GetProperty("password").GetString();
            Assert.NotEqual("Secret1", password);
            Assert.False(string.IsNullOrWhiteSpace(password));
            Assert.True(doc.RootElement.GetProperty("fromEvomis").GetBoolean());
            return Json(HttpStatusCode.OK, CreatedId);
        });
        handler.When("GetUserOwners", _ => new StringContent("[]", Encoding.UTF8, "application/json"));
        handler.When("GetUserInfo", _ => new StringContent("{}", Encoding.UTF8, "application/json"));
        var directory = Directory(handler);

        var link = await directory.EnsureAsync(Draft("new.user", "Secret1", "new.user@example.test"));

        Assert.Equal(CreatedId, link.UserId);
        Assert.False(link.AlreadyExisted);
        Assert.Contains(handler.Calls, c => c.Path.Contains("MisUsers/Create", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Create_conflict_falls_back_to_the_existing_login()
    {
        var handler = new Script();
        var lookups = 0;
        handler.When("GetIdByLogin", _ =>
        {
            lookups++;
            return lookups == 1 ? new HttpResponseMessage(HttpStatusCode.NotFound) : Json(HttpStatusCode.OK, ExistingId);
        });
        handler.When("Create", _ => new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("Така електронна адреса уже існує в системі") });
        handler.When("GetUserOwners", _ => new StringContent("[]", Encoding.UTF8, "application/json"));
        handler.When("GetUserInfo", _ => new StringContent("{}", Encoding.UTF8, "application/json"));

        var link = await Directory(handler).EnsureAsync(Draft("maria", "Secret1", "maria@example.test"));

        Assert.Equal(ExistingId, link.UserId);
        Assert.True(link.AlreadyExisted);
        Assert.DoesNotContain(handler.Calls, c => c.Path.Contains("MisUsers/Update", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Existing_organization_is_linked_without_rewriting_it()
    {
        var handler = new Script();
        handler.When("GetOwnerBySubject", _ => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("організацію не знайдено")
        });
        handler.When("CreateSubjectOwner", _ => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("Організація вже існує")
        });
        handler.When("GetIdByLogin", _ => Json(HttpStatusCode.OK, ExistingId));
        handler.When("GetUserOwners", _ => new StringContent("[]", Encoding.UTF8, "application/json"));
        handler.When("GetUserInfo", _ => new StringContent("{}", Encoding.UTF8, "application/json"));

        var link = await Directory(handler).EnsureAsync(Draft("maria", password: null, email: null));

        Assert.Equal(ExistingId, link.UserId);
        Assert.Contains(handler.Calls, c => c.Path.Contains("GetIdByLogin", StringComparison.Ordinal));
        Assert.Contains(handler.Calls, c => c.Path.Contains("SetOwnerUser", StringComparison.Ordinal));
        Assert.DoesNotContain(handler.Calls, c => c.Path.Contains("OwnerSubjects/Update", StringComparison.Ordinal));
        Assert.DoesNotContain(handler.Calls, c => c.Path.Contains("MisUsers/Update", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Login_of_another_organization_is_rejected()
    {
        var handler = new Script();
        handler.When("GetIdByLogin", _ => Json(HttpStatusCode.OK, ExistingId));
        handler.When("GetUserOwners", _ => new StringContent("""[{"subjectId":"99999999","subjectName":"Інший заклад"}]""", Encoding.UTF8, "application/json"));

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Directory(handler).EnsureAsync(Draft("foreign", null, null)));

        Assert.Contains("іншій організації", ex.Message);
        Assert.DoesNotContain(handler.Calls, c => c.Path.Contains("SetOwnerUser", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("""{"subjectId":"43215678"}""")]
    [InlineData("")]
    [InlineData("not-json")]
    public async Task Owner_list_that_is_not_an_array_is_rejected(string body)
    {
        var handler = new Script();
        handler.When("GetIdByLogin", _ => Json(HttpStatusCode.OK, ExistingId));
        handler.When("GetUserOwners", _ => new StringContent(body, Encoding.UTF8, "application/json"));

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Directory(handler).EnsureAsync(Draft("foreign", null, null)));

        Assert.Contains("іншій організації", ex.Message);
        Assert.DoesNotContain(handler.Calls, c => c.Path.Contains("SetOwnerUser", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Created_user_is_not_deleted_when_owner_lookup_fails()
    {
        var handler = new Script();
        handler.When("GetIdByLogin", _ => new HttpResponseMessage(HttpStatusCode.NotFound));
        handler.When("Create", _ => Json(HttpStatusCode.OK, CreatedId));
        handler.When("GetUserOwners", _ => new HttpResponseMessage(HttpStatusCode.BadGateway));

        await Assert.ThrowsAsync<LisException>(() => Directory(handler).EnsureAsync(Draft("new.user", "Secret1", "new.user@example.test")));

        Assert.Contains(handler.Calls, c => c.Path.Contains("MisUsers/Create", StringComparison.Ordinal));
        Assert.DoesNotContain(handler.Calls, c => c.Path.Contains("MisUsers/Delete", StringComparison.Ordinal));
        Assert.DoesNotContain(handler.Calls, c => c.Path.Contains("SetOwnerUser", StringComparison.Ordinal));
    }

    [Fact]
    public async Task New_login_without_a_password_is_rejected_before_create()
    {
        var handler = new Script();
        handler.When("GetIdByLogin", _ => new HttpResponseMessage(HttpStatusCode.NotFound));

        await Assert.ThrowsAsync<ValidationException>(() => Directory(handler).EnsureAsync(Draft("new.user", null, "new.user@example.test")));

        Assert.DoesNotContain(handler.Calls, c => c.Path.Contains("MisUsers/Create", StringComparison.Ordinal));
    }

    private static IdentityAccountDirectory Directory(Script handler)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://identity.test/") };
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer unit-token";
        var accessor = new HttpContextAccessor { HttpContext = context };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Identity:Authority"] = "https://identity.test",
            ["Lab:PublicBaseUrl"] = "http://localhost:5055"
        }).Build();
        return new IdentityAccountDirectory(http, configuration, accessor, NullLogger<IdentityAccountDirectory>.Instance);
    }

    private static IdentityAccountDraft Draft(string login, string? password, string? email) =>
        new(login, password, email, "+380501110000", "Іван", "Іваненко", "Іванович", "43215678", "Лабораторія", "lab@example.test");

    private static HttpResponseMessage Json(HttpStatusCode status, string id) =>
        new(status) { Content = new StringContent(JsonSerializer.Serialize(id), Encoding.UTF8, "application/json") };

    private sealed class Script : HttpMessageHandler
    {
        public List<(string Path, string Body)> Calls { get; } = new();
        private readonly Dictionary<string, Func<string, HttpResponseMessage>> _rules = new();

        public void When(string marker, Func<string, HttpContent> content) =>
            _rules[marker] = body => new HttpResponseMessage(HttpStatusCode.OK) { Content = content(body) };

        public void When(string marker, Func<string, HttpResponseMessage> response) => _rules[marker] = response;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.PathAndQuery;
            var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Calls.Add((path, body));
            string? matchedMarker = null;
            Func<string, HttpResponseMessage>? matchedRule = null;
            foreach (var (marker, rule) in _rules)
            {
                if (!path.Contains(marker, StringComparison.Ordinal)) continue;
                if (matchedMarker == null || marker.Length > matchedMarker.Length)
                {
                    matchedMarker = marker;
                    matchedRule = rule;
                }
            }
            if (matchedRule != null) return matchedRule(body);
            if (path.Contains("GetOwnerBySubject", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("1") };
            if (path.Contains("SetOwnerUser", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.OK);
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }
}
