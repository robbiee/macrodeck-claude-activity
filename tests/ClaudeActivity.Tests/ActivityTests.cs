using System.Text;
using System.Text.Json;
using ClaudeActivity.Activity;
using ClaudeActivity.Hooks;
using ClaudeActivity.Widgets;
using MacroDeck.Plugin.Testing;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace ClaudeActivity.Tests;

[TestFixture]
public sealed class HookEventTests
{
	private static HookEvent Parse(string json)
	{
		using var document = JsonDocument.Parse(json);
		return HookEvent.Parse(document.RootElement)!;
	}

	[Test]
	public void Keeps_only_a_short_target_from_tool_input()
	{
		var e = Parse("""{"session_id":"a","hook_event_name":"PreToolUse","cwd":"/Users/me/src/my-app","tool_name":"Write","tool_input":{"file_path":"/Users/me/src/my-app/src/secret.ts","content":"lots of code"}}""");
		Assert.That(e.ToolName, Is.EqualTo("Write"));
		Assert.That(e.ToolTarget, Is.EqualTo("secret.ts"));
	}

	[Test]
	public void A_command_is_cut_at_the_first_pipe_or_chain()
	{
		using var input = JsonDocument.Parse("""{"command":"npm test -- --watch=false | tail -20"}""");
		Assert.That(HookEvent.Target("Bash", input.RootElement), Is.EqualTo("npm test -- --watch=false"));
	}

	[Test]
	public void Long_targets_are_shortened()
	{
		var target = HookEvent.Shorten(new string('x', 80))!;
		Assert.That(target, Has.Length.EqualTo(HookEvent.MaxTargetLength));
		Assert.That(target, Does.EndWith("…"));
	}

	[Test]
	public void Mcp_tools_show_their_own_name()
	{
		Assert.That(HookEvent.ToolDisplayName("mcp__github__create_issue"), Is.EqualTo("create_issue"));
	}

	[Test]
	public void An_idle_reminder_is_told_apart_from_a_permission_prompt()
	{
		Assert.That(Parse("""{"session_id":"a","hook_event_name":"Notification","message":"Claude is waiting for your input"}""").IsIdlePrompt, Is.True);
		Assert.That(Parse("""{"session_id":"a","hook_event_name":"Notification","message":"Claude needs your permission to use Bash"}""").IsIdlePrompt, Is.False);
		Assert.That(Parse("""{"session_id":"a","hook_event_name":"Notification","notification_type":"permission_prompt","message":"waiting for your input"}""").IsIdlePrompt, Is.False);
	}

	[Test]
	public void Grok_build_events_are_not_claude_sessions()
	{
		using var grok = JsonDocument.Parse("""{"hookEventName":"pre_tool_use","hook_event_name":"PreToolUse","sessionId":"g","session_id":"g","cwd":"/src/app","tool_name":"run_terminal_command"}""");
		Assert.That(HookEvent.Parse(grok.RootElement), Is.Null);
		using var app = JsonDocument.Parse("""{"conversation_id":"c","session_id":"c","hook_event_name":"preToolUse","cursor_version":"3.36.4","workspace_roots":["/src/app"],"tool_name":"Shell"}""");
		Assert.That(HookEvent.Parse(app.RootElement), Is.Null);
	}

	[Test]
	public void An_event_without_a_session_is_ignored()
	{
		using var document = JsonDocument.Parse("""{"hook_event_name":"Stop"}""");
		Assert.That(HookEvent.Parse(document.RootElement), Is.Null);
	}
}

[TestFixture]
public sealed class ActivityTrackerTests
{
	private static readonly DateTimeOffset T0 = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

	private static HookEvent E(string name, string session = "s1", string? tool = null, string? target = null, bool idle = false) =>
		new(session, name, "/Users/me/src/my-app", tool, target, idle);

