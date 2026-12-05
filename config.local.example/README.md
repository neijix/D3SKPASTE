# config.local

A source run (the dev identity) keeps its settings in `config.local/` at the root of the checkout.
This folder is git-ignored. To start from nothing, run the app once: it creates `config.local/settings.json`
when you save a server or a format.

- `settings.json` holds the servers and the two formats. It never holds a Jira token: tokens live in the
  OS keychain only.
- A file that cannot be read is renamed to `settings.corrupt-<time>.json`, the defaults are used and the
  app shows a notice. Nothing is deleted.
- `D3SKPASTE_CONFIG_LOCAL=<folder>` uses another folder; `D3SKPASTE_CONFIG_LOCAL=none` uses the defaults
  and writes nothing (what tests and proof tools set).
- An installed copy ignores this folder: it uses the per-user app-data folder (`D3SKPASTE`), which an
  uninstall keeps.
