using MedLink.LIS.Api.Localization;
using MedLink.LIS.Tests.Api;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace MedLink.LIS.Tests.Localization;

public class ApiTextTests : IClassFixture<LisApiFactory>
{
    private readonly LisApiFactory _f;

    public ApiTextTests(LisApiFactory f) => _f = f;

    [Fact]
    public void Facade_returns_a_non_empty_value_that_is_not_the_key()
    {
        Assert.False(string.IsNullOrWhiteSpace(ApiText.Errors.NotFoundTitle));
        Assert.NotEqual("Errors.NotFound.Title", ApiText.Errors.NotFoundTitle);
        Assert.False(string.IsNullOrWhiteSpace(ApiText.Errors.TenantRequiredTitle));
        Assert.NotEqual("Errors.TenantRequired.Title", ApiText.Errors.TenantRequiredTitle);
    }

    [Fact]
    public void Localizer_registered_in_the_host_returns_the_same_value()
    {
        using var scope = _f.Services.CreateScope();
        var localizer = scope.ServiceProvider.GetRequiredService<IStringLocalizer<ApiText>>();
        foreach (var (key, facade) in new[] { ("Errors.NotFound.Title", ApiText.Errors.NotFoundTitle), ("Errors.SaveFailed.Detail", ApiText.Errors.SaveFailedDetail), ("Errors.Internal.Detail", ApiText.Errors.InternalDetail) })
        {
            var localized = localizer[key];
            Assert.False(localized.ResourceNotFound, key);
            Assert.Equal(facade, localized.Value);
            Assert.NotEqual(key, localized.Value);
        }
    }

    [Fact]
    public void Missing_key_throws_instead_of_returning_the_key()
    {
        var error = Assert.Throws<InvalidOperationException>(() => ApiText.Text("Errors.Missing.Key"));
        Assert.Contains("Errors.Missing.Key", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Format_substitutes_every_placeholder()
    {
        var detail = ApiText.Format("Errors.NotFoundWithId", "Пацієнт", "abc");
        Assert.Contains("Пацієнт", detail, StringComparison.Ordinal);
        Assert.Contains("abc", detail, StringComparison.Ordinal);
        Assert.DoesNotContain("{0}", detail, StringComparison.Ordinal);
        Assert.DoesNotContain("{1}", detail, StringComparison.Ordinal);
    }
}