	[Test]
	public void Follows_a_turn_from_prompt_to_stop()
	{
		var tracker = new ActivityTracker();
		tracker.Apply(E("SessionStart"), T0);
		Assert.That(tracker.Snapshot(T0).Current!.Status, Is.EqualTo(ActivityStatus.Idle));

		tracker.Apply(E("UserPromptSubmit"), T0.AddSeconds(1));
		Assert.That(tracker.Snapshot(T0).Current!.Status, Is.EqualTo(ActivityStatus.Working));

		tracker.Apply(E("PreToolUse", tool: "Edit", target: "README.md"), T0.AddSeconds(2));
		var running = tracker.Snapshot(T0).Current!;
		Assert.That(running.Status, Is.EqualTo(ActivityStatus.Tool));
		Assert.That(running.ToolText, Is.EqualTo("Edit · README.md"));
		Assert.That(running.Project, Is.EqualTo("my-app"));

		tracker.Apply(E("PostToolUse", tool: "Edit"), T0.AddSeconds(3));
		Assert.That(tracker.Snapshot(T0).Current!.Status, Is.EqualTo(ActivityStatus.Working));

		tracker.Apply(E("Stop"), T0.AddSeconds(4));
		var done = tracker.Snapshot(T0).Current!;
		Assert.That(done.Status, Is.EqualTo(ActivityStatus.Idle));
		Assert.That(done.ToolText, Is.EqualTo("Edit · README.md"), "the last tool stays visible after the turn");
	}

	[Test]
	public void A_permission_prompt_waits_until_the_tool_runs()
	{
		var tracker = new ActivityTracker();
		tracker.Apply(E("PreToolUse", tool: "Bash", target: "rm -rf build"), T0);
		tracker.Apply(E("Notification"), T0.AddSeconds(1));
		Assert.That(tracker.Snapshot(T0).WaitingCount, Is.EqualTo(1));

		tracker.Apply(E("PostToolUse", tool: "Bash"), T0.AddSeconds(5));
		Assert.That(tracker.Snapshot(T0).WaitingCount, Is.EqualTo(0));
	}

	[Test]
	public void An_idle_reminder_does_not_count_as_needing_you()
	{
		var tracker = new ActivityTracker();
		tracker.Apply(E("Stop"), T0);
		tracker.Apply(E("Notification", idle: true), T0.AddSeconds(60));
		Assert.That(tracker.Snapshot(T0).Current!.Status, Is.EqualTo(ActivityStatus.Idle));
	}

	[Test]
	public void The_waiting_session_is_shown_before_a_busier_one()
	{
		var tracker = new ActivityTracker();
		tracker.Apply(E("Notification", session: "waiting"), T0);
		tracker.Apply(E("PreToolUse", session: "busy", tool: "Read"), T0.AddSeconds(10));
		Assert.That(tracker.Snapshot(T0).Current!.Id, Is.EqualTo("waiting"));
	}

	[Test]
	public void Slots_keep_their_session_in_start_order()
	{
		var tracker = new ActivityTracker();
		tracker.Apply(E("SessionStart", session: "first"), T0);
		tracker.Apply(E("SessionStart", session: "second"), T0.AddSeconds(1));
		tracker.Apply(E("UserPromptSubmit", session: "first"), T0.AddSeconds(2));
		var snapshot = tracker.Snapshot(T0);
		Assert.That(snapshot.Slot(1)!.Id, Is.EqualTo("first"));
		Assert.That(snapshot.Slot(2)!.Id, Is.EqualTo("second"));
		Assert.That(snapshot.Slot(3), Is.Null);
	}

	[Test]
	public void Session_end_and_silence_remove_a_session()
	{
		var tracker = new ActivityTracker();
		tracker.Apply(E("SessionStart", session: "ended"), T0);
		tracker.Apply(E("SessionEnd", session: "ended"), T0.AddSeconds(1));
		tracker.Apply(E("SessionStart", session: "silent"), T0);
		Assert.That(tracker.Snapshot(T0.Add(ActivityTracker.StaleAfter).AddMinutes(1)).Sessions, Is.Empty);
	}

	[Test]
	public void Changed_fires_on_a_new_status_but_not_on_a_repeat()
	{
		var tracker = new ActivityTracker();
		var changes = 0;
		tracker.Changed += (_, _) => changes++;
		tracker.Apply(E("UserPromptSubmit"), T0);
		tracker.Apply(E("UserPromptSubmit"), T0.AddSeconds(1));
		Assert.That(changes, Is.EqualTo(1));
	}
}

[TestFixture]
public sealed class VariableTests
{
	private static readonly DateTimeOffset T0 = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

