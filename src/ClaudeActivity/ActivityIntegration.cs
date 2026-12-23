using ClaudeActivity.Activity;
using ClaudeActivity.Hooks;
using MacroDeck.Localization;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;
using MacroDeck.Plugin.Hosting.Transport;
using MacroDeck.Sdk.Variables;
using Serilog;

namespace ClaudeActivity;

/// <summary>
/// Publishes what Claude Code is doing as Macro Deck variables, from the hook events the tracker
/// collects. Variables are pushed when the activity changes, at most every half second, and re-read
/// every few seconds so elapsed times keep moving.
/// </summary>
internal sealed partial class ActivityIntegration : IPluginIntegration, IVariableProvider
{
	internal const int SlotCount = 4;
	internal const string Green = "#22c55e", Amber = "#f59e0b", Red = "#ef4444", Grey = "#6b7280";

	private static readonly TimeSpan ReadInterval = TimeSpan.FromSeconds(10);
	private static readonly TimeSpan PushDelay = TimeSpan.FromMilliseconds(500);

	private readonly ILogger _logger;
	private readonly ActivityTracker _tracker;
	private readonly HookSetup _setup;
	private readonly Widgets.BuddyArt _buddy = new();
	private readonly Lock _pushGate = new();
	private IIntegrationContext? _context;
	private bool _pushPending;

	public ActivityIntegration(ILogger logger, ActivityTracker tracker, HookSetup setup)
	{
		_setup = setup;
		_logger = logger.ForContext<ActivityIntegration>();
		_tracker = tracker;
		Variables = BuildVariables();
	}

	public IReadOnlyList<IActionDefinition> Actions { get; } = [];

	public IReadOnlyList<VariableDefinition> Variables { get; }

	public async Task InitializeAsync(IIntegrationContext context)
	{
		_context = context;
		_tracker.Changed -= OnActivityChanged;
		_tracker.Changed += OnActivityChanged;
		await _buddy.RegisterAsync(context.UiResources, _logger, CancellationToken.None).ConfigureAwait(false);
		// Buddy widgets opened before the animations were registered show text until told otherwise.
		ActivityChanged?.Invoke(this, EventArgs.Empty);
	}

	public Task ShutdownAsync()
	{
		_tracker.Changed -= OnActivityChanged;
		_context = null;
		return Task.CompletedTask;
	}

	private void OnActivityChanged(object? sender, EventArgs e)
	{
		ActivityChanged?.Invoke(this, EventArgs.Empty);
		lock (_pushGate)
		{
			if (_pushPending) return;
			_pushPending = true;
		}
		_ = PushAfterDelayAsync();
	}

	// Hook events come in bursts during tool use; one refresh per burst is enough.
	private async Task PushAfterDelayAsync()
	{
		await Task.Delay(PushDelay).ConfigureAwait(false);
		lock (_pushGate) _pushPending = false;
		if (_context is not { } context) return;
		try { await context.Variables.RequestRefreshAsync().ConfigureAwait(false); }
		catch (HostInvocationException ex) { _logger.Debug(ex, "Variable refresh request failed; the host reads on its own schedule."); }
	}

	private static VariableDefinition Define(string id, VariableType type, LocalizedText name, LocalizedText description) =>
		VariableDefinition.Eager("claude_activity_" + id, type, refreshInterval: ReadInterval) with
		{
			Id = id.Replace('_', '-'),
			DisplayName = name,
			Description = description,
		};

