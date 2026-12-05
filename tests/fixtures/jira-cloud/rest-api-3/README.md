# Jira Cloud samples, REST API 3

Source: a public Jira Cloud site read anonymously (GET only, no account, no token), on
2026-12-03; deployment type Cloud, build 100297 (`server-info.json`). The host is replaced by
`example.atlassian.net`; every person (name, e-mail, avatar, account id) is replaced by a
neutral `Sample User N`; page tokens are replaced by a neutral string. Issue text is public.

| File | Status | Origin |
|---|---|---|
| `search-page-1.json`, `search-page-2.json` | 200 | recorded: `/rest/api/3/search/jql`, page size 2, token paging (`nextPageToken`, `isLast: false`) |
| `search-last-page.json` | 200 | recorded: one issue, no token, `isLast: true` |
| `search-empty.json` | 200 | recorded: no match (an anonymous caller cannot see the issue) |
| `error-400-invalid-jql.json` | 400 | recorded: `errorMessages` for a JQL syntax error |
| `error-401-unauthorized.json` | 401 | documentation-shaped (recorded body is plain text, here as JSON) |
| `error-400-unknown-key.json` | 400 | documentation-shaped: a `key = X-1` search of an unknown key; an anonymous read answers 200 with no issues instead |
| `account.json` | 200 | documentation-shaped: `/rest/api/3/myself` needs an account |
| `fields.json` | 200 | recorded: `/rest/api/3/field`, trimmed to a few system and custom fields |
| `server-info.json` | 200 | recorded: `/rest/api/3/serverInfo` |
