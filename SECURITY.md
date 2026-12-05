# Security policy

## Supported versions

Only the latest release receives security fixes.

## Reporting a vulnerability

Please do not open a public issue for a security problem. Use GitHub's private vulnerability
reporting (the "Report a vulnerability" button under this repository's Security tab) and include:

- what you found and the version it affects,
- the steps to reproduce it,
- the impact you expect.

You will get an answer as soon as it can be read; a fix is released before the details are made public.

## Scope

D3SKPASTE keeps Jira tokens in the operating system's keychain and serves its pages only to the
current user on the loopback interface, behind a one-time token, a session cookie and a per-tab secret.
A way around any of these, or a way to make a token reach a file, a log, a page or the browser extension,
is in scope.
