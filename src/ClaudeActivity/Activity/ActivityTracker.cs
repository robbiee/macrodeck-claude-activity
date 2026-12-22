namespace ClaudeActivity.Activity;

internal enum ActivityStatus
{
	Idle,
	Working,
	Tool,
	Waiting,
}

internal sealed record SessionState(
	string Id,
	string Project,
	ActivityStatus Status,
	string? Tool,
	string? Target,
	DateTimeOffset StatusSince,
	DateTimeOffset LastEventAt,
	DateTimeOffset StartedAt)
{
	public string? ToolText => Tool is null ? null : Target is null ? Tool : $"{Tool} · {Target}";
}

internal sealed record ActivitySnapshot(IReadOnlyList<SessionState> Sessions, DateTimeOffset? LastEventAt)
{
	public static readonly ActivitySnapshot Empty = new([], null);

	public int WaitingCount => Sessions.Count(s => s.Status == ActivityStatus.Waiting);

	/// <summary>The session a single tile should show: the one that has waited longest for the user,
	/// else the one that did something most recently.</summary>
	public SessionState? Current =>
		Sessions.Where(s => s.Status == ActivityStatus.Waiting).OrderBy(s => s.StatusSince).FirstOrDefault()
		?? Sessions.OrderByDescending(s => s.LastEventAt).FirstOrDefault();

	/// <summary>Up to four sessions in the order they started, so a slot keeps its session.</summary>
	public SessionState? Slot(int number) => number >= 1 && number <= Sessions.Count ? Sessions[number - 1] : null;
}

/// <summary>Turns Claude Code hook events into a status per session. Called from request threads and
/// read from the host's variable reads and widget timers, so every access takes the lock.</summary>
internal sealed class ActivityTracker
{
	internal static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(30);
	internal static readonly TimeSpan StaleWaitingAfter = TimeSpan.FromHours(4);

	private readonly Lock _gate = new();
	private readonly Dictionary<string, SessionState> _sessions = new(StringComparer.Ordinal);
	private DateTimeOffset? _lastEventAt;

	public event EventHandler? Changed;

	public void Apply(HookEvent hookEvent, DateTimeOffset now)
	{
		bool changed;
		lock (_gate)
		{
			_lastEventAt = now;
			changed = ApplyLocked(hookEvent, now);
		}
		if (changed) Changed?.Invoke(this, EventArgs.Empty);
	}

	public ActivitySnapshot Snapshot(DateTimeOffset now)
	{
		lock (_gate)
		{
			foreach (var stale in _sessions.Values.Where(s => IsStale(s, now)).ToList())
			{
				_sessions.Remove(stale.Id);
			}
			return new ActivitySnapshot(_sessions.Values.OrderBy(s => s.StartedAt).ThenBy(s => s.Id, StringComparer.Ordinal).ToList(), _lastEventAt);
		}
	}

	private static bool IsStale(SessionState session, DateTimeOffset now) =>
		now - session.LastEventAt > (session.Status == ActivityStatus.Waiting ? StaleWaitingAfter : StaleAfter);

	private bool ApplyLocked(HookEvent e, DateTimeOffset now)
	{
		if (e.EventName == "SessionEnd") return _sessions.Remove(e.SessionId);

		_sessions.TryGetValue(e.SessionId, out var existing);
		var current = existing?.Status ?? ActivityStatus.Idle;
		var (status, tool, target) = e.EventName switch
		{
			"SessionStart" or "Stop" => (ActivityStatus.Idle, existing?.Tool, existing?.Target),
			"UserPromptSubmit" => (ActivityStatus.Working, null, null),
			"PreToolUse" => (ActivityStatus.Tool, e.ToolName, e.ToolTarget),
			"PostToolUse" or "PostToolUseFailure" or "PreCompact" => (ActivityStatus.Working, existing?.Tool, existing?.Target),
			"PermissionRequest" => (ActivityStatus.Waiting, e.ToolName ?? existing?.Tool, e.ToolTarget ?? existing?.Target),
			"Notification" when e.IsIdlePrompt => (current == ActivityStatus.Waiting ? ActivityStatus.Waiting : ActivityStatus.Idle, existing?.Tool, existing?.Target),
			"Notification" => (ActivityStatus.Waiting, existing?.Tool, existing?.Target),
			_ => (current, existing?.Tool, existing?.Target),
		};

		var next = new SessionState(
			e.SessionId,
			ProjectName(e.Cwd) ?? existing?.Project ?? "Claude",
			status,
			tool,
			target,
			existing is not null && existing.Status == status ? existing.StatusSince : now,
			now,
			existing?.StartedAt ?? now);
		_sessions[e.SessionId] = next;

		return existing is null
			|| existing.Status != next.Status
			|| existing.Project != next.Project
			|| existing.Tool != next.Tool
			|| existing.Target != next.Target;
	}

	internal static string? ProjectName(string? cwd)
	{
		if (string.IsNullOrWhiteSpace(cwd)) return null;
		var name = Path.GetFileName(cwd.TrimEnd('/', '\\'));
		return string.IsNullOrEmpty(name) ? null : name;
	}

	internal static string Elapsed(TimeSpan t)
	{
		if (t.TotalMinutes < 1) return "<1m";
		if (t.TotalHours < 1) return $"{(int)t.TotalMinutes}m";
		return $"{(int)t.TotalHours}h {t.Minutes}m";
	}
}
