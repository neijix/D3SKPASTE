using System.Buffers.Binary;
using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Platform.HostRegistration;
using D3skPaste.Platform.Ipc;

namespace D3skPaste.NativeHost.Tests;

internal sealed class FakeLauncher(Func<bool>? onStart = null) : IAppLauncher
{
    public int Starts { get; private set; }

    public bool TryStart()
    {
        Starts++;
        return onStart?.Invoke() ?? false;
    }
}

internal sealed record RunResult(int ExitCode, byte[] Stdout)
{
    /// <summary>The stdout as frames; fails when anything but whole frames is there.</summary>
    public IReadOnlyList<byte[]> Frames()
    {
        var frames = new List<byte[]>();
        var at = 0;
        while (at < Stdout.Length)
        {
            Assert.True(Stdout.Length - at >= 4, "stdout holds a partial frame header");
            var length = BinaryPrimitives.ReadInt32LittleEndian(Stdout.AsSpan(at));
            Assert.True(Stdout.Length - at - 4 >= length, "stdout holds a partial frame");
            frames.Add(Stdout[(at + 4)..(at + 4 + length)]);
            at += 4 + length;
        }

        return frames;
    }

    public BridgeResponse OnlyAnswer()
    {
        var frame = Assert.Single(Frames());
        return System.Text.Json.JsonSerializer.Deserialize<BridgeResponse>(frame, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
    }
}

internal static class HostHarness
{
    public static readonly string Origin = HostManifest.AllowedOrigin(Identity.Current);

    /// <summary>A name no real app uses.</summary>
    public static string UniqueChannel() => "d3skpaste-test-" + Guid.NewGuid().ToString("N");

    public static HostSettings Settings(string channel, IAppLauncher launcher, TimeSpan? wait = null, Identity? identity = null) => new(
        channel,
        HostManifest.AllowedOrigins(identity ?? Identity.Current),
        OperatingSystem.IsWindows(),
        launcher,
        wait ?? TimeSpan.FromSeconds(5),
        TimeSpan.FromMilliseconds(20),
        ChannelLimits.Default);

    public static byte[] Frame(byte[] payload)
    {
        var buffer = new byte[4 + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, payload.Length);
        payload.CopyTo(buffer, 4);
        return buffer;
    }

    public static byte[] Frame(string text) => Frame(System.Text.Encoding.UTF8.GetBytes(text));

    public static async Task<RunResult> RunAsync(string[] args, byte[] stdin, HostSettings settings)
    {
        using var input = new MemoryStream(stdin);
        using var output = new MemoryStream();
        var code = await HostRunner.RunAsync(args, input, output, settings, CancellationToken.None);
        return new RunResult(code, output.ToArray());
    }
}
