using System.Security.AccessControl;
using System.Security.Principal;
using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Platform.Ipc;

namespace D3skPaste.Platform.Tests.Ipc;

public class LocalChannelTests
{
    private static string RandomName() => Identity.Dev.InstanceName("test-" + Guid.NewGuid().ToString("N"));

    private static ChannelLimits Quick(int max = 1024) => new(max, TimeSpan.FromSeconds(5));

    [Fact]
    public void Peer_of_another_identity_is_refused()
    {
        var ex = Assert.Throws<AppException>(() => PeerPolicy.Require("S-1-5-21-1", "S-1-5-21-2"));

        Assert.Equal(ErrorCode.ChannelRefused, ex.Error.Code);
        Assert.False(PeerPolicy.Allows("S-1-5-21-1", null));
        Assert.False(PeerPolicy.Allows("S-1-5-21-1", ""));
        Assert.True(PeerPolicy.Allows("S-1-5-21-1", "S-1-5-21-1"));
    }

    [Fact]
    public void Peer_check_without_an_expected_user_is_a_programming_error() =>
        Assert.Throws<ArgumentException>(() => PeerPolicy.Require("", ""));

    [Fact]
    public void Names_come_from_the_identity_and_the_user()
    {
        var dev = ChannelNames.For(Identity.Dev, "u1");
        var installed = ChannelNames.For(Identity.Installed, "u1");

        Assert.Equal("d3skpaste-dev-u1", dev);
        Assert.NotEqual(dev, installed);
        Assert.NotEqual(dev, ChannelNames.For(Identity.Dev, "u2"));
    }

    [Fact]
    public void Default_limits_are_the_constants()
    {
        Assert.Equal(Constants.ChannelFrameMaxBytes, ChannelLimits.Default.MaxFrameBytes);
        Assert.Equal(Constants.ChannelRequestTimeout, ChannelLimits.Default.RequestTimeout);
    }

    [Fact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void Pipe_acl_gives_the_current_user_alone_full_control()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows ACL");
        var me = WindowsIdentity.GetCurrent().User!;

        var rules = PipeAcl.CurrentUserOnly(me).GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<AuthorizationRule>().ToList();

        var rule = Assert.Single(rules);
        Assert.Equal(me, rule.IdentityReference);
        Assert.Equal(AccessControlType.Allow, ((System.IO.Pipes.PipeAccessRule)rule).AccessControlType);
        Assert.DoesNotContain(rules, r => r.IdentityReference.Value is "S-1-1-0" or "S-1-5-32-545");
    }

    [Fact]
    public async Task Frame_over_the_limit_is_refused_before_it_is_read()
    {
        var header = new MemoryStream(BitConverter.GetBytes(2000));

        var ex = await Assert.ThrowsAsync<AppException>(() => ChannelFraming.ReadAsync(header, 1024, CancellationToken.None));

        Assert.Equal(ErrorCode.MessageTooLarge, ex.Error.Code);
    }

