using System.Text.Json;
using D3skPaste.Contracts;
using D3skPaste.Core.Seams;

namespace D3skPaste.Core.Tests;

public class ContractsTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static T RoundTrip<T>(T value)
    {
        var json = JsonSerializer.Serialize(value, Web);
        return JsonSerializer.Deserialize<T>(json, Web)!;
    }

    [Fact]
    public void Server_response_record_has_no_token_member_and_the_input_has_one()
    {
        var names = typeof(JiraServer).GetProperties().Select(p => p.Name).ToList();

        Assert.DoesNotContain(names, n => n.Contains("token", StringComparison.OrdinalIgnoreCase)
            || n.Contains("secret", StringComparison.OrdinalIgnoreCase)
            || n.Contains("password", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("Token", typeof(ServerInput).GetProperties().Select(p => p.Name));
    }

    [Fact]
    public void Server_input_never_prints_its_token()
    {
        var input = new ServerInput(null, "Main", ServerKind.Cloud, "https://x.atlassian.net", "a@b.c", false, true, "SECRET-TOKEN-123");

        Assert.DoesNotContain("SECRET-TOKEN-123", input.ToString(), StringComparison.Ordinal);
        Assert.Contains("hidden", input.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Server_serializes_kind_as_text_and_round_trips()
    {
        var server = new JiraServer("s1", "Main", ServerKind.Server, "https://jira.example/jira", null, false, true);

        var json = JsonSerializer.Serialize(server, Web);

        Assert.Contains("\"kind\":\"Server\"", json, StringComparison.Ordinal);
        Assert.Equal(server, RoundTrip(server));
    }

    [Fact]
    public void Format_defaults_survive_a_round_trip_with_missing_members()
    {
        var parsed = JsonSerializer.Deserialize<FormatField>("{\"field\":\"key\"}", Web)!;

        Assert.Equal(new FormatField(FieldIds.Key), parsed);

        var format = new JiraFormat(FormatKind.List, [parsed with { Bold = true, TextBefore = "[", TextAfter = "]" }], HeaderColor: "#DEEBFF");
        var back = RoundTrip(format);
        Assert.Equal(format.Kind, back.Kind);
        Assert.Equal(format.Fields, back.Fields);
        Assert.Equal("#DEEBFF", back.HeaderColor);
        Assert.True(back.Footer);
    }

    [Fact]
    public void Field_ids_are_unique_lowercase_and_cover_the_listed_fields()
    {
        Assert.Equal(FieldIds.All.Count, FieldIds.All.Distinct().Count());
        Assert.All(FieldIds.All, id => Assert.Equal(id.ToLowerInvariant(), id));
        Assert.Equal(
            new[] { "priority", "issuetype", "key", "summary", "status", "assignee", "reporter", "updated" }.Order(),
            FieldIds.All.Order());
    }

    [Fact]
    public void Captured_table_keeps_runs_progress_and_spans_through_json()
    {
        var table = new CapturedTable("Open bugs", "https://j.example/dashboard", [
            new TableRow([new TableCell([new CellRun(RunKind.Text, "Key")], IsHeader: true)]),
            new TableRow([
                new TableCell([new CellRun(RunKind.Link, "ABC-1", "https://j.example/browse/ABC-1")], ColSpan: 2),
                new TableCell([new CellRun(RunKind.Image, "bug", ImageData: "data:image/png;base64,AAAA")], Progress: 42.5, RowSpan: 3),
            ]),
        ]);

        var back = RoundTrip(table);

        Assert.Equal("Open bugs", back.Title);
        Assert.Equal(2, back.Rows.Count);
        var cells = back.Rows[1].Cells;
        Assert.Equal((2, 1, null), (cells[0].ColSpan, cells[0].RowSpan, cells[0].Progress));
        Assert.Equal((1, 3, 42.5), (cells[1].ColSpan, cells[1].RowSpan, cells[1].Progress));
        Assert.Equal(RunKind.Link, cells[0].Runs[0].Kind);
        Assert.Equal("https://j.example/browse/ABC-1", cells[0].Runs[0].Href);
        Assert.True(back.Rows[0].Cells[0].IsHeader);
    }

    [Fact]
    public void Every_error_code_has_a_message_and_an_action_and_no_two_share_a_message()
    {
        var codes = Enum.GetValues<ErrorCode>();
        var errors = codes.Select(c => AppErrors.Of(c)).ToList();

        Assert.All(errors, e =>
        {
            Assert.False(string.IsNullOrWhiteSpace(e.Message));
            Assert.False(string.IsNullOrWhiteSpace(e.Action));
        });
        Assert.Equal(codes.Length, errors.Select(e => e.Message).Distinct().Count());
        Assert.Equal(codes, errors.Select(e => e.Code));
    }

    [Fact]
    public void Design_errors_use_the_decided_words()
    {
        Assert.Equal("Not found, or your account cannot see it.", AppErrors.Of(ErrorCode.NotFound).Message);
        Assert.Equal("No issue matches.", AppErrors.Of(ErrorCode.NoIssueMatches).Message);
        Assert.Contains("frame", AppErrors.Of(ErrorCode.FrameNotReadable).Message, StringComparison.Ordinal);
        Assert.Contains("too large", AppErrors.Of(ErrorCode.TableTooLarge).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Detail_is_appended_without_a_double_period_and_exception_keeps_the_error()
    {
        var error = AppErrors.Of(ErrorCode.InvalidJql, " Field 'x' does not exist ");

        Assert.Equal("Jira rejected the JQL query: Field 'x' does not exist", error.Message);

        var ex = new AppException(ErrorCode.FrameNotReadable, "https://other.example");
        Assert.Equal(ErrorCode.FrameNotReadable, ex.Error.Code);
        Assert.Equal(ex.Error.Message, ex.Message);
        Assert.Contains("https://other.example", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Field_errors_travel_with_the_error_as_json()
    {
        var error = AppErrors.Of(ErrorCode.InvalidSettings, fieldErrors: [new FieldError("fields[0].color", "Not a #RRGGBB color.")]);

        var back = RoundTrip(error);

        Assert.Equal(ErrorCode.InvalidSettings, back.Code);
        Assert.Equal("fields[0].color", Assert.Single(back.FieldErrors!).Path);
        Assert.Contains("\"code\":\"InvalidSettings\"", JsonSerializer.Serialize(error, Web), StringComparison.Ordinal);
    }

    [Fact]
    public void Core_modules_are_each_listed_once_with_distinct_names()
    {
        var concrete = typeof(CoreModule).Assembly.GetTypes()
            .Where(t => typeof(IModule).IsAssignableFrom(t) && t is { IsClass: true, IsAbstract: false } && t != typeof(CoreModule))
            .ToList();
        var listed = CoreModule.Parts.Select(m => m.GetType()).ToList();

        Assert.Equal(concrete.Count, listed.Count);
        Assert.Empty(concrete.Except(listed));
        Assert.Equal(listed.Count, CoreModule.Parts.Select(m => m.Name).Distinct().Count());
    }

    [Fact]
    public void Core_module_registers_every_part_without_failing()
    {
        new CoreModule().Register(new RecordingServices());
    }

    [Fact]
    public async Task Null_updater_says_not_in_this_build_and_refuses_install()
    {
        IUpdater updater = new NullUpdater("1.2.3");

        Assert.Equal(new UpdateState(UpdateStatus.NotInThisBuild, "1.2.3"), updater.State);
        Assert.Equal(UpdateStatus.NotInThisBuild, (await updater.CheckAsync(CancellationToken.None)).Status);
        var ex = await Assert.ThrowsAsync<AppException>(() => updater.InstallAsync(CancellationToken.None));
        Assert.Equal(ErrorCode.NotInThisBuild, ex.Error.Code);
    }

    [Fact]
    public void Http_request_never_prints_its_headers_or_query()
    {
        var request = new HttpRequest(
            HttpMethod.Get,
            new Uri("https://j.example/rest/api/2/search?jql=secret"),
            new Dictionary<string, string> { ["Authorization"] = "Bearer SECRET-PAT" },
            Constants.JiraRequestTimeout,
            Constants.JiraMaxAnswerBytes);

        var text = request.ToString();

        Assert.DoesNotContain("SECRET-PAT", text, StringComparison.Ordinal);
        Assert.DoesNotContain("jql=secret", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Contracts_assembly_has_no_dependency_on_core()
    {
        var references = typeof(JiraServer).Assembly.GetReferencedAssemblies().Select(a => a.Name);

        Assert.DoesNotContain("D3skPaste.Core", references);
    }

    private sealed class RecordingServices : IModuleServices
    {
        public void AddSingleton<TService>(Func<IServiceProvider, TService> factory)
            where TService : class
        {
        }
    }
}
