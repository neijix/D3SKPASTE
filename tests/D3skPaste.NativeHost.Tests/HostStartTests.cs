using System.Text;
using D3skPaste.Contracts;
using D3skPaste.Platform.Ipc;
using static D3skPaste.NativeHost.Tests.HostHarness;

namespace D3skPaste.NativeHost.Tests;

public class HostStartTests
{
    private static readonly string[] OneOrigin = [Origin];

    [Fact]
    public async Task An_absent_app_is_started_once_and_the_request_goes_through_when_it_listens()
    {
        var channel = UniqueChannel();
        LocalChannelServer? server = null;
        var launcher = new FakeLauncher(() =>
        {
            server = LocalChannelServer.Start(channel, (_, _) => Task.FromResult(Encoding.UTF8.GetBytes("""{"version":1,"ok":true}""")));
            return true;
        });

        try
        {
            var result = await RunAsync(OneOrigin, Frame("{}"), Settings(channel, launcher));

            Assert.Equal(1, launcher.Starts);
            Assert.True(result.OnlyAnswer().Ok);
        }
        finally
        {
            if (server is not null)
            {
                await server.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task A_running_app_is_not_started_again()
    {
        var channel = UniqueChannel();
        await using var server = LocalChannelServer.Start(channel, (_, _) => Task.FromResult(Encoding.UTF8.GetBytes("""{"version":1,"ok":true}""")));
        var launcher = new FakeLauncher();

        await RunAsync(OneOrigin, Frame("{}"), Settings(channel, launcher));

        Assert.Equal(0, launcher.Starts);
    }

    [Fact]
    public async Task An_app_that_never_listens_gives_app_not_running_after_the_wait()
    {
        var launcher = new FakeLauncher(() => true);
        var started = DateTime.UtcNow;

        var result = await RunAsync(OneOrigin, Frame("{}"), Settings(UniqueChannel(), launcher, TimeSpan.FromMilliseconds(400)));

        Assert.Equal(1, launcher.Starts);
        Assert.Equal(ErrorCode.AppNotRunning, result.OnlyAnswer().Error!.Code);
        Assert.True(DateTime.UtcNow - started >= TimeSpan.FromMilliseconds(350));
    }

    [Fact]
    public async Task Nothing_to_start_gives_app_not_running_at_once()
    {
        var launcher = new FakeLauncher(() => false);
        var started = DateTime.UtcNow;

        var result = await RunAsync(OneOrigin, Frame("{}"), Settings(UniqueChannel(), launcher, TimeSpan.FromSeconds(30)));

        Assert.Equal(ErrorCode.AppNotRunning, result.OnlyAnswer().Error!.Code);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void The_launcher_names_the_app_beside_the_host_by_full_path()
    {
        var folder = Path.Combine(Path.GetTempPath(), "d3skpaste-host-" + Guid.NewGuid().ToString("N"));

        var launcher = new BesideHostLauncher(folder);

        Assert.True(Path.IsPathFullyQualified(launcher.ExecutablePath));
        Assert.Equal(folder, Path.GetDirectoryName(launcher.ExecutablePath));
        Assert.StartsWith("D3skPaste", Path.GetFileName(launcher.ExecutablePath), StringComparison.Ordinal);
        Assert.False(launcher.TryStart());
    }

    [Fact]
    public void The_launcher_passes_the_launch_flag_so_a_second_instance_never_opens_a_page()
    {
        var launcher = new BesideHostLauncher(Path.GetTempPath());

        var info = launcher.StartInfo();

        Assert.Equal("--from-host", Assert.Single(info.ArgumentList));
        Assert.Equal(launcher.ExecutablePath, info.FileName);
        Assert.False(info.UseShellExecute);
    }

    [Fact]
    public void The_launcher_starts_the_executable_beside_it()
    {
        var folder = Directory.CreateTempSubdirectory("d3skpaste-host-").FullName;
        try
        {
            var launcher = new BesideHostLauncher(folder);
            var stand = OperatingSystem.IsWindows()
                ? Path.Combine(Environment.SystemDirectory, "whoami.exe")
                : "/usr/bin/true";
            File.Copy(stand, launcher.ExecutablePath);

            Assert.True(launcher.TryStart());
        }
        finally
        {
            DeleteWhenFree(folder);
        }
    }

    private static void DeleteWhenFree(string folder)
    {
        // The started program may still be closing its file.
        for (var attempt = 0; attempt < 50; attempt++)
        {
            try
            {
                foreach (var file in Directory.GetFiles(folder))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }

                Directory.Delete(folder, true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }
}
