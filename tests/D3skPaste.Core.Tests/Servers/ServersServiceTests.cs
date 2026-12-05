using D3skPaste.Contracts;
using D3skPaste.Core.Servers;
using D3skPaste.Core.Settings;
using D3skPaste.Tests.Shared;

namespace D3skPaste.Core.Tests.Servers;

public sealed class ServersServiceTests : IDisposable
{
    private const string Url = "https://jira.example.com/jira";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "d3skpaste-servers-" + Guid.NewGuid().ToString("N"));
    private readonly InMemorySecretStore _secrets = new();

    public ServersServiceTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private SettingsStore Store(string? folder = null) => new(new SettingsLocation(folder ?? Path.Combine(_root, "cfg")));

    private ServersService Service(SettingsStore? store = null) => new(store ?? Store(), _secrets);

    private static ServerInput Input(string? id = null, string url = Url, string? token = "tok-1", bool isDefault = false, bool allowHttp = false) =>
        new(id, "Main", ServerKind.Server, url, null, allowHttp, isDefault, token);

    private static AppException Refused(Action action) => Assert.Throws<AppException>(action);

    [Fact]
    public void Add_stores_the_server_in_settings_and_the_token_only_in_the_keychain()
    {
        var store = Store();
        var saved = Service(store).Save(Input());

        Assert.Equal([saved], store.Data.Servers);
        Assert.True(saved.IsDefault);
        Assert.Equal("tok-1", _secrets.Read(saved.Id));
        Assert.DoesNotContain("tok-1", File.ReadAllText(Path.Combine(_root, "cfg", SettingsLocation.FileName)));
    }

    [Fact]
    public void Add_without_a_token_is_refused_and_changes_nothing()
    {
        var service = Service();

        var error = Refused(() => service.Save(Input(token: " ")));

        Assert.Equal(ErrorCode.InvalidSettings, error.Error.Code);
        Assert.Contains(error.Error.FieldErrors!, e => e.Path == "token");
        Assert.Empty(service.List());
        Assert.Empty(_secrets.Entries);
    }

    [Fact]
    public void Http_needs_the_opt_in_and_https_is_the_default()
    {
        var service = Service();

        var error = Refused(() => service.Save(Input(url: "http://jira.example.com")));
        var saved = service.Save(Input(url: "http://jira.example.com", allowHttp: true));

        Assert.Contains(error.Error.FieldErrors!, e => e.Path == "baseUrl");
        Assert.Equal("http://jira.example.com", saved.BaseUrl);
    }

    [Theory]
    [InlineData("not a url")]
    [InlineData("ftp://jira.example.com")]
    [InlineData("https://user:pw@jira.example.com")]
    [InlineData("https://jira.example.com/?a=b")]
    public void A_malformed_address_is_refused(string url) =>
        Assert.Equal(ErrorCode.InvalidSettings, Refused(() => Service().Save(Input(url: url))).Error.Code);

    [Fact]
    public void Cloud_needs_an_email_and_server_drops_it()
    {
        var service = Service();

        var error = Refused(() => service.Save(Input() with { Kind = ServerKind.Cloud }));
        var server = service.Save(Input(url: "https://jira.example.com") with { Email = "me@example.com" });

        Assert.Contains(error.Error.FieldErrors!, e => e.Path == "email");
        Assert.Null(server.Email);
    }

    [Theory]
    [InlineData("https://jira.example.com/jira")]
    [InlineData("https://JIRA.example.com:443/jira/")]
    public void The_same_origin_and_path_is_refused_as_a_duplicate(string again)
    {
        var service = Service();
        service.Save(Input());

        var error = Refused(() => service.Save(Input(url: again)));

        Assert.Equal(ErrorCode.DuplicateServer, error.Error.Code);
        Assert.Single(service.List());
    }

    [Fact]
    public void Another_path_or_port_on_the_same_host_is_not_a_duplicate()
    {
        var service = Service();
        service.Save(Input());

        service.Save(Input(url: "https://jira.example.com/other"));
        service.Save(Input(url: "https://jira.example.com:8443/jira"));

        Assert.Equal(3, service.List().Count);
    }

    [Fact]
    public void Edit_with_a_blank_token_keeps_the_saved_one_and_a_new_token_replaces_it()
    {
        var service = Service();
        var id = service.Save(Input()).Id;

        service.Save(Input(id, token: null) with { Name = "Renamed" });
        Assert.Equal("tok-1", _secrets.Read(id));
        Assert.Equal("Renamed", service.List().Single().Name);

        service.Save(Input(id, token: "tok-2"));
        Assert.Equal("tok-2", _secrets.Read(id));
    }

    [Fact]
    public void Edit_of_an_unknown_id_is_refused()
    {
        Assert.Equal(ErrorCode.UnknownServer, Refused(() => Service().Save(Input("nope"))).Error.Code);
    }

    [Fact]
    public void Changing_the_address_without_a_new_token_is_refused_and_keeps_everything()
    {
        var service = Service();
        var id = service.Save(Input()).Id;

        var error = Refused(() => service.Save(Input(id, url: "https://evil.example.net/jira", token: null)));

        Assert.Contains(error.Error.FieldErrors!, e => e.Path == "token");
        Assert.Equal(Url, service.List().Single().BaseUrl);
        Assert.Equal("tok-1", _secrets.Read(id));
    }

    [Fact]
    public void Changing_the_address_with_a_new_token_stores_that_token()
    {
        var service = Service();
        var id = service.Save(Input()).Id;

        service.Save(Input(id, url: "https://other.example.com", token: "tok-9"));

        Assert.Equal("https://other.example.com", service.List().Single().BaseUrl);
        Assert.Equal("tok-9", _secrets.Read(id));
    }

    [Fact]
    public void Remove_deletes_the_server_and_its_token()
    {
        var service = Service();
        var id = service.Save(Input()).Id;

        service.Remove(id);

        Assert.Empty(service.List());
        Assert.Empty(_secrets.Entries);
        Assert.Equal(ErrorCode.UnknownServer, Refused(() => service.Remove(id)).Error.Code);
    }

    [Fact]
    public void Choosing_a_default_leaves_exactly_one()
    {
        var service = Service();
        var first = service.Save(Input()).Id;
        var second = service.Save(Input(url: "https://b.example.com")).Id;

        Assert.Equal(first, service.List().Single(s => s.IsDefault).Id);
        service.SetDefault(second);
        Assert.Equal(second, service.List().Single(s => s.IsDefault).Id);

        service.Save(Input(first, token: null, isDefault: true));
        Assert.Equal(first, service.List().Single(s => s.IsDefault).Id);
    }

    [Fact]
    public void A_saved_token_is_reused_only_for_exactly_the_saved_address()
    {
        var service = Service();
        var id = service.Save(Input()).Id;

        Assert.Equal("tok-1", service.ResolveToken(id, Url, null));
        Assert.Equal("tok-1", service.ResolveToken(id, "https://JIRA.example.com:443/jira/", ""));
        foreach (var other in new[] { "https://jira.example.com", "https://jira.example.com/jira/sub", "http://jira.example.com/jira", "https://jira.example.com:8443/jira", "https://evil.example.net/jira" })
        {
            var error = Refused(() => service.ResolveToken(id, other, null));
            Assert.Equal(ErrorCode.InvalidSettings, error.Error.Code);
            Assert.DoesNotContain("tok-1", error.Error.Message);
        }

        Assert.Equal(ErrorCode.InvalidSettings, Refused(() => service.ResolveToken("unknown", Url, null)).Error.Code);
        Assert.Equal(ErrorCode.InvalidSettings, Refused(() => service.ResolveToken(null, Url, null)).Error.Code);
        Assert.Equal("typed", service.ResolveToken(null, "https://new.example.com", "typed"));
    }

    [Fact]
    public void A_keychain_failure_on_add_changes_nothing_and_says_why()
    {
        var store = Store();
        _secrets.Failure = new AppException(ErrorCode.SecretStoreUnavailable);

        var error = Refused(() => Service(store).Save(Input()));

        Assert.Equal(ErrorCode.SecretStoreUnavailable, error.Error.Code);
        Assert.Empty(store.Data.Servers);
        Assert.False(File.Exists(Path.Combine(_root, "cfg", SettingsLocation.FileName)));
    }

    [Fact]
    public void A_keychain_failure_on_edit_or_remove_changes_nothing()
    {
        var store = Store();
        var service = Service(store);
        var id = service.Save(Input()).Id;
        var before = store.Data.Servers;
        _secrets.Failure = new AppException(ErrorCode.SecretStoreUnavailable);

        Assert.Equal(ErrorCode.SecretStoreUnavailable, Refused(() => service.Save(Input(id, token: "tok-2") with { Name = "X" })).Error.Code);
        Assert.Equal(ErrorCode.SecretStoreUnavailable, Refused(() => service.Remove(id)).Error.Code);

        Assert.Equal(before, store.Data.Servers);
        Assert.Equal(before, Store().Data.Servers);
        _secrets.Failure = null;
        Assert.Equal("tok-1", _secrets.Read(id));
    }

    [Fact]
    public void A_settings_write_failure_after_the_keychain_write_restores_the_keychain()
    {
        var blocker = Path.Combine(_root, "blocker");
        var store = Store(Path.Combine(blocker, "cfg"));
        var service = Service(store);
        var id = service.Save(Input()).Id;
        File.Delete(Path.Combine(blocker, "cfg", SettingsLocation.FileName));
        Directory.Delete(blocker, recursive: true);
        File.WriteAllText(blocker, "a file where the folder should be");
        var before = store.Data.Servers;

        var edit = Refused(() => service.Save(Input(id, token: "tok-2") with { Name = "X" }));
        var add = Refused(() => service.Save(Input(url: "https://b.example.com", token: "tok-3")));
        var remove = Refused(() => service.Remove(id));

        Assert.All(new[] { edit, add, remove }, e => Assert.Equal(ErrorCode.InvalidSettings, e.Error.Code));
        Assert.Equal(before, store.Data.Servers);
        Assert.Equal("tok-1", _secrets.Read(id));
        Assert.Equal([id], _secrets.Entries.Keys);
    }
}