	[Test]
	public void Reads_counts_status_and_slots()
	{
		var tracker = new ActivityTracker();
		tracker.Apply(new HookEvent("a", "PreToolUse", "/src/app", "Edit", "x.cs", false), T0);
		tracker.Apply(new HookEvent("b", "Notification", "/src/api", null, null, false), T0.AddSeconds(1));
		var snapshot = tracker.Snapshot(T0);
		var now = T0.AddMinutes(3);

		Assert.That(ActivityIntegration.Read("sessions", snapshot, now).ToString(), Does.Contain("2"));
		Assert.That(ActivityIntegration.Read("waiting", snapshot, now).ToString(), Does.Contain("1"));
		Assert.That(ActivityIntegration.Read("status", snapshot, now).ToString(), Does.Contain("waiting"));
		Assert.That(ActivityIntegration.Read("project", snapshot, now).ToString(), Does.Contain("api"));
		Assert.That(ActivityIntegration.Read("s1_tool", snapshot, now).ToString(), Does.Contain("Edit · x.cs"));
		Assert.That(ActivityIntegration.Read("s1_color", snapshot, now).ToString(), Does.Contain(ActivityIntegration.Green));
		Assert.That(ActivityIntegration.Read("s1_since", snapshot, now).ToString(), Does.Contain("3m"));
		Assert.That(ActivityIntegration.Read("s3_status", snapshot, now).ToString(), Does.Contain("none"));
	}

	[Test]
	public void Hooks_status_shows_whether_any_event_arrived()
	{
		Assert.That(ActivityIntegration.Read("hooks", ActivitySnapshot.Empty, T0).ToString(), Does.Contain("no_events"));
		Assert.That(ActivityIntegration.Read("hooks", ActivitySnapshot.Empty, T0, hooksInstalled: false).ToString(), Does.Contain("not_installed"));
		var tracker = new ActivityTracker();
		tracker.Apply(new HookEvent("a", "SessionStart", "/src/app", null, null, false), T0);
		// Hooks in a project's settings still work: an event that arrives counts as connected.
		Assert.That(ActivityIntegration.Read("hooks", tracker.Snapshot(T0), T0, hooksInstalled: false).ToString(), Does.Contain("connected"));
	}

	[Test]
	public void Finds_the_plugin_hook_among_other_hooks()
	{
		const string script = "/Users/me/.claude/macrodeck/hook.sh";
		using var ours = JsonDocument.Parse(HookFiles.HookConfig(script));
		Assert.That(HookSetup.Contains(ours.RootElement, script), Is.True);

		using var others = JsonDocument.Parse("""{"hooks":{"Stop":[{"hooks":[{"type":"command","command":"/usr/local/bin/notify"}]}]},"model":"x"}""");
		Assert.That(HookSetup.Contains(others.RootElement, script), Is.False);

		using var empty = JsonDocument.Parse("""{"hooks":{"Stop":"oops"},"permissions":{}}""");
		Assert.That(HookSetup.Contains(empty.RootElement, script), Is.False);
	}

	[Test]
	public void Reads_the_settings_file_and_handles_a_missing_or_broken_one()
	{
		var dir = Directory.CreateTempSubdirectory("claude-activity-setup").FullName;
		try
		{
			var settings = Path.Combine(dir, "settings.json");
			const string script = "/x/hook.sh";
			Assert.That(new HookSetup(settings, script).IsInstalled(T0), Is.False);
			File.WriteAllText(settings, "{ not json");
			Assert.That(new HookSetup(settings, script).IsInstalled(T0), Is.False);
			File.WriteAllText(settings, HookFiles.HookConfig(script));
			Assert.That(new HookSetup(settings, script).IsInstalled(T0), Is.True);
		}
		finally { Directory.Delete(dir, recursive: true); }
	}

	[Test]
	public void Widgets_ask_for_setup_only_without_hooks_and_events()
	{
		var tracker = new ActivityTracker();
		Assert.That(ActivityWidgetModel.Build(tracker.Snapshot(T0), T0, null, null, hooksInstalled: false).SetupNeeded, Is.True);
		Assert.That(ActivityWidgetModel.Build(tracker.Snapshot(T0), T0, null, null, hooksInstalled: true).SetupNeeded, Is.False);
		tracker.Apply(new HookEvent("a", "SessionStart", "/src/app", null, null, false), T0);
		Assert.That(ActivityWidgetModel.Build(tracker.Snapshot(T0), T0, null, null, hooksInstalled: false).SetupNeeded, Is.False);
	}

	[Test]
	public void Elapsed_time_reads_naturally()
	{
		Assert.That(ActivityTracker.Elapsed(TimeSpan.FromSeconds(20)), Is.EqualTo("<1m"));
		Assert.That(ActivityTracker.Elapsed(TimeSpan.FromMinutes(7)), Is.EqualTo("7m"));
		Assert.That(ActivityTracker.Elapsed(TimeSpan.FromMinutes(75)), Is.EqualTo("1h 15m"));
	}
}

