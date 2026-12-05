using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using D3skPaste.App.Lifecycle;
using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Core.Bridge;
using D3skPaste.Core.Seams;
using D3skPaste.Core.Settings;
using D3skPaste.Platform;
using D3skPaste.Platform.Ipc;
using D3skPaste.Web.Endpoints;
using D3skPaste.Web.Session;
using Microsoft.Extensions.DependencyInjection;

namespace D3skPaste.App.Tests.Composition;

/// <summary>AC9, AC12, AC13: the modules are listed once, every service resolves, and a real host on a free port works.</summary>
public class CompositionTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Core_modules_are_listed_once_with_distinct_names() =>
        AssertListedOnce(typeof(CoreModule).Assembly, CoreModule.Parts, typeof(CoreModule));

    [Fact]
    public void Platform_modules_are_listed_once_with_distinct_names() =>
        AssertListedOnce(typeof(PlatformModule).Assembly, PlatformModule.Parts, typeof(PlatformModule));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_registered_service_resolves_with_either_updater_switch(bool includeUpdater)
    {
        if (includeUpdater && !D3skPaste.App.Composition.BuildHasUpdater)
        {
            return; // The public build has no updater to include; its own run covers the other half.
        }

        using var rig = new CompositionRig(includeUpdater);
        using var app = D3skPaste.App.Composition.Build(rig.Options);
        var wanted = new[]
        {
            typeof(SettingsStore), typeof(IHttp), typeof(IAutostart), typeof(IUpdater), typeof(AppFacts), typeof(BridgeStatus),
            typeof(IBridgeActions), typeof(BridgeHandler), typeof(PageSessions), typeof(PageLauncher), typeof(ISecretStore),
            typeof(IClipboard), typeof(IPageOpener), typeof(Platform.HostRegistration.IHostRegistration),
        };

        var ours = rig.Services!.Where(d => d.ServiceType.Namespace?.StartsWith("D3skPaste", StringComparison.Ordinal) == true)
            .Select(d => d.ServiceType).Distinct().ToList();

        Assert.All(wanted, type => Assert.Contains(type, ours));
        Assert.All(ours, type => Assert.NotNull(app.Services.GetRequiredService(type)));
        var status = app.Services.GetRequiredService<IUpdater>().State.Status;
        Assert.Equal(includeUpdater ? UpdateStatus.Idle : UpdateStatus.NotInThisBuild, status);
    }

    [Fact]
    public async Task A_real_host_serves_the_page_exchanges_a_token_refuses_without_one_and_answers_the_bridge()
    {
        await using var rig = new CompositionRig();
        await using var runtime = await AppRuntime.StartAsync(rig.Options, Ct);
        Assert.NotNull(runtime);
        using var client = NewClient(rig.Port);

        var index = await client.GetAsync("/", Ct);
        var unsigned = await client.GetAsync("/api/app", Ct);
        var (cookie, secret) = await SignInAsync(runtime, rig, client);
        var signed = await Send(client, HttpMethod.Get, "/api/app", cookie, secret);
        var cookieOnly = await Send(client, HttpMethod.Get, "/api/app", cookie, null);
        var status = await BridgeStatusAsync(rig.Channel);

        Assert.Equal("<p>pages</p>", await index.Content.ReadAsStringAsync(Ct));
        Assert.False(unsigned.IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.OK, signed.StatusCode);
        Assert.False(cookieOnly.IsSuccessStatusCode);
        Assert.True(status.Ok);
        Assert.Equal(Identity.Current.Name, status.Status!.Identity);
    }

    [Fact]
    public async Task Shutdown_releases_the_port_and_the_channel()
    {
        await using var rig = new CompositionRig();
        var runtime = await AppRuntime.StartAsync(rig.Options, Ct);
        Assert.NotNull(runtime);

        await runtime.DisposeAsync();

        Assert.Equal(QuitResult.NotRunning, await LifecycleChannel.QuitAsync(rig.Channel, Ct));
        var listener = new TcpListener(IPAddress.Loopback, rig.Port);
        listener.Start();
        listener.Stop();
    }

    [Fact]
    public async Task A_second_start_gets_no_runtime_and_the_first_opens_the_preview()
    {
        await using var rig = new CompositionRig();
        await using var first = await AppRuntime.StartAsync(rig.Options, Ct);
        using var other = new CompositionRig();
        var second = await AppRuntime.StartAsync(other.Options with { ChannelName = rig.Channel }, Ct);

        Assert.NotNull(first);
        Assert.Null(second);
        Assert.Equal("/preview", Assert.Single(rig.Opener.Opened).AbsolutePath);
        Assert.Empty(other.Opener.Opened);
    }

    [Fact]
    public async Task The_quit_message_and_the_bridge_and_the_tray_end_in_the_one_quit_path()
    {
        await using var rig = new CompositionRig();
        await using var runtime = await AppRuntime.StartAsync(rig.Options, Ct);
        var actions = runtime!.Host.Services.GetRequiredService<AppActions>();

        actions.Quit();
        runtime.Host.Services.GetRequiredService<IBridgeActions>().Quit();
        var result = await LifecycleChannel.QuitAsync(rig.Channel, Ct);
        await SpinUntil(() => rig.Quits >= 3);

        Assert.Equal(QuitResult.Quit, result);
        Assert.Same(actions, runtime.Host.Services.GetRequiredService<IBridgeActions>());
        Assert.Equal(3, rig.Quits);
    }

    [Fact]
    public async Task A_taken_port_is_the_typed_error_and_no_page_is_opened_so_no_token_leaves()
    {
        await using var rig = new CompositionRig();
        using var squatter = new TcpListener(IPAddress.Loopback, rig.Port);
        squatter.Start();

        await using var runtime = await AppRuntime.StartAsync(rig.Options, Ct);

        Assert.NotNull(runtime);
        Assert.Equal(ErrorCode.PortInUse, runtime.PageServerError!.Code);
        var actions = runtime.Host.Services.GetRequiredService<AppActions>();
        Assert.Equal(ErrorCode.PortInUse, Assert.Throws<AppException>(actions.OpenPreview).Error.Code);
        Assert.Equal(ErrorCode.PortInUse, Assert.Throws<AppException>(actions.OpenSettings).Error.Code);
        Assert.Empty(rig.Opener.Opened);
        var problems = StartupTasks.RunAll(runtime.Host.Services, runtime.PageServerError);
        Assert.Equal(ErrorCode.PortInUse, problems[0].Code);
    }

    [Fact]
    public async Task The_page_opener_gets_a_fresh_token_in_the_fragment_for_each_open()
    {
        await using var rig = new CompositionRig();
        await using var runtime = await AppRuntime.StartAsync(rig.Options, Ct);
        var actions = runtime!.Host.Services.GetRequiredService<AppActions>();

        actions.OpenPreview();
        actions.OpenSettings();

        Assert.Equal(2, rig.Opener.Opened.Select(u => u.Fragment).Distinct().Count());
        Assert.All(rig.Opener.Opened, u =>
        {
            Assert.StartsWith("#token=", u.Fragment, StringComparison.Ordinal);
            Assert.Equal(rig.Port, u.Port);
            Assert.Empty(u.Query);
        });
    }

    private static void AssertListedOnce(System.Reflection.Assembly assembly, IReadOnlyList<IModule> parts, Type aggregate)
    {
        var declared = assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IModule).IsAssignableFrom(t) && t != aggregate)
            .ToList();
        var listed = parts.Select(p => p.GetType()).ToList();

        Assert.Equal(listed.Count, listed.Distinct().Count());
        Assert.Equal(declared.OrderBy(t => t.FullName), listed.OrderBy(t => t.FullName));
        Assert.Equal(parts.Count, parts.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count());
    }

    private static HttpClient NewClient(int port) =>
        new(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false }) { BaseAddress = new Uri($"http://127.0.0.1:{port}") };

    private static Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path, string? cookie, string? secret)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("Cookie", $"{Identity.Current.SessionCookieName}={cookie}");
        if (secret is not null)
        {
            request.Headers.Add(ApiHeaders.TabSecret, secret);
        }

        return client.SendAsync(request, Ct);
    }

    private static async Task<(string Cookie, string Secret)> SignInAsync(AppRuntime? runtime, CompositionRig rig, HttpClient client)
    {
        runtime!.Host.Services.GetRequiredService<AppActions>().OpenPreview();
        var token = rig.Opener.Opened[^1].Fragment["#token=".Length..];
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/session") { Content = JsonContent.Create(new { token }) };
        request.Headers.Add("Origin", $"http://127.0.0.1:{rig.Port}");
        using var response = await client.SendAsync(request, Ct);
        response.EnsureSuccessStatusCode();
        var setCookie = response.Headers.GetValues("Set-Cookie").Single();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return (setCookie[(setCookie.IndexOf('=') + 1)..setCookie.IndexOf(';')], json.RootElement.GetProperty("tabSecret").GetString()!);
    }

    private static async Task<BridgeResponse> BridgeStatusAsync(string channel)
    {
        var request = JsonSerializer.SerializeToUtf8Bytes(new BridgeRequest(BridgeProtocol.Version, BridgeActions.Status), Web);
        var answer = await LocalChannelClient.SendAsync(channel, request, ct: Ct);
        return JsonSerializer.Deserialize<BridgeResponse>(answer, Web)!;
    }

    private static async Task SpinUntil(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!condition() && DateTime.UtcNow < until)
        {
            await Task.Delay(20, Ct);
        }
    }
}
