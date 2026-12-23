using ClaudeActivity.Activity;
using MacroDeck.Ui.Model.Resources;

namespace ClaudeActivity.Widgets;

/// <summary>What a widget shows, built from one snapshot. Immutable so the UI can diff it.</summary>
internal sealed record ActivityWidgetModel(
	ActivityStatus? Status,
	string? Project,
	string? ToolText,
	string? Since,
	int WaitingCount,
	string? WaitingProject,
	string? BackgroundColor,
	string? TextColor,
	UiResource? Buddy = null,
	UiResource? NeedsYouBuddy = null,
	bool SetupNeeded = false)
{
	public string StatusColor => ActivityIntegration.StatusColor(Status);

	public bool NeedsYou => WaitingCount > 0;

	/// <param name="hooksInstalled">Whether ~/.claude/settings.json runs this plugin's hook. With no event yet
	/// and no hook there, the widgets ask you to set the hooks up.</param>
	public static ActivityWidgetModel Build(ActivitySnapshot snapshot, DateTimeOffset now, string? background, string? text, BuddyArt? buddy = null,
		bool hooksInstalled = true)
	{
		var current = snapshot.Current;
		var oldestWaiting = snapshot.Sessions
			.Where(s => s.Status == ActivityStatus.Waiting)
			.OrderBy(s => s.StatusSince)
			.FirstOrDefault();
		return new ActivityWidgetModel(
			current?.Status,
			current?.Project,
			current?.ToolText,
			current is null ? null : ActivityTracker.Elapsed(now - current.StatusSince),
			snapshot.WaitingCount,
			oldestWaiting?.Project,
			background,
			text,
			buddy?.For(current?.Status),
			buddy?.Named(snapshot.WaitingCount > 0 ? BuddyArt.Stop : BuddyArt.Clear),
			snapshot.LastEventAt is null && !hooksInstalled);
	}
}
