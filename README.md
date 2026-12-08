# D3SKPASTE

D3SKPASTE copies Jira issues, filters and dashboard tables so that they paste with their format into Outlook and Teams.

It has two parts. A tray app (Windows and macOS) holds your Jira settings and writes the clipboard. A browser extension (Chrome, Edge, Brave) adds a right-click menu on Jira pages.

In a Jira page, right-click an issue link, a filter link, selected JQL or a dashboard table. Then choose one:

- **D3SKPASTE > Copy now** puts the result on the clipboard.
- **D3SKPASTE > Open preview** shows the result in your browser first.

Firefox, Safari and Linux are not supported.

## Install on Windows

1. Download `d3skpaste-<version>-windows-x86_64-setup.exe` from the Releases page of this repository and run it.
2. Choose the install folder when the setup asks.
3. Install the extension (see below).

A portable `.zip` is also on the Releases page. Uninstalling keeps your settings.

## Install on macOS

1. Download `d3skpaste-<version>-macos-arm64.dmg` (Apple silicon) and drag D3skPaste to Applications.
2. The app is signed ad hoc, not notarized. The first time, right-click the app, choose **Open**, then confirm **Open** again.
3. Install the extension (see below).

## Install the extension

The extension comes from the [Chrome Web Store](https://chromewebstore.google.com/detail/bpcfachjcohagmdpfegklmcllhodmjfi). The store lists it only for people who have that link.

- **Windows.** The setup offers the extension to Chrome, Edge and Brave. Restart the browser and choose **Enable extension** when it says that D3SKPASTE was added. If no message appears, open the store page and choose **Add to Chrome** (Edge: **Allow extensions from other stores**, then **Get**).
- **macOS.** Open the store page and choose **Add to Chrome**.

Then open the extension's options and choose **Grant access** for your Jira server. **Settings > General** in the app repeats these steps.

The extension id is `bpcfachjcohagmdpfegklmcllhodmjfi`. Up to 0.1.2 the extension was loaded unpacked with the id `flhihkibakofafoafkncfdnicjpgphjp`: that copy keeps working, but remove it from the browser's extensions page once the store one is on. The app registers its native host for Chrome, Edge and Brave on its own.

## Connect to Jira

In **Settings > Servers**, add each Jira server and press **Test**.

- Jira Cloud: your email and an API token.
- Jira Server and Data Center: a personal access token.

Tokens are kept in the system keychain, never in a file. Server addresses use `https`. Plain `http` needs a switch on that server.

For each server, the extension asks you once, with a click, for permission on that one origin (host and port). It gets no access to other sites.

**Settings > Formats** sets the fields, colors and text of a single link and of a list. A list holds at most 500 issues.

## Update

Open **Settings > General** to check for an update and install it. The app accepts only a release signed with the project key.

A build without the updater says "not in this build". Download the new installer from the Releases page instead.

## Start at login

Turn it on and off in the tray menu or in **Settings > General**. The tray menu also opens the preview and the settings, and quits the app.

`D3skPaste --quit` asks the running app to quit. It exits 0 when the app quit, 1 when none was running, 2 when it refused.

## Build

You need the .NET SDK 10 and Node.js (with npm).

```
./check.sh          # restore, format, build, tests, web and extension checks (check.ps1 on Windows)
./start.sh          # run the dev app; stop it with ./stop.sh, force it with ./kill.sh (.ps1 on Windows)
```

A source run is the `dev` identity: port 4871, settings in `config.local/`, its own extension (`dist/extension/dev`) and native host. It can run beside an installed copy (port 4870). On Windows, `packaging/native-host/register-dev.ps1 -HostExe <path to D3skPaste.NativeHost.exe>` registers the dev host (`register-dev.sh` on macOS), so the dev extension can reach the dev app.

`npm run build:store` in `extension/` makes the Chrome Web Store package, `dist/extension/D3SKPASTE-<version>-chrome-web-store.zip`: the installed build without its `key`, since the store keeps its own.

`.env.example` lists the optional settings of the build scripts.
