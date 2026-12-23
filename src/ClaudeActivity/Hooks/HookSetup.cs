using System.Text.Json;

namespace ClaudeActivity.Hooks;

/// <summary>
/// Tells whether this plugin's hook is in ~/.claude/settings.json, so the tiles can say "set up hooks"
/// instead of a quiet "No session" or "All clear" when the hooks were never added. Only the command
/// names in the hooks block are looked at; the answer is cached for a few seconds.
/// </summary>
internal sealed class HookSetup(string settingsPath, string scriptPath)
{
	private static readonly TimeSpan RecheckAfter = TimeSpan.FromSeconds(10);

	private readonly Lock _gate = new();
	private DateTimeOffset _checkedAt = DateTimeOffset.MinValue;
	private bool _installed;

	public static HookSetup ForCurrentUser() => new(
		Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "settings.json"),
		HookFiles.ForCurrentUser().ScriptPath);

	public bool IsInstalled(DateTimeOffset now)
	{
		lock (_gate)
		{
			if (now - _checkedAt < RecheckAfter) return _installed;
			_installed = Check();
			_checkedAt = now;
			return _installed;
		}
	}

	private bool Check()
	{
		try
		{
			using var stream = new FileStream(settingsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			using var document = JsonDocument.Parse(stream, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
			return Contains(document.RootElement, scriptPath);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
		{
			return false;
		}
	}

	/// <summary>True when any hook command in the settings' hooks block runs <paramref name="scriptPath"/>.</summary>
	internal static bool Contains(JsonElement settings, string scriptPath)
	{
		if (settings.ValueKind != JsonValueKind.Object
			|| !settings.TryGetProperty("hooks", out var hooks) || hooks.ValueKind != JsonValueKind.Object) return false;
		foreach (var hookEvent in hooks.EnumerateObject())
		{
			if (hookEvent.Value.ValueKind != JsonValueKind.Array) continue;
			foreach (var entry in hookEvent.Value.EnumerateArray())
			{
				if (entry.ValueKind != JsonValueKind.Object
					|| !entry.TryGetProperty("hooks", out var list) || list.ValueKind != JsonValueKind.Array) continue;
				foreach (var hook in list.EnumerateArray())
				{
					if (hook.ValueKind == JsonValueKind.Object
						&& hook.TryGetProperty("command", out var command) && command.ValueKind == JsonValueKind.String
						&& string.Equals(command.GetString(), scriptPath, StringComparison.Ordinal)) return true;
				}
			}
		}
		return false;
	}
}