    [Fact]
    public async Task Request_over_the_limit_never_leaves_the_client()
    {
        var ex = await Assert.ThrowsAsync<AppException>(
            () => LocalChannelClient.SendAsync(RandomName(), new byte[2000], Quick(), TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.MessageTooLarge, ex.Error.Code);
    }

    [Fact]
    public async Task Nobody_listening_is_app_not_running()
    {
        var ex = await Assert.ThrowsAsync<AppException>(
            () => LocalChannelClient.SendAsync(RandomName(), [1], Quick(), TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.AppNotRunning, ex.Error.Code);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public async Task One_request_gets_one_answer_over_a_real_channel()
    {
        var name = RandomName();
        await using var server = LocalChannelServer.Start(name, (req, _) => Task.FromResult(req.Reverse().ToArray()), Quick());

        var answer = await LocalChannelClient.SendAsync(name, [1, 2, 3], Quick(), TestContext.Current.CancellationToken);

        Assert.Equal(new byte[] { 3, 2, 1 }, answer);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public async Task A_second_server_on_the_same_name_is_port_in_use()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows pipe first-instance rule");
        var name = RandomName();
        await using var first = LocalChannelServer.Start(name, (r, _) => Task.FromResult(r), Quick());

        var ex = Assert.Throws<AppException>(() => LocalChannelServer.Start(name, (r, _) => Task.FromResult(r), Quick()));

        Assert.Equal(ErrorCode.PortInUse, ex.Error.Code);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public async Task A_request_over_the_server_limit_gets_no_answer()
    {
        var name = RandomName();
        await using var server = LocalChannelServer.Start(name, (r, _) => Task.FromResult(r), Quick(16));

        // The client's own limit is larger, so the frame reaches the server, which closes on it.
        var ex = await Assert.ThrowsAsync<AppException>(
            () => LocalChannelClient.SendAsync(name, new byte[100], Quick(1024), TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.MalformedMessage, ex.Error.Code);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public async Task The_server_keeps_serving_after_a_broken_request()
    {
        var name = RandomName();
        await using var server = LocalChannelServer.Start(name, (r, _) => Task.FromResult(r), Quick(16));
        await Assert.ThrowsAsync<AppException>(
            () => LocalChannelClient.SendAsync(name, new byte[100], Quick(1024), TestContext.Current.CancellationToken));

        var answer = await LocalChannelClient.SendAsync(name, [7], Quick(16), TestContext.Current.CancellationToken);

        Assert.Equal(new byte[] { 7 }, answer);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public async Task A_connection_that_closes_before_its_first_byte_is_ignored_and_the_server_keeps_serving()
    {
        var name = RandomName();
        var calls = 0;
        await using var server = LocalChannelServer.Start(name, (r, _) => { Interlocked.Increment(ref calls); return Task.FromResult(r); }, Quick());
        var probe = await ChannelTransport.ConnectAsync(name, TestContext.Current.CancellationToken);
        await probe.DisposeAsync();

        var answer = await LocalChannelClient.SendAsync(name, [9], Quick(), TestContext.Current.CancellationToken);

        Assert.Equal(new byte[] { 9 }, answer);
        Assert.Equal(1, calls);
    }
}

public class ChannelFramingCutTests
{
    private static Task<byte[]?> Read(params byte[] bytes) =>
        ChannelFraming.TryReadAsync(new MemoryStream(bytes), 1024, CancellationToken.None);

    [Fact]
    public async Task A_stream_that_ends_before_its_first_byte_is_no_message() =>
        Assert.Null(await Read());

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task A_cut_inside_the_length_prefix_is_malformed(int prefixBytes)
    {
        var ex = await Assert.ThrowsAsync<AppException>(() => Read(new byte[prefixBytes]));

        Assert.Equal(ErrorCode.MalformedMessage, ex.Error.Code);
    }

    [Fact]
    public async Task A_cut_inside_the_payload_is_malformed()
    {
        var ex = await Assert.ThrowsAsync<AppException>(() => Read(5, 0, 0, 0, 1, 2));

        Assert.Equal(ErrorCode.MalformedMessage, ex.Error.Code);
    }

    [Fact]
    public async Task The_client_read_still_fails_on_an_empty_answer()
    {
        var ex = await Assert.ThrowsAsync<AppException>(
            () => ChannelFraming.ReadAsync(new MemoryStream(), 1024, CancellationToken.None));

        Assert.Equal(ErrorCode.MalformedMessage, ex.Error.Code);
    }
}

public class StaleSocketTests
{
    private static string RandomName() => Identity.Dev.InstanceName("test-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Live_answer_on_the_socket_path_is_port_in_use_and_keeps_the_file()
    {
        var path = Path.Combine(Path.GetTempPath(), "d3skpaste-stale-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(path, "x");
        try
        {
            var ex = Assert.Throws<AppException>(() => StaleSocket.Resolve(path, answered: true));

            Assert.Equal(ErrorCode.PortInUse, ex.Error.Code);
            Assert.True(File.Exists(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Refused_connect_removes_the_stale_socket_file()
    {
        var path = Path.Combine(Path.GetTempPath(), "d3skpaste-stale-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(path, "x");

        StaleSocket.Resolve(path, answered: false);

        Assert.False(File.Exists(path));
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Second_listener_on_a_live_socket_is_port_in_use_and_the_first_keeps_working()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix socket");
        var name = RandomName();
        await using var first = ChannelTransport.Listen(name);

        var ex = Assert.Throws<AppException>(() => { _ = ChannelTransport.Listen(name); });

        Assert.Equal(ErrorCode.PortInUse, ex.Error.Code);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        // The probe of the second listener connected to the first one: accept and drop it before the real client.
        await (await first.AcceptAsync(cts.Token)).Stream.DisposeAsync();
        var accept = first.AcceptAsync(cts.Token);
        await using var client = await ChannelTransport.ConnectAsync(name, cts.Token);
        await using var served = (await accept).Stream;
        await client.WriteAsync(new byte[] { 42 }, cts.Token);
        await client.FlushAsync(cts.Token);
        var got = new byte[1];
        await served.ReadExactlyAsync(got, cts.Token);
        Assert.Equal(42, got[0]);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void Probe_of_a_real_stale_socket_file_is_false_and_resolve_removes_it()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix socket");
        var path = Path.Combine(Path.GetTempPath(), "d3skpaste-stale-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var socket = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.Unix, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Unspecified))
            {
                socket.Bind(new System.Net.Sockets.UnixDomainSocketEndPoint(path));
                socket.Listen(1);
            }

            Assert.True(File.Exists(path));
            var answered = StaleSocket.Probe(path);

            Assert.False(answered);
            StaleSocket.Resolve(path, answered);
            Assert.False(File.Exists(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
