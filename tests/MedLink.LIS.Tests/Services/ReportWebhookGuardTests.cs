using System.Net;
using MedLink.LIS.Api.Services;
using Microsoft.Extensions.Configuration;

namespace MedLink.LIS.Tests.Services;

/// <summary>Чисті тести SSRF-захисту вебхуків звітів (без БД і мережі).</summary>
public class ReportWebhookGuardTests
{
    private static readonly ReportWebhookOptions Default = new();

    [Theory]
    [InlineData("127.0.0.1")] [InlineData("127.5.5.5")] [InlineData("::1")] [InlineData("10.1.2.3")]
    [InlineData("172.16.0.1")] [InlineData("172.31.255.255")] [InlineData("192.168.1.1")]
    [InlineData("169.254.169.254")] [InlineData("169.254.0.1")] [InlineData("0.0.0.0")] [InlineData("::")]
    [InlineData("fc00::1")] [InlineData("fd12:3456::1")] [InlineData("fe80::1")] [InlineData("::ffff:127.0.0.1")]
    [InlineData("::ffff:10.0.0.1")] [InlineData("100.64.0.1")] [InlineData("224.0.0.1")] [InlineData("255.255.255.255")]
    public void Forbidden_addresses_are_blocked(string ip) => Assert.True(ReportWebhookGuard.IsForbiddenAddress(IPAddress.Parse(ip)));

    [Theory]
    [InlineData("8.8.8.8")] [InlineData("1.1.1.1")] [InlineData("172.15.0.1")] [InlineData("172.32.0.1")]
    [InlineData("193.168.1.1")] [InlineData("2606:4700:4700::1111")] [InlineData("::ffff:8.8.8.8")]
    public void Public_addresses_are_allowed(string ip) => Assert.False(ReportWebhookGuard.IsForbiddenAddress(IPAddress.Parse(ip)));

    [Theory]
    [InlineData("https://example.com/hook")]
    [InlineData("https://hooks.example.org:8443/a?b=1")]
    [InlineData("https://8.8.8.8/x")]
    public void Valid_https_urls_pass(string url) => Assert.True(ReportWebhookGuard.TryValidateUrl(url, Default, out var u, out var err) && u != null && err == null);

    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData("not a url")] [InlineData("/relative/path")]
    [InlineData("ftp://example.com/x")] [InlineData("file:///etc/passwd")] [InlineData("gopher://example.com")]
    [InlineData("http://example.com/x")]
    [InlineData("https://localhost/x")] [InlineData("https://app.localhost/x")] [InlineData("https://127.0.0.1/x")]
    [InlineData("https://[::1]/x")] [InlineData("https://169.254.169.254/latest/meta-data")] [InlineData("https://10.0.0.5/x")]
    [InlineData("https://192.168.0.10:8080/x")] [InlineData("https://0.0.0.0/x")] [InlineData("https://[fe80::1]/x")]
    [InlineData("https://user:pass@example.com/x")]
    public void Invalid_urls_are_rejected_with_message(string? url)
    {
        Assert.False(ReportWebhookGuard.TryValidateUrl(url, Default, out var u, out var err));
        Assert.Null(u);
        Assert.False(string.IsNullOrWhiteSpace(err));
    }

    [Fact]
    public void Http_allowed_only_with_flag()
    {
        var opt = new ReportWebhookOptions { AllowHttp = true };
        Assert.True(ReportWebhookGuard.TryValidateUrl("http://example.com/x", opt, out _, out _));
        Assert.False(ReportWebhookGuard.TryValidateUrl("http://127.0.0.1/x", opt, out _, out _));
    }

    [Fact]
    public void Allow_list_supports_exact_and_wildcard()
    {
        var opt = new ReportWebhookOptions { AllowedHosts = new[] { "hooks.partner.com", "*.clinic.ua" } };
        Assert.True(ReportWebhookGuard.TryValidateUrl("https://hooks.partner.com/x", opt, out _, out _));
        Assert.True(ReportWebhookGuard.TryValidateUrl("https://api.clinic.ua/x", opt, out _, out _));
        Assert.False(ReportWebhookGuard.TryValidateUrl("https://evil.com/x", opt, out _, out _));
        Assert.False(ReportWebhookGuard.TryValidateUrl("https://clinic.ua.evil.com/x", opt, out _, out _));
        Assert.False(ReportWebhookGuard.TryValidateUrl("https://notclinic.ua/x", opt, out _, out _));
    }

    [Fact]
    public async Task Dns_resolving_to_private_address_is_blocked()
    {
        var err = await ReportWebhookGuard.ValidateForSaveAsync("https://rebind.example.com/x", Default, default,
            (_, _) => Task.FromResult(new[] { IPAddress.Parse("8.8.8.8"), IPAddress.Parse("169.254.169.254") }));
        Assert.NotNull(err);
    }

    [Fact]
    public async Task Dns_resolving_to_public_address_passes()
    {
        var err = await ReportWebhookGuard.ValidateForSaveAsync("https://ok.example.com/x", Default, default,
            (_, _) => Task.FromResult(new[] { IPAddress.Parse("93.184.216.34") }));
        Assert.Null(err);
    }

    [Fact]
    public async Task Dns_failure_is_reported()
    {
        var err = await ReportWebhookGuard.ValidateForSaveAsync("https://nx.example.com/x", Default, default,
            (_, _) => throw new InvalidOperationException("nx"));
        Assert.NotNull(err);
    }

    [Fact]
    public async Task Post_is_blocked_before_connecting_when_dns_is_private()
    {
        await Assert.ThrowsAsync<WebhookBlockedException>(() => ReportWebhookGuard.PostJsonAsync("https://rebind.example.com/x", new { a = 1 }, Default, default,
            (_, _) => Task.FromResult(new[] { IPAddress.Parse("10.0.0.1") })));
    }

    [Fact]
    public void Options_are_read_from_configuration()
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Lab:Webhooks:AllowHttp"] = "true", ["Lab:Webhooks:AllowedHosts:0"] = "a.com", ["Lab:Webhooks:AllowedHosts:1"] = "*.b.com",
            ["Lab:Webhooks:TimeoutSeconds"] = "5", ["Lab:Webhooks:MaxResponseBytes"] = "2048"
        }).Build();
        var o = ReportWebhookOptions.From(cfg);
        Assert.True(o.AllowHttp); Assert.Equal(new[] { "a.com", "*.b.com" }, o.AllowedHosts); Assert.Equal(5, o.TimeoutSeconds); Assert.Equal(2048, o.MaxResponseBytes);
        var d = ReportWebhookOptions.From(new ConfigurationBuilder().Build());
        Assert.False(d.AllowHttp); Assert.Empty(d.AllowedHosts); Assert.Equal(20, d.TimeoutSeconds);
    }
}
