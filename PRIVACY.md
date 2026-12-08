# Privacy policy

This policy covers the D3SKPASTE desktop app and the D3SKPASTE browser extension.

## Short version

D3SKPASTE has no server. Nothing you copy, and nothing about you, is sent to the developer or to
anyone else. There is no account, no analytics, no advertising, and no data is sold or shared.

## What the browser extension reads

The extension acts only when you pick one of its menu items ("Copy now" or "Open preview") on a page
of a Jira server that you configured in the D3SKPASTE app and then allowed on the extension's options
page. On other sites it does nothing and has no access.

When you pick a menu item, the extension reads, from the page you are on:

- the text you selected, or the link under the pointer, or the table under the pointer (its cells,
  their text, links and images, at most 500 rows);
- the address and title of that page, so that the copy can link back to it.

Images in a table are downloaded from the address the page gives them, without cookies or other
credentials, and only up to a fixed size.

The extension passes what it read to the D3SKPASTE app on the same computer, through the browser's
native messaging channel. It does not send it anywhere else, and it does not store it: the extension
keeps no data of its own. The sites you allowed are kept by the browser as ordinary site permissions;
you can withdraw them at any time on the options page or in the browser's extension settings.

## What the desktop app does with it

The app turns what the extension read into a table or link that you can paste into Outlook or Teams,
and places it on your clipboard. If you asked for a preview, the app keeps the result in memory so the
preview page can show it: at most 20 results, each dropped after 30 minutes or when the app quits.
Nothing is written to disk.

The app connects to:

- the Jira servers you configure, with the access token you give it, to read issue details. The token
  is kept in your operating system's keychain and is never given to the browser extension;
- GitHub, to check for and download new versions of D3SKPASTE.

Its own pages are served only on your computer (the loopback interface), to your user account.

## Changes

If this policy changes, the new version is published in this repository, with its history in the
commit log.

## Contact

Questions about this policy can be asked through this repository's issues.
