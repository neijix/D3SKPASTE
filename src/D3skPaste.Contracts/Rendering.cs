namespace D3skPaste.Contracts;

/// <summary>One rendered payload for both Outlook and Teams, shown by the preview and written by Copy.</summary>
/// <param name="Html">Inline-styled HTML fragment.</param>
/// <param name="Text">Plain-text twin.</param>
/// <param name="Shown">Number of issues or rows shown.</param>
/// <param name="CutNote">Visible note when the result was cut at a cap; null otherwise.</param>
public sealed record RenderedResult(string Html, string Text, int Shown, string? CutNote);
