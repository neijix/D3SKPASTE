namespace D3skPaste.IconBuilder;

/// <summary>Usage: IconBuilder &lt;repo-root&gt; [--check]. Writes (or with --check compares) every icon file.</summary>
public static class Program
{
    private static readonly int[] IcoSizes = [16, 24, 32, 48, 64, 128, 256];
    private static readonly int[] ExtensionSizes = [16, 32, 48, 128];

    public static int Main(string[] args)
    {
        if (args.Length < 1 || args.Length > 2 || (args.Length == 2 && args[1] != "--check"))
        {
            Console.Error.WriteLine("Usage: IconBuilder <repo-root> [--check]");
            return 2;
        }
        bool check = args.Length == 2;
        int bad = 0;
        foreach (var (path, bytes) in Build())
        {
            var full = Path.Combine(args[0], path);
            if (check)
            {
                if (!File.Exists(full) || !File.ReadAllBytes(full).AsSpan().SequenceEqual(bytes))
                {
                    Console.Error.WriteLine($"stale: {path}");
                    bad++;
                }
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, bytes);
        }
        return bad == 0 ? 0 : 1;
    }

    /// <summary>Every output, as repo-relative path and bytes; pure, so two runs are identical.</summary>
    public static IEnumerable<(string Path, byte[] Bytes)> Build()
    {
        var png = new Dictionary<int, byte[]>();
        byte[] P(int s) => png.TryGetValue(s, out var b) ? b : png[s] = Encoders.Png(s, Drawing.Render(s));

        yield return ("packaging/icons/app.ico", Encoders.Ico(IcoSizes.Select(s => (s, P(s))).ToList()));
        yield return ("packaging/icons/app.icns", Encoders.Icns(
        [
            ("icp4", P(16)), ("icp5", P(32)), ("icp6", P(64)), ("ic07", P(128)), ("ic08", P(256)),
            ("ic09", P(512)), ("ic10", P(1024)), ("ic11", P(32)), ("ic12", P(64)), ("ic13", P(256)), ("ic14", P(512)),
        ]));
        yield return ("packaging/icons/app.png", P(512));
        yield return ("packaging/icons/tray.png", P(32));
        foreach (var s in ExtensionSizes) { yield return ($"extension/public/icons/icon-{s}.png", P(s)); }
    }
}
