using MacroDeck.Sdk.Widgets;

namespace ClaudeActivity.Widgets;

/// <summary>The ready-made widgets this plugin adds to Macro Deck's Select Widget Type list.</summary>
internal static class ActivityWidgetTypes
{
	public const string SessionId = "session";
	public const string BuddyId = "buddy";
	public const string NeedsYouId = "needs-you";
	public const string NeedsYouBuddyId = "needs-you-buddy";

	public static bool Matches(string widgetTypeAttribute, string localId) =>
		string.Equals(widgetTypeAttribute, localId, StringComparison.Ordinal)
		|| widgetTypeAttribute.EndsWith("::" + localId, StringComparison.Ordinal);

	public static IReadOnlyList<WidgetTypeDescriptor> All =>
	[
		new(SessionId, Strings.Widgets.Session.Name(), Strings.Widgets.Session.Description(),
			DefaultData: "{}", DataSchema: Schema, HasConfiguration: false)
		{
			SupportsFlows = true,
			AppearanceProperties = [WidgetAppearanceProperty.BackgroundColor, WidgetAppearanceProperty.LabelColor],
		},
		new(BuddyId, Strings.Widgets.Buddy.Name(), Strings.Widgets.Buddy.Description(),
			DefaultData: "{}", DataSchema: Schema, HasConfiguration: false)
		{
			SupportsFlows = true,
			AppearanceProperties = [WidgetAppearanceProperty.BackgroundColor, WidgetAppearanceProperty.LabelColor],
		},
		new(NeedsYouId, Strings.Widgets.NeedsYou.Name(), Strings.Widgets.NeedsYou.Description(),
			DefaultData: "{}", DataSchema: Schema, HasConfiguration: false)
		{
			SupportsFlows = true,
			AppearanceProperties = [WidgetAppearanceProperty.BackgroundColor, WidgetAppearanceProperty.LabelColor],
		},
		new(NeedsYouBuddyId, Strings.Widgets.NeedsYouBuddy.Name(), Strings.Widgets.NeedsYouBuddy.Description(),
			DefaultData: "{}", DataSchema: Schema, HasConfiguration: false)
		{
			SupportsFlows = true,
			AppearanceProperties = [WidgetAppearanceProperty.BackgroundColor, WidgetAppearanceProperty.LabelColor],
		},
	];

	private const string Schema = """
		{
		  "$schema": "https://json-schema.org/draft/2020-12/schema",
		  "type": "object",
		  "properties": {
		    "backgroundColor": { "type": "string", "description": "The widget's background, #rrggbb or transparent. Absent means the deck's own tile face." },
		    "labelColor": { "type": "string", "description": "The text colour, #rrggbb. Absent means the theme's text colours." },
		    "flows": { "type": "array", "description": "The actions a press runs, edited in the widget's action list." },
		    "border": { "type": "object", "properties": { "style": { "type": "string" }, "color": { "type": "string" } } }
		  }
		}
		""";
}