	private static List<VariableDefinition> BuildVariables()
	{
		var list = new List<VariableDefinition>
		{
			Define("sessions", VariableType.Numeric, Strings.Variables.Sessions.Name(), Strings.Variables.Sessions.Description()),
			Define("waiting", VariableType.Numeric, Strings.Variables.Waiting.Name(), Strings.Variables.Waiting.Description()),
			Define("hooks", VariableType.Text, Strings.Variables.Hooks.Name(), Strings.Variables.Hooks.Description()),
			Define("status", VariableType.Text, Strings.Variables.Current.Status.Name(), Strings.Variables.Status.Description()),
			Define("project", VariableType.Text, Strings.Variables.Current.Project.Name(), Strings.Variables.Project.Description()),
			Define("tool", VariableType.Text, Strings.Variables.Current.Tool.Name(), Strings.Variables.Tool.Description()),
			Define("since", VariableType.Text, Strings.Variables.Current.Since.Name(), Strings.Variables.Since.Description()),
			Define("color", VariableType.Color, Strings.Variables.Current.Color.Name(), Strings.Variables.Color.Description()),
		};
		for (var slot = 1; slot <= SlotCount; slot++)
		{
			var n = slot.ToString(System.Globalization.CultureInfo.InvariantCulture);
			list.Add(Define($"s{n}_status", VariableType.Text, Strings.Variables.Slot.Status.Name(n), Strings.Variables.Status.Description()));
			list.Add(Define($"s{n}_project", VariableType.Text, Strings.Variables.Slot.Project.Name(n), Strings.Variables.Project.Description()));
			list.Add(Define($"s{n}_tool", VariableType.Text, Strings.Variables.Slot.Tool.Name(n), Strings.Variables.Tool.Description()));
			list.Add(Define($"s{n}_since", VariableType.Text, Strings.Variables.Slot.Since.Name(n), Strings.Variables.Since.Description()));
			list.Add(Define($"s{n}_color", VariableType.Color, Strings.Variables.Slot.Color.Name(n), Strings.Variables.Color.Description()));
		}
		return list;
	}

	public ValueTask<VariableReading> ReadAsync(string localId, CancellationToken cancellationToken = default)
	{
		var now = DateTimeOffset.UtcNow;
		return ValueTask.FromResult(Read(localId.Replace('-', '_'), _tracker.Snapshot(now), now, _setup.IsInstalled(now)));
	}

	internal static VariableReading Read(string id, ActivitySnapshot snapshot, DateTimeOffset now, bool hooksInstalled = true)
	{
		switch (id)
		{
			case "sessions": return VariableReading.Of(snapshot.Sessions.Count);
			case "waiting": return VariableReading.Of(snapshot.WaitingCount);
			case "hooks": return VariableReading.Of(HooksId(snapshot, hooksInstalled));
		}

		SessionState? session;
		string field;
		if (id.Length > 3 && id[0] == 's' && char.IsAsciiDigit(id[1]) && id[2] == '_')
		{
			session = snapshot.Slot(id[1] - '0');
			field = id[3..];
		}
		else
		{
			session = snapshot.Current;
			field = id;
		}

		return field switch
		{
			"status" => VariableReading.Of(StatusId(session?.Status)),
			"color" => VariableReading.Of(StatusColor(session?.Status)),
			"project" => session is null ? VariableReading.Unavailable : VariableReading.Of(session.Project),
			"tool" => session?.ToolText is { } tool ? VariableReading.Of(tool) : VariableReading.Of(""),
			"since" => session is null ? VariableReading.Unavailable : VariableReading.Of(ActivityTracker.Elapsed(now - session.StatusSince)),
			_ => VariableReading.Unavailable,
		};
	}

	// connected: an event arrived since Macro Deck started. no_events: the hook is in settings.json but
	// nothing came yet. not_installed: neither, so the hooks were probably never added.
	internal static string HooksId(ActivitySnapshot snapshot, bool hooksInstalled) =>
		snapshot.LastEventAt is not null ? "connected" : hooksInstalled ? "no_events" : "not_installed";

	internal static string StatusId(ActivityStatus? status) => status switch
	{
		ActivityStatus.Working => "working",
		ActivityStatus.Tool => "tool",
		ActivityStatus.Waiting => "waiting",
		ActivityStatus.Idle => "idle",
		_ => "none",
	};

	internal static string StatusColor(ActivityStatus? status) => status switch
	{
		ActivityStatus.Working or ActivityStatus.Tool => Green,
		ActivityStatus.Waiting => Amber,
		_ => Grey,
	};
}
