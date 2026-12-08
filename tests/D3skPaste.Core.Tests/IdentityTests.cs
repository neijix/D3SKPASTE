using System.Security.Cryptography;
using System.Text.Json;

namespace D3skPaste.Core.Tests;

public class IdentityTests
{
    private static JsonElement Fixture()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "D3skPaste.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(dir.FullName, "tests", "fixtures", "identity", "extension-keys.json"))).RootElement;
    }

    [Fact]
    public void Source_run_is_the_dev_identity()
    {
        Assert.Same(Identity.Dev, Identity.Current);
        Assert.False(Identity.Current.IsInstalled);
    }

    [Fact]
    public void Installed_and_dev_follow_the_identity_table()
    {
        var i = Identity.Installed;
        Assert.Equal(("installed", 4870, "io.d3skpaste.host", "d3skpaste_session", "D3SKPASTE", true),
            (i.Name, i.Port, i.HostName, i.SessionCookieName, i.KeychainPrefix, i.CanApplyUpdate));
        Assert.Equal("d3skpaste-7", i.InstanceName("7"));
        Assert.False(i.UsesCheckoutConfig);

        var d = Identity.Dev;
        Assert.Equal(("dev", 4871, "io.d3skpaste.host.dev", "d3skpaste_dev_session", "D3SKPASTE-dev", false),
            (d.Name, d.Port, d.HostName, d.SessionCookieName, d.KeychainPrefix, d.CanApplyUpdate));
        Assert.Equal("d3skpaste-dev-7", d.InstanceName("7"));
        Assert.True(d.UsesCheckoutConfig);
        Assert.Equal(d.KeychainPrefix, d.AutostartEntry);
    }

    [Fact]
    public void Two_identities_never_share_a_side_by_side_resource()
    {
        var (i, d) = (Identity.Installed, Identity.Dev);
        Assert.NotEqual(i.Port, d.Port);
        Assert.NotEqual(i.HostName, d.HostName);
        Assert.NotEqual(i.InstanceName("u"), d.InstanceName("u"));
        Assert.NotEqual(i.SessionCookieName, d.SessionCookieName);
        Assert.NotEqual(i.KeychainPrefix, d.KeychainPrefix);
        Assert.NotEqual(i.ExtensionId, d.ExtensionId);
        Assert.NotEqual(i.ExtensionName, d.ExtensionName);
    }

    [Theory]
    [InlineData("installed")]
    [InlineData("dev")]
    public void Extension_id_derives_from_the_public_key_and_matches_the_fixture(string name)
    {
        var identity = Identity.FromName(name);
        var fixture = Fixture().GetProperty(name);

        Assert.Equal(fixture.GetProperty("publicKey").GetString(), identity.ExtensionPublicKey);
        Assert.Equal(fixture.GetProperty("id").GetString(), identity.ExtensionId);
        Assert.Equal(fixture.GetProperty("name").GetString(), identity.ExtensionName);
        Assert.Equal(identity.ExtensionId, Identity.DeriveExtensionId(identity.ExtensionPublicKey));
        string[] legacy = fixture.TryGetProperty("legacyIds", out var ids) ? [.. ids.EnumerateArray().Select(e => e.GetString()!)] : [];
        Assert.Equal([identity.ExtensionId, .. legacy], identity.ExtensionIds);
    }

    [Fact]
    public void Only_the_installed_extension_comes_from_the_chrome_web_store()
    {
        Assert.Equal("https://chromewebstore.google.com/detail/" + Identity.Installed.ExtensionId, Identity.Installed.ExtensionStoreUrl);
        Assert.Null(Identity.Dev.ExtensionStoreUrl);
        Assert.Empty(Identity.Dev.ExtensionIds.Skip(1));
        Assert.DoesNotContain(Identity.Dev.ExtensionId, Identity.Installed.ExtensionIds);
    }

    [Theory]
    [InlineData("installed")]
    [InlineData("dev")]
    public void Extension_id_is_32_letters_a_to_p_from_a_real_rsa_key(string name)
    {
        var identity = Identity.FromName(name);

        Assert.Matches("^[a-p]{32}$", identity.ExtensionId);
        using var rsa = RSA.Create();
        rsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(identity.ExtensionPublicKey), out _);
        Assert.Equal(2048, rsa.KeySize);
    }

    [Fact]
    public void No_private_key_material_is_in_the_identity_fixture()
    {
        var text = Fixture().GetRawText();

        Assert.DoesNotContain("PRIVATE", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("BEGIN", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Unknown_identity_name_is_refused()
    {
        Assert.Throws<ArgumentException>(() => Identity.FromName("beta"));
    }

    [Fact]
    public void Constants_follow_the_limits_table()
    {
        Assert.Equal(TimeSpan.FromSeconds(20), Constants.JiraRequestTimeout);
        Assert.Equal(10 * 1024 * 1024, Constants.JiraMaxAnswerBytes);
        Assert.Equal(100, Constants.JiraPageSize);
        Assert.Equal(500, Constants.MaxIssuesPerList);
        Assert.Equal(500, Constants.MaxCapturedRows);
        Assert.Equal(1024 * 1024, Constants.MaxBrowserRequestBytes);
        Assert.Equal(256 * 1024, Constants.MaxBrowserAnswerBytes);
        Assert.Equal(64 * 1024, Constants.MaxImageBytes);
        Assert.Equal((20, TimeSpan.FromMinutes(30)), (Constants.PreviewsKept, Constants.PreviewMaxAge));
        Assert.Equal(2 * 1024 * 1024, Constants.ChannelFrameMaxBytes);
        Assert.Equal(TimeSpan.FromSeconds(60), Constants.ChannelRequestTimeout);
        Assert.Equal(TimeSpan.FromSeconds(60), Constants.OneTimeTokenLife);
        Assert.Equal(TimeSpan.FromHours(12), Constants.SessionLife);
        Assert.Equal(TimeSpan.FromSeconds(15), Constants.HostWaitForApp);
        Assert.Equal((10, TimeSpan.FromMilliseconds(50)), (Constants.ClipboardRetries, Constants.ClipboardRetryDelay));
        Assert.Equal(TimeSpan.FromSeconds(30), Constants.InstallerWaitForAppQuit);
    }
}
