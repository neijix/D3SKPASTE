using D3skPaste.Contracts;
using D3skPaste.Core.Bridge;

namespace D3skPaste.Core.Tests.Bridge;

/// <summary>The app, not the extension, decides what a click means: selection, then link, then table; an unrecognized one falls through.</summary>
public class ClickDecisionTests
{
    private const string Page = "https://acme.atlassian.net/browse/ABC-9";
    private const string Selection = "project = ABC";
    private const string Link = "https://acme.atlassian.net/browse/ABC-2";
    private const string Foreign = "https://example.org/some/page";

    private static readonly CapturedTable Table = new("T", Page, []);

    private static BridgeTableError Error(ErrorCode code = ErrorCode.FrameNotReadable) => new(code, "https://gadgets.example.net");

    private static BridgeClick Click(string? selection = null, string? link = null, CapturedTable? table = null, BridgeTableError? error = null) =>
        new(Page, selection, link, table, error);

    [Fact]
    public void A_recognized_selection_beats_a_link_and_a_table()
    {
        var choice = ClickDecision.Decide(Click(Selection, Link, Table));

        Assert.Equal(Selection, choice.Request?.Text);
        Assert.Null(choice.Request?.Table);
        Assert.Equal(Page, choice.Request?.PageUrl);
        Assert.Null(choice.Error);
    }

    [Fact]
    public void A_recognized_link_beats_a_table()
    {
        var choice = ClickDecision.Decide(Click(link: Link, table: Table));

        Assert.Equal(Link, choice.Request?.Text);
        Assert.Null(choice.Request?.Table);
    }

    [Fact]
    public void A_table_is_used_when_it_is_all_there_is()
    {
        var choice = ClickDecision.Decide(Click(table: Table));

        Assert.Same(Table, choice.Request?.Table);
        Assert.Null(choice.Request?.Text);
    }

    [Theory]
    [InlineData("just some words", Link)]
    [InlineData("   ", Link)]
    [InlineData(null, Link)]
    public void An_unrecognized_selection_falls_through_to_the_link(string? selection, string link)
    {
        var choice = ClickDecision.Decide(Click(selection, link, Table));

        Assert.Equal(link, choice.Request?.Text);
    }

    [Fact]
    public void An_unrecognized_selection_and_link_fall_through_to_the_table()
    {
        var choice = ClickDecision.Decide(Click("just some words", Foreign, Table));

        Assert.Same(Table, choice.Request?.Table);
        Assert.Null(choice.Error);
    }

    [Theory]
    [InlineData(Selection, null)]
    [InlineData(null, Link)]
    [InlineData(Selection, Link)]
    public void A_table_error_never_hides_a_usable_selection_or_link(string? selection, string? link)
    {
        var choice = ClickDecision.Decide(Click(selection, link, error: Error()));

        Assert.Null(choice.Error);
        Assert.Equal(selection ?? link, choice.Request?.Text);
    }

    [Fact]
    public void A_table_error_is_returned_when_nothing_else_is_usable()
    {
        var bare = ClickDecision.Decide(Click(error: Error()));
        var unrecognized = ClickDecision.Decide(Click("just some words", Foreign, error: Error(ErrorCode.TableTooLarge)));

        Assert.Null(bare.Request);
        Assert.Equal(ErrorCode.FrameNotReadable, bare.Error?.Code);
        Assert.Contains("https://gadgets.example.net", bare.Error?.Message, StringComparison.Ordinal);
        Assert.Equal(ErrorCode.TableTooLarge, unrecognized.Error?.Code);
    }

    [Fact]
    public void A_table_beats_a_table_error_that_came_with_it()
    {
        var choice = ClickDecision.Decide(Click(table: Table, error: Error()));

        Assert.Same(Table, choice.Request?.Table);
        Assert.Null(choice.Error);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("just some words", Foreign)]
    public void Nothing_left_is_the_nothing_to_copy_error(string? selection, string? link)
    {
        var choice = ClickDecision.Decide(Click(selection, link));

        Assert.Null(choice.Request);
        Assert.Equal(ErrorCode.NothingToCopy, choice.Error?.Code);
    }

    [Fact]
    public void A_table_error_of_a_code_that_is_no_table_problem_is_a_malformed_message_and_names_no_hostile_origin()
    {
        var odd = ClickDecision.Decide(Click(error: new BridgeTableError(ErrorCode.Internal, "https://x.example")));
        var hostile = ClickDecision.Decide(Click(error: new BridgeTableError(ErrorCode.NoTable, "<script>alert(1)</script>")));

        Assert.Equal(ErrorCode.MalformedMessage, odd.Error?.Code);
        Assert.Equal(ErrorCode.NoTable, hostile.Error?.Code);
        Assert.DoesNotContain("script", hostile.Error?.Message, StringComparison.Ordinal);
    }
}
