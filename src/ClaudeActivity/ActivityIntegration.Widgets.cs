using System.Text.Json;
using ClaudeActivity.Activity;
using ClaudeActivity.Widgets;
using MacroDeck.Sdk.Ui;
using MacroDeck.Sdk.Widgets;
using MacroDeck.Ui.Config;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;

namespace ClaudeActivity;

/// <summary>Ready-made deck widgets: Claude session and Claude needs you, each as text or as the animated buddy.</summary>
internal sealed partial class ActivityIntegration : IWidgetTypeProvider, IUiProvider
{
	private static readonly TimeSpan WidgetTick = TimeSpan.FromSeconds(15);
	private readonly Dictionary<string, string> _widgetTypeIds = new(StringComparer.Ordinal);

	internal event EventHandler? ActivityChanged;

	string IWidgetTypeProvider.ProviderName => "Claude Activity";

	public IReadOnlyList<WidgetTypeDescriptor> GetWidgetTypes() => ActivityWidgetTypes.All;

	async Task IWidgetTypeProvider.InitializeAsync(IWidgetTypeProviderContext context, CancellationToken cancellationToken)
	{
		foreach (var descriptor in ActivityWidgetTypes.All)
		{
			var registration = await context.RegisterWidgetTypeAsync(descriptor, cancellationToken).ConfigureAwait(false);
			lock (_widgetTypeIds) _widgetTypeIds[descriptor.Id] = registration.WidgetTypeId;
			_logger.Information("Registered widget type {LocalId} as {QualifiedId}.", descriptor.Id, registration.WidgetTypeId);
		}
	}

	public IReadOnlyList<UiSurfaceDeclaration> Surfaces { get; } =
	[
		new() { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared },
		new() { Kind = UiSurfaceKinds.Preview, SessionMode = UiSessionModes.Shared },
	];

	public Task<IUiSession?> CreateSessionAsync(UiSessionRequest request, CancellationToken cancellationToken)
	{
		var surface = request.Surface;
		IUiSession? session = surface.Kind is UiSurfaceKinds.Widget or UiSurfaceKinds.Preview ? CreateWidgetSession(surface) : null;
		return Task.FromResult(session);
	}

	private UiViewSession? CreateWidgetSession(UiSurface surface)
	{
		if (LocalWidgetId(Attribute(surface, UiWidgetSurfaceAttributes.WidgetType) ?? "") is not { } localId) return null;
		var cornerRadius = surface.Attributes.TryGetValue(UiWidgetSurfaceAttributes.CornerRadius, out var r)
			&& r.ValueKind == JsonValueKind.Number && r.TryGetInt32(out var radius) ? radius : 16;

		// The widget picker draws a sample: show a made-up session instead of the real ones.
		if (surface.Attributes.TryGetValue(UiWidgetSurfaceAttributes.Sample, out var sample) && sample.ValueKind == JsonValueKind.True)
		{
			var demo = new UiState<ActivityWidgetModel>(SampleModel(localId is ActivityWidgetTypes.NeedsYouId or ActivityWidgetTypes.NeedsYouBuddyId) with
			{
				Buddy = _buddy.For(ActivityStatus.Tool),
				NeedsYouBuddy = _buddy.Named(BuddyArt.Stop),
			});
			return new UiViewSession(new UiView(surface, ActivityWidgetView.Build(localId, demo, cornerRadius)));
		}

		string? background = null, text = null;
		if (surface.Attributes.TryGetValue(UiWidgetSurfaceAttributes.Data, out var data) && data.ValueKind == JsonValueKind.Object)
		{
			var appearance = UiWidgetAppearance.Read(data);
			background = NonEmpty(appearance.BackgroundColor);
			text = NonEmpty(appearance.LabelColor);
		}

		ActivityWidgetModel Compute()
		{
			var now = DateTimeOffset.UtcNow;
			return ActivityWidgetModel.Build(_tracker.Snapshot(now), now, background, text, _buddy, _setup.IsInstalled(now));
		}

		var state = new UiState<ActivityWidgetModel>(Compute());
		var view = new UiView(surface, ActivityWidgetView.Build(localId, state, cornerRadius));

		void Refresh()
		{
			try { state.Set(Compute()); }
			catch (InvalidOperationException ex) { _logger.Warning(ex, "Widget refresh failed."); }
		}
		void OnActivity(object? sender, EventArgs e) => Refresh();
		ActivityChanged += OnActivity;
		// Elapsed times move without a new event.
		var timer = new Timer(_ => Refresh(), null, WidgetTick, WidgetTick);

		return new UiViewSession(view, onDispose: () =>
		{
			ActivityChanged -= OnActivity;
			timer.Dispose();
		});
	}

	internal static ActivityWidgetModel SampleModel(bool waiting)
	{
		return waiting
			? new ActivityWidgetModel(ActivityStatus.Waiting, "macrodeck-claude-usage", "Bash · npm test", "2m", 2, "macrodeck-claude-usage", null, null)
			: new ActivityWidgetModel(ActivityStatus.Tool, "macrodeck-claude-usage", "Edit · UsageClient.cs", "<1m", 0, null, null, null);
	}

	private string? LocalWidgetId(string widgetTypeAttribute)
	{
		lock (_widgetTypeIds)
		{
			foreach (var (localId, qualifiedId) in _widgetTypeIds)
			{
				if (string.Equals(widgetTypeAttribute, qualifiedId, StringComparison.Ordinal)) return localId;
			}
		}
		foreach (var descriptor in ActivityWidgetTypes.All)
		{
			if (ActivityWidgetTypes.Matches(widgetTypeAttribute, descriptor.Id)) return descriptor.Id;
		}
		return null;
	}

	private static string? Attribute(UiSurface surface, string key) =>
		surface.Attributes.TryGetValue(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

	private static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
