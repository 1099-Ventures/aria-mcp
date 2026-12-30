# Ten99.Aria.Mcp.Calendar.O365

ARIA's Microsoft 365 (Outlook / Microsoft Graph) **calendar** MCP server. A **read/scheduling surface**
over a mailbox's calendar for Claude Desktop/Code and ARIA agents: the tooling half, scheduling *policy*
belongs in an agent.

Separate from the [email MCP](../Ten99.Aria.Mcp.Email.O365/README.md), over its own neutral contract
`Ten99.Aria.Integration.Graph.Calendar` (despite the `Graph` in the name, the contract is provider-neutral,
with CalDAV as the documented P1 second backend). Runs via `dnx` (packaged as a dotnet tool).

This package ships the **read surface** (events, free/busy, find-times, working hours). RSVP and write
tools (create/update/cancel, Teams meetings, ICS import) arrive in later stories, gated off by default
behind `Calendar:Auth:AllowWrite`.

## Running it

Requires the .NET 10 SDK; the first run fetches the package from NuGet (`--yes` accepts the prompt).
Configure it with the `Calendar:Auth` settings (see **Auth** below) — here via env vars on the MCP-client
entry.

- **macOS / Linux:** `dotnet dnx Ten99.Aria.Mcp.Calendar.O365 --yes`
- **Windows:** `dnx Ten99.Aria.Mcp.Calendar.O365 --yes`

```json
{
  "mcpServers": {
    "calendar-o365": {
      "command": "dotnet",
      "args": ["dnx", "Ten99.Aria.Mcp.Calendar.O365", "--yes"],
      "env": {
        "Calendar__Auth__AuthMode": "interactive",
        "Calendar__Auth__ClientId": "<your-entra-app-client-id>",
        "Calendar__Auth__DefaultMailbox": "you@your-org.com"
      }
    }
  }
}
```

(On Windows you can set `"command": "dnx"` and drop the leading `"dnx"` arg.)

## Tools
- `calendar_health` — connection + mailbox access check. Reads the mailbox's time zone + working hours as a
  cheap authenticated probe and reports the active auth mode.
- `calendar_read_events` — events overlapping a window, recurrences expanded (Graph `calendarView`), ordered
  by start. Window via `start`/`end` (ISO-8601) or `start` + `days` (default 7); `calendarId` selects a
  non-default calendar. Times are returned in **UTC**, with each event's original start time zone alongside.
  Lean rows: subject, start/end, location, organizer, attendees + responses, online-meeting join URL,
  `showAs`, recurrence flag.
- `calendar_read_freebusy` — free/busy for one or more `schedules` (comma/semicolon-separated UPNs; defaults
  to the acting mailbox) over a window, via Graph `getSchedule`. Returns each schedule's availability-view
  string, busy slots, and **working hours with time zone** — the key input for multi-timezone scheduling.
  Works under both delegated and app-only auth.
- `calendar_find_times` — ranked candidate meeting times for a set of `attendees`, via Graph
  `findMeetingTimes`, with per-attendee availability and a confidence score. **Delegated-only at Graph:**
  under app-only auth it is not supported and errors — an autonomous agent should use
  `calendar_read_freebusy` and pick slots itself.
- `calendar_read_worktime` — a mailbox's time zone and working hours from Graph `mailboxSettings`
  (`MailboxSettings.Read`). The per-day work location (office/remote) is a delegated-only Graph feature and
  is not returned here.

## Tool naming & grouped permissions
Tools are class-segmented so a client can grant by group (Claude Code globs after `mcp__<server>__`):
- **`calendar_read_*`** — reads (events, free/busy, find-times, work time), no side effects · `calendar_health`
  — diagnostic.

Write and RSVP groups (`calendar_write_*`, `calendar_respond_*`) land in later stories, gated as a group and
off by default (`Calendar:Auth:AllowWrite=true` to enable).

```
allow  mcp__calendar-o365__calendar_read_*     # all reads
```

## Mailbox targeting
Every tool takes an optional `mailbox` (a UPN), defaulting to `Calendar:Auth:DefaultMailbox` when omitted.
The credential is the same regardless of mailbox (it's just the `/users/{mailbox}` segment); reaching a
shared/other mailbox's calendar needs `Calendars.ReadWrite.Shared` (in the delegated scope set). Results
carry the resolved `mailbox`.

## Auth (`authMode`)
Three modes (credentials come from the shared `Ten99.Aria.Identity.EntraId` factory), identical in shape to
the email MCP:
- **`servicePrincipal`** (default; `clientcredential` alias) — app-only. Needs `tenantId`, `clientId`, a
  secret or certificate, and admin-consented application permissions. Uses `/.default`.
- **`managedIdentity`** — app-only via Azure Managed Identity, no secret. System-assigned needs only
  `defaultMailbox`; user-assigned adds the identity's `clientId`.
- **`interactive`** — desktop browser sign-in as the signed-in user (delegated scopes), with a persistent,
  per-account token cache. Needs `clientId` and `defaultMailbox` (the sign-in login hint).

**Delegated scopes** (default): `Calendars.ReadWrite`, `Calendars.ReadWrite.Shared`, `MailboxSettings.Read`,
`User.Read` — all **no admin consent**. Override with `Calendar__Auth__Scopes` (replace) or
`Calendar__Auth__AdditionalScopes` (extend) for a leaner or wider ask.

Config lives under the **`Calendar:Auth`** section. Supply it via:
- **env** — `Calendar__Auth__ClientId`, `Calendar__Auth__TenantId`, `Calendar__Auth__DefaultMailbox`,
  `Calendar__Auth__AuthMode` (+ `Calendar__Auth__ClientSecret` **or**
  `Calendar__Auth__ClientCertThumbprint`/`ClientCertPath`/`ClientCertPassword` for app-only).
- **CLI** — friendly switches: `--clientId`, `--tenantId`, `--defaultMailbox`, `--authMode`,
  `--clientSecret`, `--clientCertThumbprint`, `--clientCertPath`, `--clientCertPassword`.
- **user secrets** — the `Calendar:Auth` section.

### App-only capability gaps
For **fully autonomous (app-only) agents**, two calendar capabilities differ from delegated auth:
- **`findMeetingTimes` (`calendar_find_times`)** is delegated-only — not available app-only. Use
  `calendar_read_freebusy` and pick slots in the agent instead.
- The per-day **work location** (office/remote) set/read is delegated-only and is not exposed here.

Isolating an app-only agent to specific mailboxes (RBAC for Applications vs Application Access Policy) is
covered in the wiki: *Implementation/MCP-Servers/Graph-App-Only-Permissions-And-Mailbox-Scoping*.

## Vocabulary-agnostic
The MCP holds **no scheduling policy of its own** — it reads any mailbox's calendar and free/busy; ARIA's
scheduling conventions live in the agent, exactly as with the email backends.