[TestFixture]
public sealed class HookEndpointTests
{
	private static DefaultHttpContext Request(string body, string? token)
	{
		var http = new DefaultHttpContext();
		http.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
		if (token is not null) http.Request.Headers[HookEndpoint.TokenHeader] = token;
		return http;
	}

	private const string StopEvent = """{"session_id":"a","hook_event_name":"Stop","cwd":"/src/app"}""";

	[Test]
	public async Task Without_the_token_nothing_is_recorded()
	{
		var tracker = new ActivityTracker();
		var result = await HookEndpoint.HandleAsync(Request(StopEvent, "wrong"), tracker, new HookToken());
		Assert.That(result, Is.InstanceOf<Microsoft.AspNetCore.Http.HttpResults.StatusCodeHttpResult>());
		Assert.That(tracker.Snapshot(DateTimeOffset.UtcNow).Sessions, Is.Empty);
	}

	[Test]
	public async Task With_the_token_the_event_is_recorded()
	{
		var tracker = new ActivityTracker();
		var token = new HookToken();
		var result = await HookEndpoint.HandleAsync(Request(StopEvent, token.Value), tracker, token);
		Assert.That(result, Is.InstanceOf<Microsoft.AspNetCore.Http.HttpResults.NoContent>());
		Assert.That(tracker.Snapshot(DateTimeOffset.UtcNow).Sessions, Has.Count.EqualTo(1));
	}

	[Test]
	public async Task Malformed_json_is_a_bad_request()
	{
		var token = new HookToken();
		var result = await HookEndpoint.HandleAsync(Request("{not json", token.Value), new ActivityTracker(), token);
		Assert.That(result, Is.InstanceOf<Microsoft.AspNetCore.Http.HttpResults.BadRequest>());
	}
}

[TestFixture]
public sealed class HookFilesTests
{
	private string _directory = "";

	[SetUp]
	public void CreateDirectory() => _directory = Path.Combine(Path.GetTempPath(), "claude-activity-" + Guid.NewGuid().ToString("N"));

	[TearDown]
	public void RemoveDirectory()
	{
		if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
	}

	[Test]
	public void Writes_the_script_endpoint_and_a_valid_hook_config()
	{
		var files = new HookFiles(_directory);
		files.WriteEndpoint(new Uri("http://127.0.0.1:51234/claude-activity/event"), "abc");

		Assert.That(File.ReadAllText(Path.Combine(_directory, HookFiles.EndpointName)).Trim(), Is.EqualTo("http://127.0.0.1:51234/claude-activity/event"));
		Assert.That(File.ReadAllText(Path.Combine(_directory, HookFiles.HeaderName)).Trim(), Is.EqualTo($"{HookEndpoint.TokenHeader}: abc"));
		using var config = JsonDocument.Parse(File.ReadAllText(Path.Combine(_directory, HookFiles.ConfigName)));
		Assert.That(config.RootElement.GetProperty("hooks").EnumerateObject().Count(), Is.EqualTo(HookFiles.HookEvents.Length));

		if (!OperatingSystem.IsWindows())
		{
			Assert.That(File.GetUnixFileMode(files.ScriptPath) & UnixFileMode.UserExecute, Is.EqualTo(UnixFileMode.UserExecute));
			Assert.That(File.GetUnixFileMode(Path.Combine(_directory, HookFiles.HeaderName)) & (UnixFileMode.GroupRead | UnixFileMode.OtherRead), Is.EqualTo(UnixFileMode.None));
		}
	}

