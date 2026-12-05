using D3skPaste.Contracts;

namespace D3skPaste.Tests.Shared;

/// <summary>Small records for tests; placeholder hosts only.</summary>
public static class Samples
{
    public static JiraServer Cloud(string id = "cloud", string baseUrl = "https://acme.atlassian.net", bool isDefault = false) =>
        new(id, "Acme Cloud", ServerKind.Cloud, baseUrl, "user@example.com", false, isDefault);

    public static JiraServer Server(string id = "server", string baseUrl = "https://jira.example.com", bool isDefault = false) =>
        new(id, "Acme Server", ServerKind.Server, baseUrl, null, false, isDefault);

    public static JiraIssue Issue(string key = "ABC-1", string baseUrl = "https://acme.atlassian.net") =>
        new(key, $"{baseUrl}/browse/{key}", $"Summary of {key}", "Bug", null, "In Progress", StatusCategory.InProgress,
            "High", "Ann Assignee", "Rob Reporter", new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));

    public static CapturedTable Table(int rows = 2) =>
        new("Open bugs", "https://acme.atlassian.net/jira/dashboards/1", Enumerable.Range(0, rows).Select(r =>
            new TableRow([new TableCell([new CellRun(r == 0 ? RunKind.Text : RunKind.Link, r == 0 ? "Key" : $"ABC-{r}", r == 0 ? null : $"https://acme.atlassian.net/browse/ABC-{r}")], IsHeader: r == 0)])).ToList());
}

/// <summary>Finds files of the repository from a test's run folder.</summary>
public static class RepoPaths
{
    public static string Root { get; } = FindRoot();

    public static string Fixtures => Path.Combine(Root, "tests", "fixtures");

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "D3skPaste.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("D3skPaste.slnx not found above " + AppContext.BaseDirectory);
    }
}
