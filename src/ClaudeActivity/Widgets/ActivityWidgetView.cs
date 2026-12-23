using ClaudeActivity.Activity;
using MacroDeck.Localization;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Resources;
using MacroDeck.Ui.Runtime;

namespace ClaudeActivity.Widgets;

/// <summary>
/// Draws the widgets with Macro Deck's UI components. Every value is bound to the state, so a new
/// snapshot only patches text and colours.
/// </summary>
internal static class ActivityWidgetView
{
	private const double BreathingRoomPx = 8;
	private const string OnRed = "#ffffff";

	// The tree declares no press event: one would claim the gesture, and the host would then skip the
	// widget's own flows.
	public static UiElement Build(string localId, UiState<ActivityWidgetModel> state, int cornerRadius) =>
		localId switch
		{
			ActivityWidgetTypes.NeedsYouId => NeedsYou(state, cornerRadius),
			ActivityWidgetTypes.BuddyId => Buddy(state, cornerRadius),
			ActivityWidgetTypes.NeedsYouBuddyId => NeedsYouBuddy(state, cornerRadius),
			_ => Session(state, cornerRadius),
		};

	private static UiSize SafeArea(int cornerRadius)
	{
		var inset = Math.Max(BreathingRoomPx, (1 - (1 / Math.Sqrt(2))) * Math.Max(0, cornerRadius));
		return UiSize.Of(UiLength.Capped(inset / UiLength.Cell, inset));
	}

	private static UiStack Session(UiState<ActivityWidgetModel> s, int cornerRadius) => new()
	{
		Key = "claude-session",
		Direction = UiComponentDirections.Vertical,
		Align = UiComponentAlignments.Center,
		Justify = UiComponentJustify.Center,
		Fill = true,
		Padding = SafeArea(cornerRadius),
		Background = UiValue.Optional(() => Colour(s.Value.BackgroundColor)),
		Gap = 0.03,
		Children =
		[
			Text("project", UiText.From(() => s.Value.Project ?? "Claude"), 0.115, UiComponentTextRoles.Secondary,
				UserText(s, UiComponentTextRoles.Secondary), UiComponentTextWeights.Medium),
			Text("status", UiText.FromLocalized(() => s.Value.SetupNeeded ? Strings.Setup.Title() : StatusWord(s.Value.Status)), 0.17, UiComponentTextRoles.Primary,
				UiValue.From(() => s.Value.SetupNeeded ? ActivityIntegration.Amber : s.Value.StatusColor), UiComponentTextWeights.SemiBold),
			Text("tool", UiText.Optional(() => s.Value.SetupNeeded ? UiText.Of(Strings.Setup.Hint()) : UiText.Of(s.Value.ToolText ?? "")), 0.095, UiComponentTextRoles.Secondary,
				UserText(s, UiComponentTextRoles.Secondary)),
			Text("since", UiText.From(() => s.Value.Since ?? ""), 0.085, UiComponentTextRoles.Muted,
				UserText(s, UiComponentTextRoles.Muted)),
		],
	};

	// The buddy's whole body sits above a one-line caption. Until the animations are registered (or if
	// they could not be), the caption shows the status word instead.
	private static UiStack Buddy(UiState<ActivityWidgetModel> s, int cornerRadius) => BuddyStack(
		"claude-buddy", cornerRadius,
		UiValue.Optional(() => Colour(s.Value.BackgroundColor)),
		() => s.Value.Buddy,
		UiText.Optional(() => s.Value.SetupNeeded
			? UiText.FromLocalized(() => Strings.Setup.Hint())
			: s.Value.Buddy is null
			? UiText.FromLocalized(() => StatusWord(s.Value.Status))
			: UiText.Of(s.Value.Project ?? "Claude")),
		UiValue.Optional(() => s.Value.SetupNeeded
			? UiValue.Of(ActivityIntegration.Amber)
			: s.Value.Buddy is null
			? UiValue.Of(s.Value.StatusColor)
			: Colour(Tint(s.Value.TextColor, UiComponentTextRoles.Secondary))));

	// Waits at a stop sign on red while a session waits for you, walks in the sun under "All clear" otherwise.
	private static UiStack NeedsYouBuddy(UiState<ActivityWidgetModel> s, int cornerRadius) => BuddyStack(
		"claude-needs-you-buddy", cornerRadius,
		UiValue.Optional(() => s.Value.NeedsYou ? UiValue.Of(ActivityIntegration.Red) : Colour(s.Value.BackgroundColor)),
		() => s.Value.NeedsYouBuddy,
		UiText.Optional(() => s.Value.NeedsYou
			? s.Value.NeedsYouBuddy is not null && s.Value.WaitingProject is { } project
				? UiText.Of(s.Value.WaitingCount > 1
					? project + " " + Strings.Widgets.NeedsYou.More((s.Value.WaitingCount - 1).ToString(System.Globalization.CultureInfo.InvariantCulture))
					: project)
				: UiText.FromLocalized(() => Strings.Widgets.NeedsYou.Waiting())
			: s.Value.SetupNeeded
			? UiText.FromLocalized(() => Strings.Setup.Hint())
			: UiText.FromLocalized(() => Strings.Widgets.NeedsYou.Clear())),
		UiValue.Optional(() => Colour(s.Value.NeedsYou ? OnRed : s.Value.SetupNeeded ? ActivityIntegration.Amber : s.Value.TextColor ?? ActivityIntegration.Grey)));

