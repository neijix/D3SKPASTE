namespace D3skPaste.Web.Endpoints;

/// <summary>The words of the extension install steps, one list per Chromium browser (no store: developer mode).</summary>
internal static class AppExtensionSteps
{
    private static readonly (string Browser, string Page)[] Browsers =
    [
        ("Chrome", "chrome://extensions"),
        ("Edge", "edge://extensions"),
        ("Brave", "brave://extensions"),
    ];

    public static ExtensionInstall For(AppFacts facts)
    {
        var browsers = Browsers
            .Select(b => new BrowserSteps(b.Browser, b.Page, StepsFor(facts)))
            .ToList();
        return new ExtensionInstall(facts.ExtensionFolder, facts.Identity.ExtensionName, facts.Identity.ExtensionId, browsers);
    }

    private static string[] StepsFor(AppFacts facts) =>
    [
        "Turn on Developer mode (the switch at the top right of the page).",
        "Choose Load unpacked.",
        $"Select the folder shown above ({facts.Identity.ExtensionName}).",
        "Open a Jira page, then right-click an issue link, a selection or a table: the D3skPaste menu appears.",
    ];
}
