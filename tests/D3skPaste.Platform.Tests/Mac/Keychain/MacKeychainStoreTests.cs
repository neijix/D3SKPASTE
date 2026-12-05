using System.Text;
using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Platform.Mac.Keychain;

namespace D3skPaste.Platform.Tests.Mac.Keychain;

public class MacKeychainStoreTests
{
    private static readonly string Prefix = Identity.Dev.KeychainPrefix;

    [Fact]
    public void Write_then_read_round_trips_under_the_identity_prefix()
    {
        var native = new FakeNative();
        var store = new MacKeychainStore(native, Prefix);

        store.Write("srv-1", "tökén-ü");

        Assert.Equal("tökén-ü", store.Read("srv-1"));
        Assert.Equal([(Prefix, "srv-1")], native.Entries.Keys.ToArray());
    }

    [Fact]
    public void Dev_and_installed_identities_do_not_share_entries()
    {
        var native = new FakeNative();
        new MacKeychainStore(native, Identity.Dev.KeychainPrefix).Write("srv", "dev-secret");

        Assert.Null(new MacKeychainStore(native, Identity.Installed.KeychainPrefix).Read("srv"));
    }

    [Fact]
    public void Missing_entry_reads_as_null_and_deletes_quietly()
    {
        var store = new MacKeychainStore(new FakeNative(), Prefix);

        Assert.Null(store.Read("none"));
        store.Delete("none");
    }

    [Fact]
    public void Writing_an_existing_entry_replaces_it()
    {
        var native = new FakeNative();
        var store = new MacKeychainStore(native, Prefix);
        store.Write("srv", "old");

        store.Write("srv", "new");

        Assert.Equal("new", store.Read("srv"));
        Assert.Equal(1, native.Modifies);
    }

    [Fact]
    public void Delete_removes_the_entry()
    {
        var store = new MacKeychainStore(new FakeNative(), Prefix);
        store.Write("srv", "x");

        store.Delete("srv");

        Assert.Null(store.Read("srv"));
    }

    [Theory]
    [InlineData(-25308)]
    [InlineData(-25293)]
    [InlineData(-25291)]
    [InlineData(-128)]
    public void A_failing_status_is_a_typed_error_without_the_secret(int status)
    {
        var native = new FakeNative { Fail = status };
        var store = new MacKeychainStore(native, Prefix);
        const string Secret = "s3cr3t-token";

        var write = Assert.Throws<AppException>(() => store.Write("srv", Secret));
        var read = Assert.Throws<AppException>(() => store.Read("srv"));
        var delete = Assert.Throws<AppException>(() => store.Delete("srv"));

        foreach (var e in new[] { write, read, delete })
        {
            Assert.Equal(ErrorCode.SecretStoreUnavailable, e.Error.Code);
            Assert.DoesNotContain(Secret, e.Message + e.Error.Action + e);
            Assert.Contains(status.ToString(), e.Message);
        }

        Assert.Empty(native.Entries);
    }

    [Fact]
    public void A_missing_framework_is_a_typed_error()
    {
        var store = new MacKeychainStore(new FakeNative { Throw = new DllNotFoundException("Security") }, Prefix);

        var e = Assert.Throws<AppException>(() => store.Write("srv", "secret-value"));

        Assert.Equal(ErrorCode.SecretStoreUnavailable, e.Error.Code);
        Assert.DoesNotContain("secret-value", e.Message);
    }

    [Fact]
    public void An_entry_that_is_not_text_is_a_typed_error()
    {
        var native = new FakeNative();
        native.Entries[(Prefix, "srv")] = [0xFF, 0xFE, 0xFD];

        var e = Assert.Throws<AppException>(() => new MacKeychainStore(native, Prefix).Read("srv"));

        Assert.Equal(ErrorCode.SecretStoreUnavailable, e.Error.Code);
    }

    [Fact]
    public void An_empty_name_is_refused_before_the_keychain_is_called()
    {
        var native = new FakeNative();
        var store = new MacKeychainStore(native, Prefix);

        Assert.Throws<ArgumentException>(() => store.Write("", "x"));
        Assert.Equal(0, native.Calls);
    }

    [Fact]
    public void The_module_registers_nothing_off_macOS()
    {
        var services = new CountingServices();

        new MacKeychainModule().Register(services);

        Assert.Equal(OperatingSystem.IsMacOS() ? 1 : 0, services.Count);
    }

    private sealed class CountingServices : D3skPaste.Core.Seams.IModuleServices
    {
        public int Count { get; private set; }

        public void AddSingleton<TService>(Func<IServiceProvider, TService> factory)
            where TService : class => Count++;
    }

    private sealed class FakeNative : IMacKeychainNative
    {
        public Dictionary<(string Service, string Account), byte[]> Entries { get; } = [];

        public int? Fail { get; init; }

        public Exception? Throw { get; init; }

        public int Modifies { get; private set; }

        public int Calls { get; private set; }

        public int Find(byte[] service, byte[] account, out byte[]? password)
        {
            password = null;
            if (Gate() is { } status)
            {
                return status;
            }

            if (!Entries.TryGetValue(Key(service, account), out var found))
            {
                return MacKeychainStatus.ItemNotFound;
            }

            password = [.. found];
            return 0;
        }

        public int Add(byte[] service, byte[] account, byte[] password)
        {
            if (Gate() is { } status)
            {
                return status;
            }

            var key = Key(service, account);
            if (Entries.ContainsKey(key))
            {
                return MacKeychainStatus.DuplicateItem;
            }

            Entries[key] = [.. password];
            return 0;
        }

        public int Modify(byte[] service, byte[] account, byte[] password)
        {
            Modifies++;
            Entries[Key(service, account)] = [.. password];
            return 0;
        }

        public int Delete(byte[] service, byte[] account) =>
            Gate() ?? (Entries.Remove(Key(service, account)) ? 0 : MacKeychainStatus.ItemNotFound);

        private static (string, string) Key(byte[] service, byte[] account) =>
            (Encoding.UTF8.GetString(service), Encoding.UTF8.GetString(account));

        private int? Gate()
        {
            Calls++;
            return Throw is not null ? throw Throw : Fail;
        }
    }
}
