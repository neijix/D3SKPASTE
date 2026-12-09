using D3skPaste.Contracts;
using D3skPaste.Core.Formats;

namespace D3skPaste.Core.Tests.Formats;

public class FormatTests
{
    [Fact]
    public void List_default_columns_follow_the_documented_field_order()
    {
        Assert.Equal(
            ["priority", "issuetype", "key", "summary", "status", "assignee", "reporter", "updated"],
            FormatDefaults.List.Fields.Select(f => f.Field));
        Assert.Equal(FormatKind.List, FormatDefaults.List.Kind);
        Assert.True(FormatDefaults.List.Footer);
    }

    [Fact]
    public void Single_default_is_icon_linked_key_and_summary_then_status()
    {
        Assert.Equal(FormatKind.Single, FormatDefaults.Single.Kind);
        Assert.Equal([FieldIds.IssueType, FieldIds.Key, FieldIds.Summary, FieldIds.Status],
            FormatDefaults.Single.Fields.Select(f => f.Field));
        Assert.True(FormatDefaults.Single.Icons);
        Assert.True(FormatDefaults.Single.StatusColors);
    }

    [Fact]
    public void Defaults_are_valid()
    {
        Assert.Empty(FormatValidator.Validate(FormatDefaults.Single));
        Assert.Empty(FormatValidator.Validate(FormatDefaults.List));
        Assert.Empty(FormatValidator.Validate(FormatDefaults.Set));
    }

    [Fact]
    public void Built_in_look_has_the_tabled_colors()
    {
        Assert.Equal("#FFFFFF", FormatLook.Row);
        Assert.Equal("#FAFBFC", FormatLook.AlternateRow);
        Assert.Equal("#DFE1E6", FormatLook.Border);
        Assert.Equal("8px 12px", FormatLook.Padding);
        Assert.Equal("#172B4D", FormatLook.Text);
        Assert.Equal("#0052CC", FormatLook.Link);
        Assert.Equal("#DEEBFF", FormatLook.Header);
        Assert.Equal("#172B4D", FormatLook.HeaderText);
    }

    [Theory]
    [InlineData(StatusCategory.ToDo, "#42526E")]
    [InlineData(StatusCategory.InProgress, "#0052CC")]
    [InlineData(StatusCategory.Done, "#006644")]
    public void Status_category_colors(StatusCategory category, string color) =>
        Assert.Equal(color, FormatLook.StatusColor(category));

    [Fact]
    public void Resolved_colors_fall_back_to_the_look()
    {
        var f = FormatDefaults.List;
        Assert.Equal(FormatLook.Header, FormatLook.HeaderOf(f));
        Assert.Equal(FormatLook.Row, FormatLook.RowOf(f));
        Assert.Equal(FormatLook.AlternateRow, FormatLook.AlternateRowOf(f));
        Assert.Equal("#112233", FormatLook.HeaderOf(f with { HeaderColor = "#112233" }));
    }

    [Fact]
    public void Unknown_field_is_a_field_level_error()
    {
        var f = FormatDefaults.List with { Fields = [new FormatField("key"), new FormatField("nope")] };
        var e = Assert.Single(FormatValidator.Validate(f));
        Assert.Equal("fields[1].field", e.Path);
    }

    [Fact]
    public void Empty_field_list_is_a_field_level_error()
    {
        var e = Assert.Single(FormatValidator.Validate(FormatDefaults.List with { Fields = [] }));
        Assert.Equal("fields", e.Path);
    }

    [Theory]
    [InlineData("red")]
    [InlineData("#FFF")]
    [InlineData("#GGGGGG")]
    [InlineData("#12345678")]
    [InlineData("")]
    [InlineData("#112233; x:y")]
    [InlineData("#112233\n")]
    public void Bad_colors_are_field_level_errors(string bad)
    {
        var f = FormatDefaults.List with
        {
            Fields = [new FormatField("key", Color: bad)],
            HeaderColor = bad,
            FooterColor = bad,
            RowColor = bad,
            AlternateRowColor = bad,
        };
        var paths = FormatValidator.Validate(f).Select(e => e.Path).ToList();
        Assert.Equal(["fields[0].color", "headerColor", "footerColor", "rowColor", "alternateRowColor"], paths);
    }

    [Fact]
    public void Lowercase_hex_and_null_colors_are_valid()
    {
        var f = FormatDefaults.List with { HeaderColor = "#aabbcc", RowColor = null };
        Assert.Empty(FormatValidator.Validate(f));
    }

    [Fact]
    public void Set_errors_are_prefixed_by_the_format()
    {
        var set = FormatDefaults.Set with { Single = FormatDefaults.Single with { Fields = [] } };
        var e = Assert.Single(FormatValidator.Validate(set));
        Assert.Equal("single.fields", e.Path);
    }

    [Fact]
    public void Wrong_kind_in_its_slot_is_an_error()
    {
        var set = new FormatSet(FormatDefaults.List, FormatDefaults.Single);
        Assert.Equal(["single.kind", "list.kind"], FormatValidator.Validate(set).Select(e => e.Path));
    }

    [Fact]
    public void A_null_field_entry_is_a_field_error_not_a_crash()
    {
        var format = FormatDefaults.List with { Fields = [null!] };

        var e = Assert.Single(FormatValidator.Validate(format));

        Assert.Equal("fields[0]", e.Path);
    }

    [Fact]
    public void Require_valid_throws_invalid_settings_with_bare_field_paths()
    {
        FormatValidator.RequireValid(FormatDefaults.List);

        var e = Assert.Throws<AppException>(() => FormatValidator.RequireValid(FormatDefaults.List with { RowColor = "x" }));

        Assert.Equal(ErrorCode.InvalidSettings, e.Error.Code);
        Assert.Equal("rowColor", Assert.Single(e.Error.FieldErrors!).Path);
    }
}
