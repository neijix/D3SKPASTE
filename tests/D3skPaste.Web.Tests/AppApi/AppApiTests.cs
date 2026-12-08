using System.Net;
using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Core.Seams;
using D3skPaste.Web.Endpoints;

namespace D3skPaste.Web.Tests.AppApi;

/// <summary>AC12 and AC13: the General page's API; the updater and the login entry stay behind their seams.</summary>
public class AppApiTests
{
    private static readonly AppFacts InstalledFacts = new("1.2.3", Identity.Installed, "C:/Example/apps/d3skpaste/extension");
    private static readonly AppFacts DevFacts = new("1.2.3", Identity.Dev, "C:/Example/src/extension");

    private static UpdateState Update(UpdateStatus status, double? progress = null, string? reason = null) =>
        new(status, "1.2.3", status == UpdateStatus.Available ? "1.3.0" : null, progress, reason);

    public static TheoryData<string, string> Routes => new()
    {
        { "GET", "/api/app" },
        { "PUT", "/api/app/autostart" },
        { "GET", "/api/app/extension" },
        { "GET", "/api/app/update" },
        { "POST", "/api/app/update/check" },
        { "POST", "/api/app/update/install" },
    };

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Every_route_is_refused_without_a_session_and_touches_no_seam(string method, string path)
    {
        var autostart = new FakeAutostart();
        var updater = new FakeUpdater(Update(UpdateStatus.Available));
        using var rig = await AppApiRig.StartAsync(autostart, updater, InstalledFacts);

        using var response = await rig.SendAsync(new HttpMethod(method), path, method == "PUT" ? new AutostartRequest(true) : null, signedIn: false);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(autostart.Calls);
        Assert.Equal((0, 0), (updater.Checks, updater.Installs));
    }

    [Fact]
    public async Task Read_app_gives_version_identity_the_update_right_and_the_login_state()
    {
        using var rig = await AppApiRig.StartAsync(new FakeAutostart(AutostartState.Stale), new FakeUpdater(Update(UpdateStatus.Idle)), InstalledFacts);

        using var response = await rig.SendAsync(HttpMethod.Get, "/api/app");
        var json = await rig.ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("1.2.3", json.GetProperty("version").GetString());
        Assert.Equal("installed", json.GetProperty("identity").GetString());
        Assert.True(json.GetProperty("canApplyUpdate").GetBoolean());
        Assert.Equal("Stale", json.GetProperty("autostart").GetString());
    }

    [Fact]
    public async Task A_copy_run_from_source_cannot_apply_updates()
    {
        using var rig = await AppApiRig.StartAsync(new FakeAutostart(), new FakeUpdater(Update(UpdateStatus.Idle)), DevFacts);

        var json = await rig.ReadJsonAsync(await rig.SendAsync(HttpMethod.Get, "/api/app"));

        Assert.False(json.GetProperty("canApplyUpdate").GetBoolean());
        Assert.Equal("dev", json.GetProperty("identity").GetString());
    }

    [Fact]
    public async Task Without_registered_facts_the_build_version_is_reported()
    {
        using var rig = await AppApiRig.StartAsync(new FakeAutostart(), new FakeUpdater(Update(UpdateStatus.Idle)));

        var info = await rig.ReadAsync<AppInfo>(await rig.SendAsync(HttpMethod.Get, "/api/app"));

        Assert.Matches(@"^\d+\.\d+\.\d+", info.Version);
        Assert.DoesNotContain('+', info.Version);
    }

    [Theory]
    [InlineData(true, AutostartState.Off, "On")]
    [InlineData(false, AutostartState.On, "Off")]
    [InlineData(true, AutostartState.Stale, "On")]
    [InlineData(false, AutostartState.Stale, "Off")]
    public async Task Autostart_is_turned_on_and_off_and_a_stale_entry_is_repaired_or_removed(bool enabled, AutostartState before, string after)
    {
        var autostart = new FakeAutostart(before);
        using var rig = await AppApiRig.StartAsync(autostart, new FakeUpdater(Update(UpdateStatus.Idle)), InstalledFacts);

        using var response = await rig.SendAsync(HttpMethod.Put, "/api/app/autostart", new AutostartRequest(enabled));
        var json = await rig.ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([enabled], autostart.Calls);
        Assert.Equal(after, json.GetProperty("autostart").GetString());
    }

