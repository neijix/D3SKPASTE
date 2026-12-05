using System.Net;
using D3skPaste.Contracts;
using D3skPaste.Core.Formats;
using D3skPaste.Core.Jira.Fields;
using D3skPaste.Web.Endpoints;

namespace D3skPaste.Web.Tests.Formats;

/// <summary>AC4 and AC7: the Formats page API. A save carries `single.`/`list.` paths, the sample bare ones.</summary>
public class FormatsApiTests
{
    // Records compare their field lists by reference, and the page API hands back a copy.
    private static bool SameFormat(JiraFormat a, JiraFormat b) =>
        a with { Fields = [] } == b with { Fields = [] } && a.Fields.SequenceEqual(b.Fields);

    private static JiraFormat WithField(JiraFormat format, FormatField field) => format with { Fields = [field] };

    private static async Task<ApiProblem> ProblemAsync(FormatsRig rig, HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ApiProblems.MediaType, response.Content.Headers.ContentType?.MediaType);
        return await rig.ReadAsync<ApiProblem>(response);
    }

    [Theory]
    [InlineData("GET", "/api/formats")]
    [InlineData("PUT", "/api/formats")]
    [InlineData("POST", "/api/formats/Single/reset")]
    [InlineData("GET", "/api/formats/fields")]
    [InlineData("POST", "/api/formats/sample")]
    public async Task Every_route_is_refused_without_a_session(string method, string path)
    {
        using var rig = await FormatsRig.StartAsync(signedIn: false);

        using var response = await rig.SendAsync(new HttpMethod(method), path);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Read_gives_the_defaults_and_no_notice_on_a_fresh_store()
    {
        using var rig = await FormatsRig.StartAsync();

        using var response = await rig.SendAsync(HttpMethod.Get, "/api/formats");
        var state = await rig.ReadAsync<FormatsState>(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(FormatDefaults.Set.List.Fields.Select(f => f.Field), state.Formats.List.Fields.Select(f => f.Field));
        Assert.Equal(FormatDefaults.Set.Single.Fields.Select(f => f.Field), state.Formats.Single.Fields.Select(f => f.Field));
        Assert.Null(state.Notice);
    }

    [Fact]
    public async Task The_field_catalog_is_listed_in_default_order()
    {
        using var rig = await FormatsRig.StartAsync();

        using var response = await rig.SendAsync(HttpMethod.Get, "/api/formats/fields");
        var fields = await rig.ReadAsync<List<FieldDefinition>>(response);

        Assert.Equal(FieldCatalog.All, fields);
    }

    [Fact]
    public async Task A_saved_format_is_returned_and_survives_a_restart()
    {
        var folder = Path.Combine(Path.GetTempPath(), "d3skpaste-formats-" + Guid.NewGuid().ToString("N"));
        try
        {
            var changed = FormatDefaults.Set with { List = WithField(FormatDefaults.List, new FormatField(FieldIds.Key, Bold: true)) };
            using (var rig = await FormatsRig.StartAsync(folder))
            {
                using var saved = await rig.SendAsync(HttpMethod.Put, "/api/formats", changed);
                Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
                Assert.True((await rig.ReadAsync<FormatsState>(saved)).Formats.List.Fields[0].Bold);
            }

            using var again = await FormatsRig.StartAsync(folder);
            using var response = await again.SendAsync(HttpMethod.Get, "/api/formats");
            var field = Assert.Single((await again.ReadAsync<FormatsState>(response)).Formats.List.Fields);
            Assert.Equal((FieldIds.Key, true), (field.Field, field.Bold));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task A_bad_save_is_400_with_prefixed_paths_and_changes_nothing()
    {
        using var rig = await FormatsRig.StartAsync();
        var bad = new FormatSet(
            WithField(FormatDefaults.Single, new FormatField(FieldIds.Key, Color: "red")),
            FormatDefaults.List with { HeaderColor = "#12" });

        using var response = await rig.SendAsync(HttpMethod.Put, "/api/formats", bad);
        var problem = await ProblemAsync(rig, response);

        Assert.Equal(ErrorCode.InvalidSettings, problem.Code);
        var paths = problem.FieldErrors!.Select(e => e.Path).ToList();
        Assert.Contains("single.fields[0].color", paths);
        Assert.Contains("list.headerColor", paths);
        Assert.Equal(FormatDefaults.Set, rig.Store.Data.Formats);
    }

    [Fact]
    public async Task Reset_restores_one_format_and_keeps_the_other()
    {
        using var rig = await FormatsRig.StartAsync();
        var custom = new FormatSet(WithField(FormatDefaults.Single, new FormatField(FieldIds.Key)), WithField(FormatDefaults.List, new FormatField(FieldIds.Status)));
        (await rig.SendAsync(HttpMethod.Put, "/api/formats", custom)).Dispose();

        using var response = await rig.SendAsync(HttpMethod.Post, "/api/formats/List/reset");
        var state = await rig.ReadAsync<FormatsState>(response);

        Assert.True(SameFormat(FormatDefaults.List, state.Formats.List));
        Assert.True(SameFormat(custom.Single, state.Formats.Single));
        Assert.True(SameFormat(FormatDefaults.List, rig.Store.Data.Formats.List));
    }

    [Fact]
    public async Task The_sample_of_a_list_is_rendered_with_the_list_renderer_and_never_saved()
    {
        using var rig = await FormatsRig.StartAsync();
        var format = FormatDefaults.List with { HeaderColor = "#336699" };

        using var response = await rig.SendAsync(HttpMethod.Post, "/api/formats/sample", new FormatSampleRequest(format));
        var result = await rig.ReadAsync<RenderedResult>(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, result.Shown);
        Assert.Contains("#336699", result.Html, StringComparison.Ordinal);
        Assert.Contains("https://example.atlassian.net/browse/DEMO-12", result.Html, StringComparison.Ordinal);
        Assert.Contains("3 issues", result.Text, StringComparison.Ordinal);
        Assert.True(SameFormat(FormatDefaults.List, rig.Store.Data.Formats.List));
    }

    [Fact]
    public async Task The_sample_of_a_single_link_follows_the_options()
    {
        using var rig = await FormatsRig.StartAsync();
        var format = WithField(FormatDefaults.Single, new FormatField(FieldIds.Key, TextBefore: "See ", TextAfter: " now"));

        using var response = await rig.SendAsync(HttpMethod.Post, "/api/formats/sample", new FormatSampleRequest(format));
        var result = await rig.ReadAsync<RenderedResult>(response);

        Assert.Equal(1, result.Shown);
        Assert.Equal("See DEMO-12 now", result.Text);
    }

    [Fact]
    public async Task A_bad_sample_is_400_with_bare_paths_the_page_reads_without_a_prefix()
    {
        using var rig = await FormatsRig.StartAsync();
        var format = FormatDefaults.List with { Fields = [new FormatField("nope"), new FormatField(FieldIds.Key, Color: "blue")] };

        using var response = await rig.SendAsync(HttpMethod.Post, "/api/formats/sample", new FormatSampleRequest(format));
        var problem = await ProblemAsync(rig, response);

        var paths = problem.FieldErrors!.Select(e => e.Path).ToList();
        Assert.Equal(["fields[0].field", "fields[1].color"], paths);
    }

    [Theory]
    [InlineData(FormatKind.Single)]
    [InlineData(FormatKind.List)]
    public async Task Hostile_text_around_a_field_stays_encoded_in_the_sample_html(FormatKind kind)
    {
        using var rig = await FormatsRig.StartAsync();
        var field = new FormatField(FieldIds.Summary, TextBefore: "<script>alert(1)</script>", TextAfter: "\"><img src=x onerror=alert(2)>");
        var format = WithField(kind == FormatKind.Single ? FormatDefaults.Single : FormatDefaults.List, field);

        using var response = await rig.SendAsync(HttpMethod.Post, "/api/formats/sample", new FormatSampleRequest(format));
        var result = await rig.ReadAsync<RenderedResult>(response);

        Assert.DoesNotContain("<script", result.Html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img src=x", result.Html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;script&gt;", result.Html, StringComparison.Ordinal);
        Assert.Contains("&lt;img src=x", result.Html, StringComparison.Ordinal);
    }
}
