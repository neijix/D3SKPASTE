namespace D3skPaste.Web.Endpoints;

/// <summary>
/// The words of the extension install steps, one list per Chromium browser. The installed build's extension
/// is a Chrome Web Store item, which the Windows setup also registers with each browser; a source run loads
/// its own folder unpacked (developer mode).
/// </summary>
internal static class AppExtensionSteps
{
    private static readonly (string Browser, string Page, string AddButton)[] Browsers =
    [
        ("Chrome", "chrome://extensions", "Add to Chrome"),
        ("Edge", "edge://extensions", "Allow extensions from other stores, then Get"),
        ("Brave", "brave://extensions", "Add to Brave"),
    ];

    public static ExtensionInstall For(AppFacts facts)
    {
        var store = facts.Identity.ExtensionStoreUrl;
        var browsers = Browsers
            .Select(b => new BrowserSteps(b.Browser, b.Page, store is null ? UnpackedSteps(facts) : StoreSteps(facts, b.Browser, b.AddButton)))
            .ToList();
        return new ExtensionInstall(facts.ExtensionFolder, facts.Identity.ExtensionName, facts.Identity.ExtensionId, store, browsers);
    }

    private static string[] StoreSteps(AppFacts facts, string browser, string addButton) =>
    [
        $"Restart {browser}. If it says that {facts.Identity.ExtensionName} was added, enable the extension.",
        $"No such message: open the Chrome Web Store page above and choose {addButton}.",
        $"If {browser}'s extensions page still lists an older {facts.Identity.ExtensionName} loaded unpacked, remove that one.",
        "Open the extension's options and choose Grant access for your Jira server.",
        "Open a Jira page, then right-click an issue link, a selection or a table: the D3SKPASTE menu appears.",
    ];

    private static string[] UnpackedSteps(AppFacts facts) =>
    [
        "Turn on Developer mode (the switch at the top right of the page).",
        "Choose Load unpacked.",
        $"Select the folder shown above ({facts.Identity.ExtensionName}).",
        "Open the extension's options and choose Grant access for your Jira server.",
        "Open a Jira page, then right-click an issue link, a selection or a table: the D3SKPASTE menu appears.",
    ];
}
