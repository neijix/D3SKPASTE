using Microsoft.Extensions.FileProviders;

namespace D3skPaste.Web.Hosting;

/// <summary>The built page (index.html, scripts, styles) the host serves; none registered means no page, only the API.</summary>
public sealed record PageAssets(IFileProvider Files);
