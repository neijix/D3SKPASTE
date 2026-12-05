# Jira Server / Data Center samples, version 10.3.29

Source: a public Jira Data Center site read anonymously (GET only, no account, no token), on
2026-12-03; version 10.3.29 (`server-info.json`). The host is replaced by `jira.example.com`;
every person (name, e-mail, avatar, key) is replaced by a neutral `Sample User N`. Issue text is
public.

| File | Status | Origin |
|---|---|---|
| `search-page-1.json`, `search-page-2.json` | 200 | recorded: `/rest/api/2/search`, `startAt` paging, page size 2, with `total` |
| `search-empty.json` | 200 | recorded: no match, `total: 0` |
| `error-400-invalid-jql.json` | 400 | recorded: JQL syntax error |
| `error-400-unknown-project.json` | 400 | recorded: JQL naming a project that does not exist |
| `error-400-unknown-key.json` | 400 | documentation-shaped: a `key = X-1` search of an unknown key; an anonymous read answers 200 with no issues instead |
| `error-401-anonymous.json` | 401 | recorded: `/rest/api/2/myself` without credentials |
| `account.json` | 200 | documentation-shaped: `/rest/api/2/myself` needs an account |
| `fields.json` | 200 | recorded: `/rest/api/2/field`, trimmed to a few system and custom fields |
| `server-info.json` | 200 | recorded: `/rest/api/2/serverInfo` |
