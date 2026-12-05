using System.Xml.Linq;

namespace D3skPaste.Platform.Autostart;

/// <summary>
/// A per-user LaunchAgent plist (<c>RunAtLoad</c>) named by a label. launchd reads it at the next
/// login, so no <c>launchctl</c> call is needed. The folder is a parameter so tests never touch
/// the real <c>~/Library/LaunchAgents</c>.
/// </summary>
public sealed class MacLaunchAgentBackend(string directory, string label) : IAutostartBackend
{
    private string PlistPath => Path.Combine(directory, label + ".plist");

    public static string DefaultDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents");

    public string? Read()
    {
        if (!File.Exists(PlistPath))
        {
            return null;
        }

        try
        {
            var dict = XDocument.Load(PlistPath).Root?.Element("dict");
            var keys = dict?.Elements().ToList() ?? [];
            for (var i = 0; i + 1 < keys.Count; i++)
            {
                if (keys[i].Name == "key" && keys[i].Value == "ProgramArguments")
                {
                    var first = keys[i + 1].Elements("string").FirstOrDefault()?.Value;
                    return first is null ? string.Empty : AutostartService.Quote(first);
                }
            }
        }
        catch (System.Xml.XmlException)
        {
            // An unreadable file is an entry that is not ours: stale, so turning it on rewrites it.
        }

        return string.Empty;
    }

    public void Write(string command)
    {
        Directory.CreateDirectory(directory);
        var executable = command.Trim('"');
        var plist = new XDocument(
            new XDocumentType("plist", "-//Apple//DTD PLIST 1.0//EN", "http://www.apple.com/DTDs/PropertyList-1.0.dtd", null),
            new XElement(
                "plist",
                new XAttribute("version", "1.0"),
                new XElement(
                    "dict",
                    new XElement("key", "Label"),
                    new XElement("string", label),
                    new XElement("key", "ProgramArguments"),
                    new XElement("array", new XElement("string", executable)),
                    new XElement("key", "RunAtLoad"),
                    new XElement("true"))));
        File.WriteAllText(PlistPath, plist.ToString());
    }

    public void Delete()
    {
        if (File.Exists(PlistPath))
        {
            File.Delete(PlistPath);
        }
    }
}
