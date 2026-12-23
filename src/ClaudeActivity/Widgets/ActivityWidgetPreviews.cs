using ClaudeActivity.Activity;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Previews;
using MacroDeck.Ui.Runtime;

namespace ClaudeActivity.Widgets;

/// <summary>Sample renders for `macrodeck-plugin preview render` (made-up sessions, no hooks).</summary>
internal static class ActivityWidgetPreviews
{
	private const int CornerRadius = 22;

	private static UiElement Of(string id, ActivityWidgetModel model) =>
		ActivityWidgetView.Build(id, new UiState<ActivityWidgetModel>(model), CornerRadius);

	private static ActivityWidgetModel Session(ActivityStatus? status, string? tool, string? since) =>
		new(status, status is null ? null : "macrodeck-claude-usage", tool, since, status == ActivityStatus.Waiting ? 1 : 0,
			status == ActivityStatus.Waiting ? "macrodeck-claude-usage" : null, null, null);

	[UiPreview("Session running a tool", View = nameof(ActivityWidgetView), Profile = UiPreviewProfiles.Widget)]
	public static UiElement Tool() => Of(ActivityWidgetTypes.SessionId, Session(ActivityStatus.Tool, "Edit · UsageClient.cs", "<1m"));

	// The renderer cannot serve the buddy's GIFs, so this shows the caption the buddy falls back to.
	[UiPreview("Buddy without its animations", View = nameof(ActivityWidgetView), Profile = UiPreviewProfiles.Widget)]
	public static UiElement BuddyFallback() => Of(ActivityWidgetTypes.BuddyId, Session(ActivityStatus.Tool, "Edit · UsageClient.cs", "<1m"));

	[UiPreview("Needs you buddy without its animations", View = nameof(ActivityWidgetView), Profile = UiPreviewProfiles.Widget)]
	public static UiElement NeedsYouBuddyFallback() => Of(ActivityWidgetTypes.NeedsYouBuddyId, ActivityIntegration.SampleModel(waiting: true));

	[UiPreview("Session working", View = nameof(ActivityWidgetView), Profile = UiPreviewProfiles.Widget)]
	public static UiElement Working() => Of(ActivityWidgetTypes.SessionId, Session(ActivityStatus.Working, "Read · README.md", "3m"));

	[UiPreview("Session waiting", View = nameof(ActivityWidgetView), Profile = UiPreviewProfiles.Widget)]
	public static UiElement Waiting() => Of(ActivityWidgetTypes.SessionId, Session(ActivityStatus.Waiting, "Bash · npm test", "2m"));

	[UiPreview("Session idle", View = nameof(ActivityWidgetView), Profile = UiPreviewProfiles.Widget)]
	public static UiElement Idle() => Of(ActivityWidgetTypes.SessionId, Session(ActivityStatus.Idle, "Edit · UsageClient.cs", "12m"));

	[UiPreview("No session", View = nameof(ActivityWidgetView), Profile = UiPreviewProfiles.Widget)]
	public static UiElement NoSession() => Of(ActivityWidgetTypes.SessionId, Session(null, null, null));

	[UiPreview("Hooks not set up", View = nameof(ActivityWidgetView), Profile = UiPreviewProfiles.Widget)]
	public static UiElement SetupSession() => Of(ActivityWidgetTypes.SessionId, Session(null, null, null) with { SetupNeeded = true });

	[UiPreview("Needs you, hooks not set up", View = nameof(ActivityWidgetView), Profile = UiPreviewProfiles.Widget)]
	public static UiElement SetupNeedsYou() => Of(ActivityWidgetTypes.NeedsYouId, Session(null, null, null) with { SetupNeeded = true });

	[UiPreview("Buddy, hooks not set up", View = nameof(ActivityWidgetView), Profile = UiPreviewProfiles.Widget)]
	public static UiElement SetupBuddy() => Of(ActivityWidgetTypes.BuddyId, Session(null, null, null) with { SetupNeeded = true });

	[UiPreview("Needs you", View = nameof(ActivityWidgetView), Profile = UiPreviewProfiles.Widget)]
	public static UiElement NeedsYou() => Of(ActivityWidgetTypes.NeedsYouId, ActivityIntegration.SampleModel(waiting: true));

	[UiPreview("All clear", View = nameof(ActivityWidgetView), Profile = UiPreviewProfiles.Widget)]
	public static UiElement AllClear() => Of(ActivityWidgetTypes.NeedsYouId, Session(ActivityStatus.Working, null, null));
}