	private static UiStack BuddyStack(string key, int cornerRadius, UiValue<string> background, Func<UiResource?> art,
		UiText caption, UiValue<string> captionColour) => new()
	{
		Key = key,
		Direction = UiComponentDirections.Vertical,
		Align = UiComponentAlignments.Center,
		Justify = UiComponentJustify.Center,
		Fill = true,
		Padding = SafeArea(cornerRadius),
		Background = background,
		Gap = 0.02,
		Children =
		[
			new UiImage
			{
				Key = "buddy",
				Source = UiValue.Optional(() => art() is { } resource ? UiValue.Of(resource) : UiValue.None<UiResource>()),
				Transition = UiComponentImageTransitions.Crossfade,
				Size = UiSize.FromBasis(0.62),
			},
			Text("caption", caption, 0.11, UiComponentTextRoles.Secondary, captionColour, UiComponentTextWeights.Medium),
		],
	};

	private static UiStack NeedsYou(UiState<ActivityWidgetModel> s, int cornerRadius) => new()
	{
		Key = "claude-needs-you",
		Direction = UiComponentDirections.Vertical,
		Align = UiComponentAlignments.Center,
		Justify = UiComponentJustify.Center,
		Fill = true,
		Padding = SafeArea(cornerRadius),
		Background = UiValue.Optional(() => s.Value.NeedsYou ? UiValue.Of(ActivityIntegration.Red) : Colour(s.Value.BackgroundColor)),
		Gap = 0.03,
		Children =
		[
			Text("headline", UiText.FromLocalized(() => s.Value.NeedsYou ? Strings.Widgets.NeedsYou.Waiting()
					: s.Value.SetupNeeded ? Strings.Setup.Title() : Strings.Widgets.NeedsYou.Clear()),
				0.15, UiComponentTextRoles.Primary,
				UiValue.Optional(() => Colour(s.Value.NeedsYou ? OnRed : s.Value.SetupNeeded ? ActivityIntegration.Amber : s.Value.TextColor ?? ActivityIntegration.Grey)),
				UiComponentTextWeights.SemiBold),
			Text("project", UiText.Optional(() => s.Value.NeedsYou ? UiText.Of(s.Value.WaitingProject ?? "")
					: s.Value.SetupNeeded ? UiText.Of(Strings.Setup.Hint()) : UiText.Of("")), 0.105, UiComponentTextRoles.Secondary,
				OnRedOr(s, UiComponentTextRoles.Secondary), UiComponentTextWeights.Medium),
			Text("more", UiText.Optional(() => s.Value.WaitingCount > 1
					? UiText.Of(Strings.Widgets.NeedsYou.More((s.Value.WaitingCount - 1).ToString(System.Globalization.CultureInfo.InvariantCulture)))
					: UiText.None()),
				0.085, UiComponentTextRoles.Secondary, OnRedOr(s, UiComponentTextRoles.Secondary)),
		],
	};

	private static LocalizedString StatusWord(ActivityStatus? status) => status switch
	{
		ActivityStatus.Working => Strings.Status.Working(),
		ActivityStatus.Tool => Strings.Status.Tool(),
		ActivityStatus.Waiting => Strings.Status.Waiting(),
		ActivityStatus.Idle => Strings.Status.Idle(),
		_ => Strings.Status.None(),
	};

	private static UiValue<string> Colour(string? colour) => colour is { } c ? UiValue.Of(c) : UiValue.None<string>();

	private static UiValue<string> UserText(UiState<ActivityWidgetModel> s, string role) =>
		UiValue.Optional(() => Colour(Tint(s.Value.TextColor, role)));

	private static UiValue<string> OnRedOr(UiState<ActivityWidgetModel> s, string role) =>
		UiValue.Optional(() => Colour(Tint(s.Value.NeedsYou ? OnRed : s.Value.TextColor, role)));

	// Secondary and muted text use the chosen colour with less opacity, like the deck's own widgets.
	private static string? Tint(string? colour, string role) =>
		colour is null || role == UiComponentTextRoles.Primary || colour.Length != 7
			? colour
			: colour + (role == UiComponentTextRoles.Secondary ? "CC" : "99");

	private static UiTextRun Text(string key, UiText text, double size, string role, UiValue<string> color, string? weight = null) => new()
	{
		Key = key,
		Text = text,
		Size = UiSize.FromBasis(size, 0.9),
		MinSize = UiSize.FromBasis(size * 0.55),
		Role = role,
		Color = color,
		Weight = weight ?? UiComponentTextWeights.Regular,
		Align = UiComponentAlignments.Center,
		MaxLines = 1,
		Wrap = false,
	};
}
