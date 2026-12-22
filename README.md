# Claude Activity: a Macro Deck 3 plugin

<a href="https://macro-deck.app/store/io.tokiolabs.claude-activity">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://assets.macro-deck.app/branding/Open%20in%20the%20Macro%20Deck%20Store%20Badge%20Dark.png">
    <img alt="Open in the Macro Deck Store" src="https://assets.macro-deck.app/branding/Open%20in%20the%20Macro%20Deck%20Store%20Badge%20Light.png" height="56">
  </picture>
</a>

Shows what Claude Code is doing on your Macro Deck tiles: which project a session is in, whether it is
working, running a tool, idle, or **waiting for your permission**, and for how long. Built for
Macro Deck 3.1 on macOS (Apple Silicon). Published by tokiolabs.

It reads only the hook events Claude Code sends on your own computer.

## How it works

```
Claude Code ──hook──▶ ~/.claude/macrodeck/hook.sh ──curl, loopback only──▶ plugin ──▶ variables and widgets
```

- When the plugin starts it writes three files to `~/.claude/macrodeck/`: `hook.sh`, `endpoint` (the
  plugin's loopback URL, which changes with every start) and `header` (a random token for this run,
  readable by you only). On a normal stop it removes `endpoint` and `header`.
- Claude Code runs `hook.sh` on each hook event and pipes the event's JSON to it. The script posts it to
  the plugin with `curl --max-time 1` and always exits 0, so Claude Code is never slowed down or broken,
  whether or not Macro Deck is running.
- The plugin keeps a short summary per session and drops everything else at once: the project folder's
  name, the status, the tool name and a short target (a file name, a command's first words up to the
  first pipe, a host). File contents, full commands and prompts are never stored, logged or sent
  anywhere. Nothing leaves your computer.
- A session disappears on SessionEnd or after 30 minutes without an event (4 hours while it waits for you).

| Event | Status |
|---|---|
| SessionStart, Stop | `idle` |
| UserPromptSubmit, PostToolUse | `working` |
| PreToolUse | `tool`, with the tool and its target |
| Notification (permission) | `waiting` |
| Notification ("waiting for your input" reminder) | stays `idle` |
| SessionEnd | removed |

## Setup

1. Install the plugin in Macro Deck and let it start once. It writes `~/.claude/macrodeck/hooks.json`.
2. Merge the `hooks` block from that file into `~/.claude/settings.json` (create the file if it does not
   exist). It runs `~/.claude/macrodeck/hook.sh` on SessionStart, UserPromptSubmit, PreToolUse,
   PostToolUse, Notification, Stop and SessionEnd. Keep any hooks you already have.
3. Start a new Claude Code session. `claude_activity_hooks` turns `connected` with the first event.

To remove: delete those hook entries from `~/.claude/settings.json` and the `~/.claude/macrodeck` folder.

Requires `curl` (part of macOS) and Claude Code with hooks support.

## Widgets

| Widget | Shows |
|---|---|
| Claude session (text) | project, status in colour (green working, amber waiting, grey idle), current tool and how long. Picks the session waiting longest for you, else the most recent one |
| Claude session (buddy) | the same session as an animated pixel character with the project name under it: typing while working, swinging a tool while a tool runs, waving with a "!" when it needs you, dozing when idle |
| Claude needs you (text) | dark "All clear" until a session waits for your permission, then red "Needs you" with the project and how many more are waiting |
| Claude needs you (buddy) | the buddy walks in the sunshine under "All clear", then waits at a stop sign on red, "!" popping out of him, with the waiting project and how many more |

## Variables

All names start with `claude_activity_`.

| Variable | |
|---|---|
| `sessions` | active sessions |
| `waiting` | sessions waiting for you |
| `hooks` | `connected` once an event has arrived since Macro Deck started, else `no_events` |
| `status`, `project`, `tool`, `since`, `color` | the session a single tile shows (waiting first, else most recent) |
| `s1_*` to `s4_*` | the same five for up to four sessions, in the order they started |

`status` is `working`, `tool`, `waiting`, `idle` or `none`. `color` is a Color variable for tile
backgrounds.

## Known limitations

- macOS only for now (the hook script is a POSIX shell script).
- If Macro Deck is killed rather than stopped, `endpoint` stays behind until the next start. The hook
  then gets "connection refused" at once and exits 0.
- A session started before the plugin shows up with its next event.

## Development

```bash
dotnet build
dotnet test
macrodeck-plugin test --project src/ClaudeActivity            # conformance suite
macrodeck-plugin preview render --project src/ClaudeActivity  # widget previews, sample data
macrodeck-plugin run --project src/ClaudeActivity --stub-host --mode Managed
```

[AGENTS.md](AGENTS.md) holds the Macro Deck plugin rules from the official template. A GitHub release
runs `.github/workflows/release.yml`, which builds, tests, runs the conformance suite and uploads the
build to the Creator Portal.

## License

MIT, see [LICENSE](LICENSE). The icon and the buddy animations (drawn by `tools/buddy/make_buddy.py`, run it to regenerate `tools/buddy/gifs`) were made with AI assistance, as the
manifest's `ai` block declares. Not affiliated with or endorsed by Anthropic or Macro Deck.
