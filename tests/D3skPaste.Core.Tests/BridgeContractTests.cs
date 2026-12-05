using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using D3skPaste.Contracts;

namespace D3skPaste.Core.Tests;

/// <summary>The bridge message shapes, pinned by the files the extension's Vitest tests read too.</summary>
public class BridgeContractTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static string Dir(string sub, [CallerFilePath] string? source = null)
    {
        // Output may live outside the checkout (a custom artifacts path), so this source file's own location is tried second.
        var dir = Root(AppContext.BaseDirectory) ?? Root(Path.GetDirectoryName(source)!);
        Assert.NotNull(dir);
        return Path.Combine(dir.FullName, "tests", "fixtures", "bridge", sub);
    }

    private static DirectoryInfo? Root(string start)
    {
        var dir = new DirectoryInfo(start);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "D3skPaste.slnx")))
        {
            dir = dir.Parent;
        }

        return dir;
    }

    public static TheoryData<string> Files(string sub)
    {
        var data = new TheoryData<string>();
        foreach (var f in Directory.GetFiles(Dir(sub), "*.json").Order())
        {
            data.Add(Path.GetFileName(f));
        }

        return data;
    }

    public static TheoryData<string> RequestFiles() => Files("requests");

    public static TheoryData<string> ResponseFiles() => Files("responses");

    public static TheoryData<string> ErrorFiles() => Files("errors");

    private static JsonNode? WithoutNulls(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var key in o.Where(p => p.Value is null).Select(p => p.Key).ToList())
                {
                    o.Remove(key);
                }

                foreach (var p in o.ToList())
                {
                    WithoutNulls(p.Value);
                }

                break;
            case JsonArray a:
                foreach (var item in a)
                {
                    WithoutNulls(item);
                }

                break;
        }

        return node;
    }

    private static void AssertRoundTrip<T>(string path)
    {
        var text = File.ReadAllText(path);
        var value = JsonSerializer.Deserialize<T>(text, Web);
        Assert.NotNull(value);
        var again = WithoutNulls(JsonNode.Parse(JsonSerializer.Serialize(value, Web)));
        Assert.True(JsonNode.DeepEquals(WithoutNulls(JsonNode.Parse(text)), again), $"{Path.GetFileName(path)} does not round-trip");
    }

    [Theory]
    [MemberData(nameof(RequestFiles))]
    public void Each_request_fixture_round_trips(string file) => AssertRoundTrip<BridgeRequest>(Path.Combine(Dir("requests"), file));

    [Theory]
    [MemberData(nameof(ResponseFiles))]
    public void Each_response_fixture_round_trips(string file) => AssertRoundTrip<BridgeResponse>(Path.Combine(Dir("responses"), file));

    [Theory]
    [MemberData(nameof(ErrorFiles))]
    public void Each_error_fixture_holds_the_apps_own_words(string file)
    {
        var response = JsonSerializer.Deserialize<BridgeResponse>(File.ReadAllText(Path.Combine(Dir("errors"), file)), Web)!;

        Assert.False(response.Ok);
        Assert.NotNull(response.Error);
        var expected = AppErrors.Of(response.Error.Code);
        Assert.Equal(expected.Message, response.Error.Message);
        Assert.Equal(expected.Action, response.Error.Action);
        Assert.Equal(Path.GetFileNameWithoutExtension(file), response.Error.Code.ToString());
    }

    [Fact]
    public void Request_limit_in_the_fixtures_equals_the_constant()
    {
        var limits = JsonNode.Parse(File.ReadAllText(Path.Combine(Dir("."), "limits.json")))!;

        Assert.Equal(Constants.MaxBrowserRequestBytes, (int)limits["maxRequestBytes"]!);
        Assert.Equal(Constants.MaxBrowserAnswerBytes, (int)limits["maxAnswerBytes"]!);
        Assert.Equal(Constants.MaxCapturedRows, (int)limits["maxCapturedRows"]!);
        Assert.Equal(BridgeProtocol.Version, (int)limits["version"]!);
    }

    [Fact]
    public void Every_action_has_a_request_fixture()
    {
        var actions = Directory.GetFiles(Dir("requests"), "*.json")
            .Select(f => JsonSerializer.Deserialize<BridgeRequest>(File.ReadAllText(f), Web)!.Action)
            .ToHashSet();

        foreach (var action in BridgeActions.All)
        {
            Assert.Contains(action, actions);
        }
    }

    [Fact]
    public void The_two_table_cases_of_a_click_are_both_pinned()
    {
        var clicks = Directory.GetFiles(Dir("requests"), "*.json")
            .Select(f => JsonSerializer.Deserialize<BridgeRequest>(File.ReadAllText(f), Web)!.Click)
            .Where(c => c is not null)
            .ToList();

        Assert.Contains(clicks, c => c!.Table is not null);
        Assert.Contains(clicks, c => c!.TableError is not null);
    }
}
