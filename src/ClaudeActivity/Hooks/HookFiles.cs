using System.Text;

namespace ClaudeActivity.Hooks;

/// <summary>
/// The files Claude Code's hooks use to reach the plugin, all in ~/.claude/macrodeck: the hook script
/// itself, the endpoint URL and the token header for the current run, and a copy of the hook
/// configuration to merge into ~/.claude/settings.json. The token file is readable by the user only.
/// </summary>
internal sealed class HookFiles(string directory)
{
	public const string ScriptName = "hook.sh";
	public const string EndpointName = "endpoint";
	public const string HeaderName = "header";
	public const string ConfigName = "hooks.json";

	public static HookFiles ForCurrentUser() =>
		new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "macrodeck"));

	public string Directory { get; } = directory;

	public string ScriptPath => Path.Combine(Directory, ScriptName);

	public void WriteEndpoint(Uri endpoint, string token)
	{
		EnsureDirectory();
		WriteFile(HeaderName, $"{HookEndpoint.TokenHeader}: {token}\n", UnixFileMode.UserRead | UnixFileMode.UserWrite);
		WriteFile(EndpointName, endpoint.AbsoluteUri + "\n", UnixFileMode.UserRead | UnixFileMode.UserWrite);
		WriteFile(ScriptName, Script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		WriteFile(ConfigName, HookConfig(ScriptPath), UnixFileMode.UserRead | UnixFileMode.UserWrite);
	}

	/// <summary>Removes the endpoint so the hook stops posting to a port that is gone. The script stays,
	/// because settings.json still points at it.</summary>
	public void DeleteEndpoint()
	{
		File.Delete(Path.Combine(Directory, EndpointName));
		File.Delete(Path.Combine(Directory, HeaderName));
	}

	private void EnsureDirectory()
	{
		if (OperatingSystem.IsWindows()) System.IO.Directory.CreateDirectory(Directory);
		else System.IO.Directory.CreateDirectory(Directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
	}

	// Written to a temporary name and moved into place so a hook never reads a half-written file.
	private void WriteFile(string name, string content, UnixFileMode mode)
	{
		var path = Path.Combine(Directory, name);
		var temporary = path + ".tmp";
		File.WriteAllText(temporary, content, new UTF8Encoding(false));
		if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temporary, mode);
		File.Move(temporary, path, overwrite: true);
	}

	internal const string Script = """
		#!/bin/sh
		# Claude Activity for Macro Deck: forwards one Claude Code hook event to the plugin.
		# It never blocks or fails Claude Code. No plugin running, no endpoint or a slow reply all end in exit 0.
		DIR="$HOME/.claude/macrodeck"
		[ -r "$DIR/endpoint" ] && [ -r "$DIR/header" ] || { cat >/dev/null; exit 0; }
		read -r URL < "$DIR/endpoint" || { cat >/dev/null; exit 0; }
		curl -s --max-time 1 -X POST -H "Content-Type: application/json" -H @"$DIR/header" \
		  --data-binary @- "$URL" >/dev/null 2>&1
		exit 0

		""";

	internal static readonly string[] HookEvents =
		["SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "Notification", "Stop", "SessionEnd"];

	internal static string HookConfig(string scriptPath)
	{
		var command = System.Text.Json.JsonSerializer.Serialize(scriptPath);
		var lines = HookEvents.Select(name =>
		{
			var matcher = name is "PreToolUse" or "PostToolUse" ? "\"matcher\": \"*\", " : "";
			return $"    \"{name}\": [{{ {matcher}\"hooks\": [{{ \"type\": \"command\", \"command\": {command} }}] }}]";
		});
		return "{\n  \"hooks\": {\n" + string.Join(",\n", lines) + "\n  }\n}\n";
	}
}
