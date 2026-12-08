using System.Text;
using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Platform.HostRegistration;
using D3skPaste.Platform.Ipc;
using static D3skPaste.NativeHost.Tests.HostHarness;

namespace D3skPaste.NativeHost.Tests;

public class HostRunnerTests
{
    private static readonly string[] OneOrigin = [Origin];

    [Fact]
    public async Task A_request_is_relayed_unchanged_and_the_answer_comes_back_as_one_frame()
    {
        var channel = UniqueChannel();
        byte[]? seen = null;
        await using var server = LocalChannelServer.Start(channel, (request, _) =>
        {
            seen = request;
            return Task.FromResult(Encoding.UTF8.GetBytes("""{"version":1,"ok":true,"shown":3}"""));
        });

        var result = await RunAsync(OneOrigin, Frame("""{"version":1,"action":"status"}"""), Settings(channel, new FakeLauncher()));

        Assert.Equal("""{"version":1,"action":"status"}""", Encoding.UTF8.GetString(seen!));
        Assert.Equal(0, result.ExitCode);
        var answer = result.OnlyAnswer();
        Assert.True(answer.Ok);
        Assert.Equal(3, answer.Shown);
    }

    [Fact]
    public async Task Only_the_identitys_own_origin_is_accepted_whole_and_exact()
    {
        var channel = UniqueChannel();
        var reached = false;
        await using var server = LocalChannelServer.Start(channel, (_, _) =>
        {
            reached = true;
            return Task.FromResult(Array.Empty<byte>());
        });
        var other = Identity.Installed.ExtensionId == Identity.Current.ExtensionId ? Identity.Dev : Identity.Installed;
        string[][] refused =
        [
            [],
            [Origin.TrimEnd('/')],
            [Origin + "x"],
            [Origin.ToUpperInvariant()],
            [" " + Origin],
            ["chrome-extension://" + other.ExtensionId + "/"],
            [Origin, "extra"],
            [Origin, Origin],
            ["--parent-window=1", Origin],
        ];

        foreach (var args in refused)
        {
            var result = await RunAsync(args, Frame("""{"version":1,"action":"status"}"""), Settings(channel, new FakeLauncher()));

            Assert.Equal(2, result.ExitCode);
            Assert.Equal(ErrorCode.ChannelRefused, result.OnlyAnswer().Error!.Code);
        }

        Assert.False(reached);
    }

    [Fact]
    public async Task The_installed_host_still_answers_the_extension_id_of_older_builds()
    {
        var channel = UniqueChannel();
        await using var server = LocalChannelServer.Start(channel, (_, _) => Task.FromResult(Encoding.UTF8.GetBytes("""{"version":1,"ok":true}""")));
        var request = Frame("""{"version":1,"action":"status"}""");
        var settings = Settings(channel, new FakeLauncher(), identity: Identity.Installed);

        foreach (var id in Identity.Installed.ExtensionIds)
        {
            var result = await RunAsync(["chrome-extension://" + id + "/"], request, settings);
            Assert.Equal(0, result.ExitCode);
        }

        var dev = await RunAsync([HostManifest.AllowedOrigin(Identity.Dev)], request, settings);
        Assert.Equal(2, dev.ExitCode);
    }

    [Fact]
    public async Task A_parent_window_argument_is_accepted_only_on_windows_and_only_as_digits()
    {
        var channel = UniqueChannel();
        await using var server = LocalChannelServer.Start(channel, (_, _) => Task.FromResult(Encoding.UTF8.GetBytes("""{"version":1,"ok":true}""")));
        var request = Frame("""{"version":1,"action":"status"}""");

        var withHandle = await RunAsync([Origin, "--parent-window=4242"], request, Settings(channel, new FakeLauncher()));
        var badHandle = await RunAsync([Origin, "--parent-window=4x2"], request, Settings(channel, new FakeLauncher()));
        var noHandle = await RunAsync([Origin, "--parent-window="], request, Settings(channel, new FakeLauncher()));

        Assert.Equal(OperatingSystem.IsWindows() ? 0 : 2, withHandle.ExitCode);
        Assert.Equal(2, badHandle.ExitCode);
        Assert.Equal(2, noHandle.ExitCode);
    }

    [Fact]
    public async Task A_request_over_the_browser_limit_is_refused_without_reading_it_or_calling_the_app()
    {
        var launcher = new FakeLauncher();
        var header = BitConverter.GetBytes(Constants.MaxBrowserRequestBytes + 1);

        var result = await RunAsync(OneOrigin, header, Settings(UniqueChannel(), launcher));

        Assert.Equal(ErrorCode.MessageTooLarge, result.OnlyAnswer().Error!.Code);
        Assert.Equal(0, launcher.Starts);
    }

    [Fact]
    public async Task A_request_at_the_limit_is_relayed()
    {
        var channel = UniqueChannel();
        var size = 0;
        await using var server = LocalChannelServer.Start(channel, (request, _) =>
        {
            size = request.Length;
            return Task.FromResult(Encoding.UTF8.GetBytes("""{"version":1,"ok":true}"""));
        });

        var result = await RunAsync(OneOrigin, Frame(new byte[Constants.MaxBrowserRequestBytes]), Settings(channel, new FakeLauncher()));

        Assert.Equal(Constants.MaxBrowserRequestBytes, size);
        Assert.True(result.OnlyAnswer().Ok);
    }

    [Fact]
    public async Task A_cut_request_gives_a_malformed_message_error()
    {
        var result = await RunAsync(OneOrigin, [10, 0, 0, 0, 1, 2], Settings(UniqueChannel(), new FakeLauncher()));

        Assert.Equal(ErrorCode.MalformedMessage, result.OnlyAnswer().Error!.Code);
    }

    [Fact]
    public async Task An_answer_over_the_browser_limit_is_replaced_by_a_typed_error()
    {
        var channel = UniqueChannel();
        await using var server = LocalChannelServer.Start(channel, (_, _) => Task.FromResult(new byte[Constants.MaxBrowserAnswerBytes + 1]));

        var result = await RunAsync(OneOrigin, Frame("{}"), Settings(channel, new FakeLauncher()));

        Assert.Equal(ErrorCode.MessageTooLarge, result.OnlyAnswer().Error!.Code);
    }

    [Fact]
    public async Task One_run_serves_one_request_and_ignores_what_follows()
    {
        var channel = UniqueChannel();
        var calls = 0;
        await using var server = LocalChannelServer.Start(channel, (_, _) =>
        {
            calls++;
            return Task.FromResult(Encoding.UTF8.GetBytes("""{"version":1,"ok":true}"""));
        });

        var result = await RunAsync(OneOrigin, [.. Frame("{}"), .. Frame("{}")], Settings(channel, new FakeLauncher()));

        Assert.Equal(1, calls);
        Assert.Single(result.Frames());
    }

    [Fact]
    public async Task An_unhandled_exception_leaves_stdout_with_one_typed_frame_and_no_detail()
    {
        var settings = HostHarness.Settings(UniqueChannel(), new FakeLauncher(() => throw new InvalidOperationException("secret-token-123 at Some.Stack.Frame")));

        var result = await RunAsync(OneOrigin, Frame("{}"), settings);

        Assert.Equal(1, result.ExitCode);
        var answer = result.OnlyAnswer();
        Assert.Equal(ErrorCode.Internal, answer.Error!.Code);
        Assert.DoesNotContain("secret-token-123", Encoding.UTF8.GetString(result.Stdout), StringComparison.Ordinal);
        Assert.DoesNotContain("Some.Stack", Encoding.UTF8.GetString(result.Stdout), StringComparison.Ordinal);
    }
}
