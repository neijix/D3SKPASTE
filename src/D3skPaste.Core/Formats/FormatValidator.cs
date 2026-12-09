using System.Text.RegularExpressions;
using D3skPaste.Contracts;

namespace D3skPaste.Core.Formats;

/// <summary>Field-level validation of a format; an empty result means valid.</summary>
public static partial class FormatValidator
{
    public static IReadOnlyList<FieldError> Validate(JiraFormat format)
    {
        var errors = new List<FieldError>();
        if (format.Fields is null || format.Fields.Count == 0)
        {
            errors.Add(new FieldError("fields", "Choose at least one field."));
        }
        else
        {
            for (var i = 0; i < format.Fields.Count; i++)
            {
                var field = format.Fields[i];
                if (field is null)
                {
                    errors.Add(new FieldError($"fields[{i}]", "A field entry is empty."));
                    continue;
                }

                if (!FieldIds.All.Contains(field.Field))
                {
                    errors.Add(new FieldError($"fields[{i}].field", $"Unknown field \"{field.Field}\"."));
                }

                CheckColor(errors, $"fields[{i}].color", field.Color);
            }
        }

        CheckColor(errors, "headerColor", format.HeaderColor);
        CheckColor(errors, "footerColor", format.FooterColor);
        CheckColor(errors, "rowColor", format.RowColor);
        CheckColor(errors, "alternateRowColor", format.AlternateRowColor);
        return errors;
    }

    /// <summary>Throws <see cref="ErrorCode.InvalidSettings"/> carrying the bare field-error paths when the format is invalid.</summary>
    public static void RequireValid(JiraFormat format)
    {
        var errors = Validate(format);
        if (errors.Count > 0)
        {
            throw new AppException(AppErrors.Of(ErrorCode.InvalidSettings) with { FieldErrors = errors });
        }
    }

    /// <summary>Validates both formats; paths are prefixed <c>single.</c> and <c>list.</c>.</summary>
    public static IReadOnlyList<FieldError> Validate(FormatSet set)
    {
        var errors = new List<FieldError>();
        Add(errors, "single", set.Single, FormatKind.Single);
        Add(errors, "list", set.List, FormatKind.List);
        return errors;
    }

    private static void Add(List<FieldError> errors, string prefix, JiraFormat format, FormatKind kind)
    {
        if (format.Kind != kind)
        {
            errors.Add(new FieldError($"{prefix}.kind", $"This format must be of kind {kind}."));
        }

        errors.AddRange(Validate(format).Select(e => e with { Path = $"{prefix}.{e.Path}" }));
    }

    private static void CheckColor(List<FieldError> errors, string path, string? color)
    {
        if (color is not null && !HexColor().IsMatch(color))
        {
            errors.Add(new FieldError(path, "Use a color such as #0052CC."));
        }
    }

    [GeneratedRegex(@"^#[0-9A-Fa-f]{6}\z")]
    private static partial Regex HexColor();
}