    [Fact]
    public async Task A_failing_login_entry_is_the_typed_error_and_not_a_success()
    {
        var autostart = new FakeAutostart { Fails = true };
        using var rig = await AppApiRig.StartAsync(autostart, new FakeUpdater(Update(UpdateStatus.Idle)), InstalledFacts);

        using var response = await rig.SendAsync(HttpMethod.Put, "/api/app/autostart", new AutostartRequest(true));
        var problem = await rig.ReadAsync<ApiProblem>(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ErrorCode.InvalidSettings, problem.Code);
    }

    [Fact]
    public async Task The_installed_extension_install_points_to_the_store_for_three_browsers()
    {
        using var rig = await AppApiRig.StartAsync(new FakeAutostart(), new FakeUpdater(Update(UpdateStatus.Idle)), InstalledFacts);

        var install = await rig.ReadAsync<ExtensionInstall>(await rig.SendAsync(HttpMethod.Get, "/api/app/extension"));

        Assert.Equal(Identity.Installed.ExtensionName, install.ExtensionName);
        Assert.Equal(Identity.Installed.ExtensionId, install.ExtensionId);
        Assert.Equal("https://chromewebstore.google.com/detail/" + Identity.Installed.ExtensionId, install.StoreUrl);
        Assert.Equal(["Chrome", "Edge", "Brave"], install.Browsers.Select(b => b.Browser));
        Assert.Equal(["chrome://extensions", "edge://extensions", "brave://extensions"], install.Browsers.Select(b => b.ExtensionsPage));
        Assert.All(install.Browsers, b => Assert.DoesNotContain(b.Steps, s => s.Contains("Load unpacked", StringComparison.Ordinal)));
        Assert.All(install.Browsers, b => Assert.Contains(b.Steps, s => s.Contains("Chrome Web Store", StringComparison.Ordinal)));
        Assert.All(install.Browsers, b => Assert.Contains(b.Steps, s => s.Contains("Grant access", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task The_dev_extension_install_names_the_folder_to_load_unpacked()
    {
        using var rig = await AppApiRig.StartAsync(new FakeAutostart(), new FakeUpdater(Update(UpdateStatus.Idle)), DevFacts);

        var install = await rig.ReadAsync<ExtensionInstall>(await rig.SendAsync(HttpMethod.Get, "/api/app/extension"));

        Assert.Equal("C:/Example/src/extension", install.Folder);
        Assert.Equal(Identity.Dev.ExtensionId, install.ExtensionId);
        Assert.Null(install.StoreUrl);
        Assert.Equal(["Chrome", "Edge", "Brave"], install.Browsers.Select(b => b.Browser));
        Assert.All(install.Browsers, b => Assert.Contains(b.Steps, s => s.Contains("Load unpacked", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Update_state_shows_progress_from_zero_to_one_only_while_downloading()
    {
        var updater = new FakeUpdater(Update(UpdateStatus.Downloading, 0.5));
        using var rig = await AppApiRig.StartAsync(new FakeAutostart(), updater, InstalledFacts);

        var half = await rig.ReadAsync<UpdateState>(await rig.SendAsync(HttpMethod.Get, "/api/app/update"));
        updater.State = Update(UpdateStatus.Downloading, 7);
        var over = await rig.ReadAsync<UpdateState>(await rig.SendAsync(HttpMethod.Get, "/api/app/update"));
        updater.State = Update(UpdateStatus.Verifying, 1);
        var done = await rig.ReadAsync<UpdateState>(await rig.SendAsync(HttpMethod.Get, "/api/app/update"));

        Assert.Equal(0.5, half.Progress);
        Assert.Equal(1.0, over.Progress);
        Assert.Null(done.Progress);
    }

    [Fact]
    public async Task A_refused_release_shows_its_reason()
    {
        var updater = new FakeUpdater(Update(UpdateStatus.Refused, reason: "The release is not signed with the pinned key."));
        using var rig = await AppApiRig.StartAsync(new FakeAutostart(), updater, InstalledFacts);

        var state = await rig.ReadAsync<UpdateState>(await rig.SendAsync(HttpMethod.Get, "/api/app/update"));

        Assert.Equal(UpdateStatus.Refused, state.Status);
        Assert.Equal("The release is not signed with the pinned key.", state.Reason);
    }

    [Fact]
    public async Task Check_runs_the_updater_and_returns_its_state()
    {
        var updater = new FakeUpdater(Update(UpdateStatus.Idle));
        using var rig = await AppApiRig.StartAsync(new FakeAutostart(), updater, InstalledFacts);

        using var response = await rig.SendAsync(HttpMethod.Post, "/api/app/update/check");
        var state = await rig.ReadAsync<UpdateState>(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, updater.Checks);
        Assert.Equal(UpdateStatus.UpToDate, state.Status);
    }

    [Fact]
    public async Task A_build_without_the_updater_answers_not_in_this_build_to_check_and_install()
    {
        using var rig = await AppApiRig.StartAsync(new FakeAutostart(), new NullUpdater("1.2.3"), InstalledFacts);

        var state = await rig.ReadAsync<UpdateState>(await rig.SendAsync(HttpMethod.Get, "/api/app/update"));
        using var check = await rig.SendAsync(HttpMethod.Post, "/api/app/update/check");
        using var install = await rig.SendAsync(HttpMethod.Post, "/api/app/update/install");

        Assert.Equal(UpdateStatus.NotInThisBuild, state.Status);
        Assert.Equal(HttpStatusCode.Conflict, check.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, install.StatusCode);
        Assert.Equal(ErrorCode.NotInThisBuild, (await rig.ReadAsync<ApiProblem>(install)).Code);
    }

    [Fact]
    public async Task Install_of_an_available_release_starts_once_and_answers_202_with_the_state()
    {
        var updater = new FakeUpdater(Update(UpdateStatus.Available));
        using var rig = await AppApiRig.StartAsync(new FakeAutostart(), updater, InstalledFacts);

        using var first = await rig.SendAsync(HttpMethod.Post, "/api/app/update/install");
        using var second = await rig.SendAsync(HttpMethod.Post, "/api/app/update/install");
        var state = await rig.ReadAsync<UpdateState>(first);

        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
        Assert.Equal(1, updater.Installs);
        Assert.Equal(UpdateStatus.Downloading, state.Status);
        Assert.Equal(0, state.Progress);
    }

    [Theory]
    [InlineData(UpdateStatus.Idle)]
    [InlineData(UpdateStatus.UpToDate)]
    [InlineData(UpdateStatus.Refused)]
    [InlineData(UpdateStatus.Failed)]
    public async Task Install_without_an_available_release_is_refused_and_starts_nothing(UpdateStatus status)
    {
        var updater = new FakeUpdater(Update(status));
        using var rig = await AppApiRig.StartAsync(new FakeAutostart(), updater, InstalledFacts);

        using var response = await rig.SendAsync(HttpMethod.Post, "/api/app/update/install");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ErrorCode.UpdateRefused, (await rig.ReadAsync<ApiProblem>(response)).Code);
        Assert.Equal(0, updater.Installs);
    }

    [Fact]
    public async Task A_copy_run_from_source_refuses_install_even_when_a_release_is_available()
    {
        var updater = new FakeUpdater(Update(UpdateStatus.Available));
        using var rig = await AppApiRig.StartAsync(new FakeAutostart(), updater, DevFacts);

        using var response = await rig.SendAsync(HttpMethod.Post, "/api/app/update/install");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ErrorCode.UpdateRefused, (await rig.ReadAsync<ApiProblem>(response)).Code);
        Assert.Equal(0, updater.Installs);
    }
}
