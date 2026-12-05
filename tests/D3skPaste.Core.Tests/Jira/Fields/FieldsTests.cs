using System.Runtime.CompilerServices;
using System.Text.Json;
using D3skPaste.Contracts;
using D3skPaste.Core.Jira.Fields;
using D3skPaste.Tests.Shared;

namespace D3skPaste.Core.Tests.Jira.Fields;

public class FieldsTests
{
    private static string Fixture(string relative, [CallerFilePath] string here = "")
    {
        // <repo>/tests/D3skPaste.Core.Tests/Jira/Fields/FieldsTests.cs -> <repo>/tests/fixtures
        var tests = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "fixtures"));
        return File.ReadAllText(Path.Combine(tests, relative));
    }

    private static JiraIssue First(string fixture, JiraServer server)
    {
        using var doc = JsonDocument.Parse(Fixture(fixture));
        return IssueReader.Read(doc.RootElement.GetProperty("issues")[0], server);
    }

    [Fact]
    public void Cloud_issue_is_read_with_every_field_and_a_link_on_the_servers_base_url()
    {
        var server = Samples.Cloud(baseUrl: "https://example.atlassian.net");
        var issue = First("jira-cloud/rest-api-3/search-page-1.json", server);

        Assert.Equal("DEMO-1", issue.Key);
        Assert.Equal("https://example.atlassian.net/browse/DEMO-1", issue.Url);
        Assert.Equal("Sample summary with \"quotes\" & an ampersand", issue.Summary);
        Assert.Equal("Bug", issue.IssueType);
        Assert.StartsWith("https://example.atlassian.net/", issue.IssueTypeIconUrl);
        Assert.Equal("Done", issue.Status);
        Assert.Equal(StatusCategory.Done, issue.StatusCategory);
        Assert.Equal("Critical", issue.Priority);
        Assert.Equal("Sample User 2", issue.Assignee);
        Assert.Equal("Sample User 1", issue.Reporter);
        Assert.Equal(new DateTimeOffset(2025, 2, 24, 3, 19, 38, 303, TimeSpan.FromHours(-6)), issue.Updated);
    }

    [Fact]
    public void Server_issue_keeps_the_context_path_in_its_link()
    {
        var server = Samples.Server(baseUrl: "https://jira.example.com/jira/");
        var issue = First("jira-server/10.3.29/search-page-1.json", server);

        Assert.Equal("SAMPLE-1", issue.Key);
        Assert.Equal("https://jira.example.com/jira/browse/SAMPLE-1", issue.Url);
        Assert.Equal("Low", issue.Priority);
        Assert.Equal(new DateTimeOffset(2025, 3, 3, 9, 9, 29, TimeSpan.Zero), issue.Updated);
    }

    [Fact]
    public void An_icon_on_another_origin_is_dropped()
    {
        var json = """{"key":"A-1","fields":{"summary":"s","issuetype":{"name":"Bug","iconUrl":"https://evil.example.org/x.png"}}}""";
        using var doc = JsonDocument.Parse(json);
        var issue = IssueReader.Read(doc.RootElement, Samples.Cloud(baseUrl: "https://example.atlassian.net"));
        Assert.Null(issue.IssueTypeIconUrl);
    }

    [Fact]
    public void A_relative_icon_is_resolved_on_the_server_origin()
    {
        var json = """{"key":"A-1","fields":{"issuetype":{"name":"Bug","iconUrl":"/secure/icon.png"}}}""";
        using var doc = JsonDocument.Parse(json);
        var issue = IssueReader.Read(doc.RootElement, Samples.Server(baseUrl: "https://jira.example.com/jira"));
        Assert.Equal("https://jira.example.com/secure/icon.png", issue.IssueTypeIconUrl);
    }

    [Fact]
    public void Missing_and_null_fields_stay_null_and_render_as_a_dash()
    {
        var json = """{"key":"A-1","fields":{"summary":null,"assignee":null,"priority":null,"updated":"garbage"}}""";
        using var doc = JsonDocument.Parse(json);
        var issue = IssueReader.Read(doc.RootElement, Samples.Cloud());

        Assert.Null(issue.Assignee);
        Assert.Null(issue.Priority);
        Assert.Null(issue.Updated);
        Assert.Equal(StatusCategory.Unknown, issue.StatusCategory);
        foreach (var id in new[] { FieldIds.Summary, FieldIds.Assignee, FieldIds.Priority, FieldIds.Updated, FieldIds.Reporter, FieldIds.Status, FieldIds.IssueType })
        {
            Assert.Equal("-", FieldCatalog.Text(issue, id));
        }

        Assert.Equal("A-1", FieldCatalog.Text(issue, FieldIds.Key));
    }

    [Theory]
    [InlineData("new", StatusCategory.ToDo)]
    [InlineData("indeterminate", StatusCategory.InProgress)]
    [InlineData("done", StatusCategory.Done)]
    [InlineData("other", StatusCategory.Unknown)]
    public void Status_category_keys_map(string key, StatusCategory expected)
    {
        var json = "{\"key\":\"A-1\",\"fields\":{\"status\":{\"name\":\"S\",\"statusCategory\":{\"key\":\"" + key + "\"}}}}";
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(expected, IssueReader.Read(doc.RootElement, Samples.Cloud()).StatusCategory);
    }

    [Fact]
    public void Catalog_lists_every_field_id_once_with_a_label_in_default_order()
    {
        Assert.Equal(
            ["priority", "issuetype", "key", "summary", "status", "assignee", "reporter", "updated"],
            FieldCatalog.All.Select(f => f.Id));
        Assert.All(FieldCatalog.All, f => Assert.False(string.IsNullOrWhiteSpace(f.Label)));
        Assert.Equal("Issue type", FieldCatalog.Label(FieldIds.IssueType));
    }

    [Fact]
    public void Text_gives_each_field_of_a_full_issue()
    {
        var issue = Samples.Issue();
        Assert.Equal("ABC-1", FieldCatalog.Text(issue, FieldIds.Key));
        Assert.Equal("In Progress", FieldCatalog.Text(issue, FieldIds.Status));
        Assert.Equal("High", FieldCatalog.Text(issue, FieldIds.Priority));
        Assert.Equal("Ann Assignee", FieldCatalog.Text(issue, FieldIds.Assignee));
        Assert.Equal("2026-01-02 03:04", FieldCatalog.Text(issue, FieldIds.Updated));
    }

    [Fact]
    public void An_unknown_field_is_a_dash()
    {
        Assert.Equal("-", FieldCatalog.Text(Samples.Issue(), "nope"));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"key\":null}")]
    [InlineData("{\"key\":7}")]
    [InlineData("{\"key\":\"  \"}")]
    [InlineData("[]")]
    [InlineData("\"ABC-1\"")]
    public void An_issue_without_a_string_key_or_not_an_object_is_a_bad_response(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var ex = Assert.Throws<AppException>(() => IssueReader.Read(doc.RootElement, Samples.Cloud()));
        Assert.Equal(ErrorCode.BadResponse, ex.Error.Code);
    }

    [Fact]
    public void Wrong_typed_optional_fields_become_null()
    {
        var json = "{\"key\":\"A-1\",\"fields\":{\"summary\":5,\"issuetype\":\"Bug\",\"status\":[],\"priority\":{\"name\":3},\"assignee\":\"x\",\"reporter\":7,\"updated\":12}}";
        using var doc = JsonDocument.Parse(json);
        var issue = IssueReader.Read(doc.RootElement, Samples.Cloud());
        Assert.Equal("", issue.Summary);
        Assert.Null(issue.IssueTypeIconUrl);
        Assert.Null(issue.Priority);
        Assert.Null(issue.Assignee);
        Assert.Null(issue.Reporter);
        Assert.Null(issue.Updated);
        Assert.Equal(StatusCategory.Unknown, issue.StatusCategory);
    }

    [Fact]
    public void An_icon_with_userinfo_is_dropped()
    {
        var json = "{\"key\":\"A-1\",\"fields\":{\"issuetype\":{\"iconUrl\":\"https://u:p@example.atlassian.net/i.png\"}}}";
        using var doc = JsonDocument.Parse(json);
        Assert.Null(IssueReader.Read(doc.RootElement, Samples.Cloud(baseUrl: "https://example.atlassian.net")).IssueTypeIconUrl);
    }

    [Fact]
    public void The_key_is_escaped_in_the_link()
    {
        var json = "{\"key\":\"A-1/../x?y#z\"}";
        using var doc = JsonDocument.Parse(json);
        var issue = IssueReader.Read(doc.RootElement, Samples.Cloud(baseUrl: "https://example.atlassian.net"));
        Assert.Equal("https://example.atlassian.net/browse/A-1%2F..%2Fx%3Fy%23z", issue.Url);
    }

    [Fact]
    public void Requested_fields_cover_every_field_the_reader_uses()
    {
        Assert.Equal("summary,issuetype,status,priority,assignee,reporter,updated", IssueReader.RequestedFields);
    }
}
