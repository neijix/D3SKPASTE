using System.Text.RegularExpressions;
using D3skPaste.Contracts;
using D3skPaste.Core.Formats;
using D3skPaste.Core.Settings;
using Microsoft.Extensions.Time.Testing;

namespace D3skPaste.Core.Tests.Settings;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "d3skpaste-settings-" + Guid.NewGuid().ToString("N"));

    public SettingsStoreTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Folder => Path.Combine(_root, "cfg");

    private string File_ => Path.Combine(Folder, SettingsLocation.FileName);

    private SettingsStore Open(FakeTimeProvider? clock = null) => new(new SettingsLocation(Folder), clock);

    private static void AssertSame(JiraFormat expected, JiraFormat actual)
    {
        Assert.Equal(expected.Fields, actual.Fields);
        Assert.Equal(expected with { Fields = [] }, actual with { Fields = [] });
    }

    private static JiraServer Server(string id = "s1", string name = "Main") =>
        new(id, name, ServerKind.Server, "https://jira.example.com/jira", null, false, true);

    [Fact]
    public void Nothing_stored_gives_defaults_and_no_notice()
    {
        var store = Open();

        Assert.Empty(store.Data.Servers);
        Assert.Equal(FormatDefaults.Set, store.Data.Formats);
        Assert.Null(store.Notice);
        Assert.False(Directory.Exists(Folder));
    }

    [Fact]
    public void Servers_and_formats_survive_a_restart()
    {
        var list = FormatDefaults.List with { HeaderColor = "#112233", Footer = false };
        var data = new SettingsData([Server(), Server("s2", "Cloud") with { Kind = ServerKind.Cloud, Email = "me@example.com", IsDefault = false }], new FormatSet(FormatDefaults.Single, list));

        Open().Save(data);
        var again = Open();

        Assert.Null(again.Notice);
        Assert.Equal(data.Servers, again.Data.Servers);
        AssertSame(list, again.Data.Formats.List);
        AssertSame(FormatDefaults.Single, again.Data.Formats.Single);
    }

    [Fact]
    public void Saved_file_has_no_token_member_and_leaves_no_temp_file()
    {
        Open().Save(new SettingsData([Server()], FormatDefaults.Set));

        var text = File.ReadAllText(File_).ToLowerInvariant();
        Assert.DoesNotContain("token", text);
        Assert.Equal([SettingsLocation.FileName], Directory.GetFiles(Folder).Select(Path.GetFileName));
    }

    [Fact]
    public void A_second_save_replaces_the_first()
    {
        var store = Open();
        store.Save(new SettingsData([Server()], FormatDefaults.Set));
        store.Save(new SettingsData([], FormatDefaults.Set));

        Assert.Empty(Open().Data.Servers);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{\"servers\":[{\"id\":\"a\"}],\"formats\":null}")]
    public void Corrupt_file_gives_defaults_a_notice_and_is_kept_aside(string content)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(File_, content);
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero));

        var store = Open(clock);

        Assert.Equal(FormatDefaults.Set, store.Data.Formats);
        Assert.Empty(store.Data.Servers);
        Assert.NotNull(store.Notice);
        Assert.False(File.Exists(File_));
        var kept = Assert.Single(Directory.GetFiles(Folder));
        Assert.Contains("corrupt", Path.GetFileName(kept));
        Assert.Equal(content, File.ReadAllText(kept));
        Assert.Contains(Path.GetFileName(kept), store.Notice);
    }

    [Fact]
    public void An_invalid_format_counts_as_corrupt()
    {
        Directory.CreateDirectory(Folder);
        new SettingsStore(new SettingsLocation(Folder)).Save(new SettingsData([], FormatDefaults.Set with { List = FormatDefaults.List with { HeaderColor = "#112233" } }));
        File.WriteAllText(File_, File.ReadAllText(File_).Replace("#112233", "red"));

        var store = Open();

        Assert.NotNull(store.Notice);
        Assert.Equal(FormatDefaults.Set, store.Data.Formats);
    }

    [Fact]
    public void Two_corrupt_files_in_one_second_both_stay()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero));
        Directory.CreateDirectory(Folder);
        File.WriteAllText(File_, "{ one");
        _ = Open(clock);
        File.WriteAllText(File_, "{ two");
        _ = Open(clock);

        Assert.Equal(2, Directory.GetFiles(Folder).Length);
    }

    [Fact]
    public void None_keeps_defaults_in_memory_and_writes_nothing()
    {
        var store = new SettingsStore(new SettingsLocation(null));
        var data = new SettingsData([Server()], FormatDefaults.Set);

        store.Save(data);

        Assert.Equal(data.Servers, store.Data.Servers);
        Assert.Null(store.Notice);
        Assert.False(Directory.Exists(Folder));
    }

    [Fact]
    public void Save_failure_is_a_typed_error_and_keeps_the_old_data()
    {
        var store = Open();
        store.Save(new SettingsData([Server()], FormatDefaults.Set));
        File.Delete(File_);
        Directory.CreateDirectory(File_);

        var ex = Assert.Throws<AppException>(() => store.Save(new SettingsData([], FormatDefaults.Set)));

        Assert.Equal(ErrorCode.InvalidSettings, ex.Error.Code);
        Assert.Single(store.Data.Servers);
    }

    [Fact]
    public void Saving_an_invalid_format_is_refused_with_field_errors()
    {
        var store = Open();

        var ex = Assert.Throws<AppException>(() => store.Save(new SettingsData([], FormatDefaults.Set with { Single = FormatDefaults.Single with { Fields = [] } })));

        Assert.Equal(ErrorCode.InvalidSettings, ex.Error.Code);
        Assert.NotEmpty(ex.Error.FieldErrors!);
        Assert.False(File.Exists(File_));
    }

    [Fact]
    public void A_formats_change_cannot_run_inside_a_servers_change_so_neither_is_lost()
    {
        var store = Open();
        var other = new Thread(() => store.Update(d => d with { Formats = d.Formats with { List = FormatDefaults.List with { Footer = false } } }));

        store.Update(d =>
        {
            other.Start();
            // The formats change gets no turn while this one holds the store's gate.
            Assert.False(other.Join(TimeSpan.FromMilliseconds(300)), "the formats change ran inside the servers change");
            return d with { Servers = [Server()] };
        });
        other.Join();

        Assert.Single(store.Data.Servers);
        Assert.False(store.Data.Formats.List.Footer);
        Assert.False(Open().Data.Formats.List.Footer);
        Assert.Single(Open().Data.Servers);
    }

    [Fact]
    public void A_throwing_or_invalid_change_leaves_memory_and_file_unchanged()
    {
        var store = Open();
        store.Save(new SettingsData([Server()], FormatDefaults.Set));

        Assert.Throws<InvalidOperationException>(() => { store.Update(_ => throw new InvalidOperationException()); });
        var bad = Assert.Throws<AppException>(() => { store.Update(d => d with { Servers = [], Formats = d.Formats with { List = FormatDefaults.List with { HeaderColor = "x" } } }); });

        Assert.Equal(ErrorCode.InvalidSettings, bad.Error.Code);
        Assert.Single(store.Data.Servers);
        Assert.Single(Open().Data.Servers);
    }

    [Fact]
    public void A_null_format_field_counts_as_corrupt_and_is_kept_aside()
    {
        Directory.CreateDirectory(Folder);
        new SettingsStore(new SettingsLocation(Folder)).Save(new SettingsData([], FormatDefaults.Set));
        var json = File.ReadAllText(File_);
        File.WriteAllText(File_, Regex.Replace(json, @"""fields"":\s*\[", "$&null,", RegexOptions.None, TimeSpan.FromSeconds(1)));

        var store = Open();

        Assert.NotNull(store.Notice);
        Assert.Equal(FormatDefaults.Set, store.Data.Formats);
        Assert.Contains(Directory.GetFiles(Folder), f => Path.GetFileName(f).Contains("corrupt"));
    }

    [Theory]
    [InlineData("https://user:pw@jira.example.com")]
    [InlineData("https://jira.example.com/?a=1")]
    [InlineData("https://jira.example.com/#frag")]
    [InlineData("ftp://jira.example.com")]
    public void A_stored_server_address_that_would_not_pass_adding_counts_as_corrupt(string url)
    {
        Directory.CreateDirectory(Folder);
        new SettingsStore(new SettingsLocation(Folder)).Save(new SettingsData([Server()], FormatDefaults.Set));
        File.WriteAllText(File_, File.ReadAllText(File_).Replace("https://jira.example.com/jira", url));

        var store = Open();

        Assert.NotNull(store.Notice);
        Assert.Empty(store.Data.Servers);
    }
}

public class SettingsLocationTests
{
    private static Func<string, string?> Env(string? value) => name => name == SettingsLocation.EnvironmentVariable ? value : null;

    [Fact]
    public void The_override_wins_for_both_identities()
    {
        Assert.Equal("/x/cfg", SettingsLocation.Resolve(Identity.Dev, Env("/x/cfg"), "/repo", "/appdata").Folder);
        Assert.Equal("/x/cfg", SettingsLocation.Resolve(Identity.Installed, Env("/x/cfg"), "/repo", "/appdata").Folder);
    }

    [Theory]
    [InlineData("none")]
    [InlineData("NONE")]
    [InlineData(" None ")]
    public void None_means_no_folder(string value)
    {
        Assert.Null(SettingsLocation.Resolve(Identity.Dev, Env(value), "/repo", "/appdata").Folder);
    }

    [Fact]
    public void A_source_run_uses_the_checkouts_config_local()
    {
        var folder = SettingsLocation.Resolve(Identity.Dev, Env(null), "/repo", "/appdata").Folder;

        Assert.Equal(Path.Combine("/repo", "config.local"), folder);
    }

    [Fact]
    public void An_installed_copy_uses_the_app_data_folder()
    {
        var folder = SettingsLocation.Resolve(Identity.Installed, Env(""), "/repo", "/appdata").Folder;

        Assert.Equal(Path.Combine("/appdata", "D3SKPASTE"), folder);
    }

    [Fact]
    public void A_source_run_without_a_checkout_falls_back_to_the_dev_app_data_folder()
    {
        var folder = SettingsLocation.Resolve(Identity.Dev, Env(null), null, "/appdata").Folder;

        Assert.Equal(Path.Combine("/appdata", "D3SKPASTE-dev"), folder);
    }
}
