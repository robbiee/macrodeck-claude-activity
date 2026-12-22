#!/bin/sh
# Walks the widgets through every state with a pretend session, so you can see each tile without
# waiting for a real one: working, running a tool, needs you, all clear, then gone.
# Needs the plugin running in Macro Deck. Usage: sh tools/try-states.sh [seconds per state, default 5]
DIR="$HOME/.claude/macrodeck"
STEP="${1:-5}"
[ -r "$DIR/endpoint" ] && [ -r "$DIR/header" ] || { echo "The plugin is not running (no $DIR/endpoint)."; exit 1; }
URL=$(cat "$DIR/endpoint")
send() {
	printf '%s' "$1" | curl -s -o /dev/null -w "%{http_code}" -X POST -H "Content-Type: application/json" \
		-H @"$DIR/header" --data-binary @- "$URL"
}
show() { echo "$1"; sleep "$STEP"; }
S='"session_id":"try-states","cwd":"/tmp/try-states"'
send "{$S,\"hook_event_name\":\"UserPromptSubmit\"}" >/dev/null; show "working (typing)"
send "{$S,\"hook_event_name\":\"PreToolUse\",\"tool_name\":\"Bash\",\"tool_input\":{\"command\":\"npm test\"}}" >/dev/null; show "running a tool"
send "{$S,\"hook_event_name\":\"PermissionRequest\",\"tool_name\":\"Bash\",\"tool_input\":{\"command\":\"npm test\"}}" >/dev/null; show "needs you (red, stop sign)"
send "{$S,\"hook_event_name\":\"PostToolUse\",\"tool_name\":\"Bash\",\"tool_input\":{\"command\":\"npm test\"}}" >/dev/null; show "all clear (approved, working again)"
send "{$S,\"hook_event_name\":\"Stop\"}" >/dev/null; show "idle (dozing)"
code=$(send "{$S,\"hook_event_name\":\"SessionEnd\"}")
[ "$code" = 204 ] && echo "done: the pretend session is gone" || echo "the plugin answered $code"
