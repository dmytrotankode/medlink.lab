using System.Text.RegularExpressions;

namespace MedLink.LIS.Tests.Api;

public class EhealthAuthorizationUiTests
{
    [Fact]
    public void Chip_shows_the_label_and_red_or_green_indicator_from_the_session_state()
    {
        var chip = File.ReadAllText(Path.Combine(RepoRoot(), "src", "MedLink.LIS.Web", "src", "components", "common", "EhealthSessionChip.vue"));
        var css = File.ReadAllText(Path.Combine(RepoRoot(), "src", "MedLink.LIS.Web", "src", "css", "app.styl"));

        Assert.Contains("АВТОРИЗАЦІЯ E-HEALTH", chip);
        Assert.Contains("ehealthDot", chip);
        Assert.Contains("header-chip--ok", chip);
        Assert.Contains("header-chip--bad", chip);
        Assert.Contains("ehealth-dot--ok", chip);
        Assert.Contains("ehealth-dot--bad", chip);
        var chipClass = Regex.Match(chip, @"chipClass \(\) \{[^}]*\}");
        Assert.True(chipClass.Success, "chipClass не знайдено");
        Assert.Contains("'active'", chipClass.Value);
        Assert.Contains("header-chip--ok", chipClass.Value);
        Assert.Contains("header-chip--bad", chipClass.Value);

        Assert.Contains(".ehealth-dot--ok", css);
        Assert.Contains(".ehealth-dot--bad", css);
    }

    [Fact]
    public void Chip_starts_the_esoz_login_and_polls_the_session()
    {
        var chip = File.ReadAllText(Path.Combine(RepoRoot(), "src", "MedLink.LIS.Web", "src", "components", "common", "EhealthSessionChip.vue"));

        Assert.Contains("ehealthAuthLink", chip);
        Assert.Contains("window.open", chip);
        Assert.Contains("setInterval", chip);
        Assert.Contains("ehealthSession", chip);
        Assert.Contains("RETURN_KEY", chip);
        Assert.Contains("returnUrl", chip);
    }

    [Fact]
    public void Return_route_accepts_the_code_calls_the_callback_and_navigates_to_the_stored_path()
    {
        var page = File.ReadAllText(Path.Combine(RepoRoot(), "src", "MedLink.LIS.Web", "src", "pages", "laboratory", "EhealthReturn.vue"));
        var routes = File.ReadAllText(Path.Combine(RepoRoot(), "src", "MedLink.LIS.Web", "src", "router", "laboratoryRoutes.js"));

        Assert.Contains("lab('ehealth-return'", routes);
        Assert.Contains("ehealthAuthCallback", page);
        Assert.Contains("query", page);
        Assert.Contains("String(q.code)", page);
        Assert.Contains("ehealthReturn", page);
        Assert.Contains("$router.replace(to)", page);
        Assert.Contains("returnUrl", page);
    }

    [Fact]
    public void Oidc_uses_the_labfront_client_with_laboratory_redirect_logout_and_silent_addresses()
    {
        var settings = File.ReadAllText(Path.Combine(RepoRoot(), "src", "MedLink.LIS.Web", "src", "config", "oidcSettings.js"));
        var envparser = File.ReadAllText(Path.Combine(RepoRoot(), "src", "MedLink.LIS.Web", "config", "envparser.js"));
        var security = File.ReadAllText(Path.Combine(RepoRoot(), "src", "MedLink.LIS.Web", "src", "boot", "security-oidc.js"));
        var boot = File.ReadAllText(Path.Combine(RepoRoot(), "src", "MedLink.LIS.Web", "src", "boot", "oidc.js"));

        Assert.Contains("LAB_CLIENT_ID = 'LabFront'", settings);
        Assert.Contains("client_id: clientId()", settings);
        Assert.Contains("redirect_uri: redirectUri()", settings);
        Assert.Contains("post_logout_redirect_uri: postLogoutRedirectUri()", settings);
        Assert.Contains("silent_redirect_uri: silentRedirectUri()", settings);
        Assert.Contains("automaticSilentRenew: true", settings);
        Assert.Contains("loginPath = '/account/login'", settings);

        Assert.Contains("'MisFront'", settings);
        Assert.Contains("'MisFrontImplicit'", settings);

        Assert.Contains("const LAB_CLIENT_ID = 'LabFront'", envparser);
        Assert.Contains("OIDC_REDIRECT_URI: LAB_ORIGIN + '/callback'", envparser);
        Assert.Contains("OIDC_POST_LOGOUT_REDIRECT_URI: LAB_ORIGIN + '/'", envparser);
        Assert.Contains("OIDC_SILENT_REDIREC_URI: '/statics/silent-renew.html'", envparser);
        Assert.Contains("OIDC_CLIENTID: clientId", envparser);

        Assert.Contains("buildSettings", security);
        Assert.Contains("post_logout_redirect_uri", security);
        Assert.Contains("forceReauthenticate", security);
        Assert.Contains("signinRedirect", security);
        Assert.Contains("buildSettings", boot);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "src", "MedLink.LIS.Web", "src", "pages", "admin"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Корінь репозиторію не знайдено");
    }
}