	[Test]
	public void Install_and_remove_scripts_merge_and_unmerge_the_hooks()
	{
		if (!OperatingSystem.IsMacOS()) Assert.Ignore("osascript is macOS only");
		var home = _directory;
		var files = new HookFiles(Path.Combine(home, ".claude", "macrodeck"));
		files.WriteEndpoint(new Uri("http://127.0.0.1:51234/claude-activity/event"), "abc");
		var target = Path.Combine(home, ".claude", "settings.json");
		const string original = """{"model":"x","hooks":{"PreToolUse":[{"matcher":"Bash","hooks":[{"type":"command","command":"other.sh"}]}]}}""";
		File.WriteAllText(target, original);

		string Run(string script)
		{
			var psi = new System.Diagnostics.ProcessStartInfo("/bin/sh") { RedirectStandardOutput = true, UseShellExecute = false };
			psi.ArgumentList.Add(Path.Combine(files.Directory, script));
			psi.Environment["HOME"] = home;
			psi.Environment.Remove("CODEX_HOME");
			using var process = System.Diagnostics.Process.Start(psi)!;
			var output = process.StandardOutput.ReadToEnd();
			process.WaitForExit();
			Assert.That(process.ExitCode, Is.Zero, output);
			return output;
		}

		Assert.That(Run(HookFiles.InstallName), Does.Contain("Added hooks"));
		var merged = File.ReadAllText(target);
		Assert.That(merged, Does.Contain(files.ScriptPath).And.Contain("other.sh").And.Contain("\"model\""));
		Assert.That(Run(HookFiles.InstallName), Does.Contain("already there"));
		Assert.That(File.ReadAllText(target), Is.EqualTo(merged));
		Assert.That(File.Exists(target + ".bak-macrodeck"), Is.True);

		Assert.That(Run(HookFiles.RemoveName), Does.Contain("Removed hooks"));
		using var after = JsonDocument.Parse(File.ReadAllText(target));
		using var before = JsonDocument.Parse(original);
		Assert.That(JsonNodeEquals(after.RootElement, before.RootElement), Is.True, File.ReadAllText(target));
	}

	private static bool JsonNodeEquals(JsonElement a, JsonElement b)
		=> System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(a.GetRawText()), System.Text.Json.Nodes.JsonNode.Parse(b.GetRawText()));

	[Test]
	public void Deleting_the_endpoint_keeps_the_script()
	{
		var files = new HookFiles(_directory);
		files.WriteEndpoint(new Uri("http://127.0.0.1:51234/claude-activity/event"), "abc");
		files.DeleteEndpoint();
		Assert.That(File.Exists(Path.Combine(_directory, HookFiles.EndpointName)), Is.False);
		Assert.That(File.Exists(files.ScriptPath), Is.True);
	}
}

[TestFixture]
public sealed class PluginTests
{
	[Test]
	public async Task The_plugin_builds_and_initializes()
	{
		await using var harness = PluginTestHarness.Create(builder =>
		{
			builder.Services.AddClaudeActivity();
			builder.UseLocalization(Strings.LocalizationCatalog).RegisterIntegration<ActivityIntegration>();
		});
		Assert.DoesNotThrowAsync(harness.InitializeIntegrationsAsync);
	}

	[Test]
	public void Every_string_resolves_in_english()
	{
		Assert.That(Strings.LocalizationCatalog.Scope, Is.EqualTo("plugin:io.tokiolabs.claude-activity"));
		foreach (var key in Strings.LocalizationCatalog.KeysOf("en"))
		{
			Assert.That(Strings.LocalizationCatalog.TryGetTemplate("en", key, out var text), Is.True);
			Assert.That(text, Is.Not.Empty);
		}
	}
}

[TestFixture]
public sealed class BuddyTests
{
	[Test]
	public void Each_status_has_its_animation()
	{
		Assert.That(BuddyArt.NameFor(ActivityStatus.Working), Is.EqualTo("working"));
		Assert.That(BuddyArt.NameFor(ActivityStatus.Tool), Is.EqualTo("tool"));
		Assert.That(BuddyArt.NameFor(ActivityStatus.Waiting), Is.EqualTo("waiting"));
		Assert.That(BuddyArt.NameFor(ActivityStatus.Idle), Is.EqualTo("idle"));
		Assert.That(BuddyArt.NameFor(null), Is.EqualTo("none"));
		Assert.That(BuddyArt.Names, Has.Length.EqualTo(7));
		Assert.That(BuddyArt.Names, Does.Contain(BuddyArt.Clear).And.Contain(BuddyArt.Stop));
	}

	[Test]
	public async Task Every_animation_is_embedded_and_fits_the_resource_limit()
	{
		foreach (var name in BuddyArt.Names)
		{
			var bytes = await BuddyArt.ReadAsync(name, CancellationToken.None);
			Assert.That(bytes, Has.Length.LessThan(2 * 1024 * 1024), name);
			Assert.That(Encoding.ASCII.GetString(bytes, 0, 6), Is.EqualTo("GIF89a"), name);
		}
	}

	[Test]
	public void Without_registered_art_the_model_has_no_picture()
	{
		var tracker = new ActivityTracker();
		var now = DateTimeOffset.UtcNow;
		var model = ActivityWidgetModel.Build(tracker.Snapshot(now), now, null, null, new BuddyArt());
		Assert.That(model.Buddy, Is.Null);
	}
}
