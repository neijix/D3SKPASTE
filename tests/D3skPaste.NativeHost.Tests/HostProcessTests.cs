using System.Diagnostics;
using D3skPaste.Contracts;
using static D3skPaste.NativeHost.Tests.HostHarness;

namespace D3skPaste.NativeHost.Tests;

/// <summary>Runs the built host as a real child process, for the paths that never reach the app's channel.</summary>
public class HostProcessTests
{
    private static async Task<RunResult> RunChildAsync(string[] args, byte[] stdin)
    {
        var host = Path.Combine(AppContext.BaseDirectory, "D3skPasteHost.dll");
        var info = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        info.ArgumentList.Add(host);
        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        using var process = Process.Start(info)!;
        var errors = process.StandardError.ReadToEndAsync();
        await process.StandardInput.BaseStream.WriteAsync(stdin);
        process.StandardInput.Close();
        using var stdout = new MemoryStream();
        await process.StandardOutput.BaseStream.CopyToAsync(stdout);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await process.WaitForExitAsync(timeout.Token);
        await errors;
        return new RunResult(process.ExitCode, stdout.ToArray());
    }

    [Fact]
    public async Task A_wrong_origin_gets_one_refusal_frame_and_nothing_else()
    {
        var result = await RunChildAsync(["chrome-extension://aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa/"], Frame("{}"));

        Assert.Equal(2, result.ExitCode);
        Assert.Equal(ErrorCode.ChannelRefused, result.OnlyAnswer().Error!.Code);
    }

    [Fact]
    public async Task No_argument_is_refused_the_same_way()
    {
        var result = await RunChildAsync([], Frame("{}"));

        Assert.Equal(2, result.ExitCode);
        Assert.Equal(ErrorCode.ChannelRefused, result.OnlyAnswer().Error!.Code);
    }

    [Fact]
    public async Task An_oversized_request_is_refused_by_the_real_host_with_frames_only_on_stdout()
    {
        var result = await RunChildAsync([Origin], BitConverter.GetBytes(Core.Constants.MaxBrowserRequestBytes + 1));

        Assert.Equal(ErrorCode.MessageTooLarge, result.OnlyAnswer().Error!.Code);
    }

    [Fact]
    public async Task An_empty_stdin_is_a_malformed_message_not_a_hang_or_noise()
    {
        var result = await RunChildAsync([Origin], []);

        Assert.Equal(ErrorCode.MalformedMessage, result.OnlyAnswer().Error!.Code);
    }
}
