using ClaudeActivity.Activity;
using MacroDeck.Plugin.Hosting.Transport;
using MacroDeck.Sdk.Ui;
using MacroDeck.Ui.Model.Resources;
using Serilog;

namespace ClaudeActivity.Widgets;

/// <summary>
/// The buddy's animations, one looping GIF per status, drawn by tools/buddy/make_buddy.py. Macro Deck
/// plays a GIF on the device from its own frame delays, so the plugin only swaps the picture when the
/// status changes. Resources live in the host's memory for one session, so they are registered again on
/// every initialize.
/// </summary>
internal sealed class BuddyArt
{
	internal static readonly string[] Names = ["working", "tool", "waiting", "idle", "none", Clear, Stop];

	/// <summary>The needs-you scenes: walking in the sun, and waiting at a stop sign.</summary>
	internal const string Clear = "clear";
	internal const string Stop = "stop";

	private readonly Lock _gate = new();
	private Dictionary<string, UiResource> _resources = new(StringComparer.Ordinal);

	public static string NameFor(ActivityStatus? status) => status switch
	{
		ActivityStatus.Working => "working",
		ActivityStatus.Tool => "tool",
		ActivityStatus.Waiting => "waiting",
		ActivityStatus.Idle => "idle",
		_ => "none",
	};

	public UiResource? For(ActivityStatus? status) => Named(NameFor(status));

	public UiResource? Named(string name)
	{
		lock (_gate) return _resources.GetValueOrDefault(name);
	}

	/// <summary>The GIF for one animation, embedded in this assembly.</summary>
	internal static async Task<byte[]> ReadAsync(string name, CancellationToken cancellationToken)
	{
		await using var stream = typeof(BuddyArt).Assembly.GetManifestResourceStream("buddy-" + name + ".gif")
			?? throw new IOException($"The buddy animation '{name}' is not embedded.");
		using var copy = new MemoryStream();
		await stream.CopyToAsync(copy, cancellationToken).ConfigureAwait(false);
		return copy.ToArray();
	}

	/// <returns>Whether every animation is registered.</returns>
	public async Task<bool> RegisterAsync(IUiResourceRegistry registry, ILogger logger, CancellationToken cancellationToken)
	{
		var registered = new Dictionary<string, UiResource>(StringComparer.Ordinal);
		foreach (var name in Names)
		{
			try
			{
				var bytes = await ReadAsync(name, cancellationToken).ConfigureAwait(false);
				registered[name] = await registry.RegisterAsync("buddy-" + name, bytes, "image/gif", cancellationToken).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UiResourceException or HostInvocationException)
			{
				logger.Warning(ex, "Could not register the buddy animation {Name}; the buddy widget shows text instead.", name);
			}
		}
		lock (_gate) _resources = registered;
		return registered.Count == Names.Length;
	}
}
