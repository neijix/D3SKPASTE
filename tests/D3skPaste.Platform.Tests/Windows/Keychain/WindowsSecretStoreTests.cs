using System.Text;
using D3skPaste.Contracts;
using D3skPaste.Platform.Windows.Keychain;

namespace D3skPaste.Platform.Tests.Windows.Keychain;

public class WindowsSecretStoreTests
{
    private const string Secret = "tok-SECRET-123";

    [Fact]
    public void Write_then_read_round_trips_under_the_prefix()
    {
        var api = new FakeApi();
        var store = new WindowsSecretStore("D3SKPASTE-dev", api);

        store.Write("srv1", Secret);

        Assert.Equal(Secret, store.Read("srv1"));
        Assert.Equal(["D3SKPASTE-dev:srv1"], api.Entries.Keys);
    }

    [Fact]
    public void Read_of_a_missing_entry_is_null()
    {
        Assert.Null(new WindowsSecretStore("P", new FakeApi()).Read("none"));
    }

    [Fact]
    public void Delete_removes_and_a_missing_entry_is_not_an_error()
    {
        var store = new WindowsSecretStore("P", new FakeApi());
        store.Write("a", Secret);

        store.Delete("a");
        store.Delete("a");

        Assert.Null(store.Read("a"));
    }

    [Fact]
    public void A_failure_is_unavailable_and_the_exception_holds_no_secret()
    {
        var store = new WindowsSecretStore("P", new FakeApi { Fail = 5 });

        var e = Assert.Throws<AppException>(() => store.Write("a", Secret));

        Assert.Equal(ErrorCode.SecretStoreUnavailable, e.Error.Code);
        Assert.DoesNotContain(Secret, e.ToString());
        Assert.Throws<AppException>(() => store.Read("a"));
        Assert.Throws<AppException>(() => store.Delete("a"));
    }

    [Fact]
    public void A_missing_native_library_is_unavailable()
    {
        var store = new WindowsSecretStore("P", new FakeApi { Throw = true });

        Assert.Equal(ErrorCode.SecretStoreUnavailable, Assert.Throws<AppException>(() => store.Read("a")).Error.Code);
    }

    [Fact]
    public void A_secret_over_the_credential_limit_is_refused_without_calling_the_api()
    {
        var api = new FakeApi();
        var store = new WindowsSecretStore("P", api);

        Assert.Throws<AppException>(() => store.Write("a", new string('x', 3000)));
        Assert.Empty(api.Entries);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void Real_credential_manager_round_trip_under_a_throwaway_prefix()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var store = new WindowsSecretStore($"D3SKPASTE-test-{Guid.NewGuid():N}", new NativeCredentialApi());
        try
        {
            Assert.Null(store.Read("s"));
            store.Write("s", Secret);
            Assert.Equal(Secret, store.Read("s"));
            store.Write("s", "other");
            Assert.Equal("other", store.Read("s"));
        }
        finally
        {
            store.Delete("s");
        }

        Assert.Null(store.Read("s"));
    }

    private sealed class FakeApi : ICredentialApi
    {
        public Dictionary<string, byte[]> Entries { get; } = [];

        public int Fail { get; init; }

        public bool Throw { get; init; }

        public int Write(string target, byte[] blob)
        {
            Entries[target] = blob;
            return Fail;
        }

        public int Read(string target, out byte[]? blob)
        {
            if (Throw)
            {
                throw new DllNotFoundException();
            }

            blob = null;
            if (Fail != 0)
            {
                return Fail;
            }

            return Entries.TryGetValue(target, out blob) ? 0 : 1168;
        }

        public int Delete(string target)
        {
            if (Fail != 0)
            {
                return Fail;
            }

            return Entries.Remove(target) ? 0 : 1168;
        }
    }
}
