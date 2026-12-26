using System.Text.Json;

namespace ClaudeActivity.Activity;

/// <summary>
/// The part of one Claude Code hook event the plugin keeps. Tool input is reduced to a short target
/// (a file name, a command's first words, a host) as soon as it is parsed; file contents, full
/// commands and prompts are never stored.
/// </summary>
internal sealed record HookEvent(
	string SessionId,
	string EventName,
	string? Cwd,
	string? ToolName,
	string? ToolTarget,
	bool IsIdlePrompt)
{
	internal const int MaxTargetLength = 30;

	public static HookEvent? Parse(JsonElement root)
	{
		if (root.ValueKind != JsonValueKind.Object) return null;
		// Grok Build also runs the hooks in ~/.claude/settings.json: the grok CLI's events carry camelCase keys
		// (hookEventName), the Grok Build app's Cursor-based engine sends Cursor's events (cursor_version).
		// Claude Code sends neither, and they are not Claude sessions, so skip them.
		if (root.TryGetProperty("hookEventName", out _) || root.TryGetProperty("cursor_version", out _)) return null;
		var sessionId = String(root, "session_id");
		var eventName = String(root, "hook_event_name");
		if (string.IsNullOrEmpty(sessionId) || string.IsNullOrEmpty(eventName)) return null;

		var rawTool = String(root, "tool_name");
		var toolInput = root.TryGetProperty("tool_input", out var input) ? input : default;

		return new HookEvent(
			sessionId,
			eventName,
			String(root, "cwd"),
			rawTool is null ? null : ToolDisplayName(rawTool),
			rawTool is null ? null : Target(rawTool, toolInput),
			IsIdleNotification(root));
	}

	// Claude Code sends a Notification both when it needs a permission and when it has sat idle
	// waiting for the next prompt; only the first one means the user is blocking it.
	private static bool IsIdleNotification(JsonElement root)
	{
		if (String(root, "notification_type") is { } type) return type == "idle_prompt";
		return String(root, "message") is { } message
			&& message.Contains("waiting for your input", StringComparison.OrdinalIgnoreCase);
	}

	internal static string ToolDisplayName(string toolName)
	{
		// MCP tools arrive as mcp__<server>__<tool>.
		var cut = toolName.LastIndexOf("__", StringComparison.Ordinal);
		return toolName.StartsWith("mcp__", StringComparison.Ordinal) && cut > 0 ? toolName[(cut + 2)..] : toolName;
	}

	internal static string? Target(string toolName, JsonElement input)
	{
		if (input.ValueKind != JsonValueKind.Object) return null;
		var target = toolName switch
		{
			"Bash" => Command(String(input, "command")),
			"Read" or "Edit" or "Write" or "MultiEdit" => FileName(String(input, "file_path")),
			"NotebookEdit" => FileName(String(input, "notebook_path")),
			"Glob" or "Grep" => String(input, "pattern"),
			"WebFetch" => Host(String(input, "url")),
			"WebSearch" => String(input, "query"),
			"Task" or "Agent" => String(input, "description"),
			_ => null,
		};
		return Shorten(target);
	}

	private static string? Command(string? command)
	{
		if (string.IsNullOrWhiteSpace(command)) return null;
		var first = command.Trim().Split('\n')[0];
		var end = first.IndexOfAny(['|', ';', '&', '>', '<']);
		return (end > 0 ? first[..end] : first).Trim();
	}

	private static string? FileName(string? path) =>
		string.IsNullOrWhiteSpace(path) ? null : Path.GetFileName(path.TrimEnd('/'));

	private static string? Host(string? url) =>
		Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : null;

	internal static string? Shorten(string? text)
	{
		if (string.IsNullOrWhiteSpace(text)) return null;
		var oneLine = text.ReplaceLineEndings(" ").Trim();
		return oneLine.Length <= MaxTargetLength ? oneLine : oneLine[..(MaxTargetLength - 1)].TrimEnd() + "…";
	}

	private static string? String(JsonElement element, string name) =>
		element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
