using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClaudeActivity.Activity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

namespace ClaudeActivity.Hooks;

/// <summary>A random token for this run. Other local programs can reach the plugin's loopback port
/// too; the token keeps them from posting made-up activity.</summary>
internal sealed class HookToken
{
	public string Value { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

	public bool Matches(string? candidate) =>
		candidate is not null
		&& CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(candidate), Encoding.UTF8.GetBytes(Value));
}

internal static class HookEndpoint
{
	public const string Route = "/claude-activity/event";
	public const string TokenHeader = "X-Claude-Activity-Token";

	public static IServiceCollection AddClaudeActivity(this IServiceCollection services)
	{
		services.AddSingleton<ActivityTracker>();
		services.AddSingleton<HookToken>();
		services.AddSingleton(_ => HookSetup.ForCurrentUser());
		return services;
	}

	public static IEndpointRouteBuilder MapClaudeActivityHooks(this IEndpointRouteBuilder endpoints)
	{
		endpoints.MapPost(Route, (HttpContext http, ActivityTracker tracker, HookToken token) => HandleAsync(http, tracker, token));
		return endpoints;
	}

	internal static async Task<IResult> HandleAsync(HttpContext http, ActivityTracker tracker, HookToken token)
	{
		if (!token.Matches(http.Request.Headers[TokenHeader].ToString())) return Results.StatusCode(StatusCodes.Status403Forbidden);

		HookEvent? hookEvent;
		try
		{
			using var document = await JsonDocument.ParseAsync(http.Request.Body, cancellationToken: http.RequestAborted);
			hookEvent = HookEvent.Parse(document.RootElement);
		}
		catch (JsonException)
		{
			return Results.BadRequest();
		}

		if (hookEvent is null) return Results.BadRequest();
		tracker.Apply(hookEvent, DateTimeOffset.UtcNow);
		return Results.NoContent();
	}
}

/// <summary>Once the plugin's listener is up, writes where the hook should post. The port is chosen by
/// the Macro Deck supervisor and changes with every start.</summary>
internal sealed class HookEndpointPublisher(
	IServer server,
	IHostApplicationLifetime lifetime,
	HookToken token,
	ILogger logger) : IHostedService
{
	private readonly ILogger _logger = logger.ForContext<HookEndpointPublisher>();
	private readonly HookFiles _files = HookFiles.ForCurrentUser();
	private CancellationTokenRegistration _started;

	public Task StartAsync(CancellationToken cancellationToken)
	{
		_started = lifetime.ApplicationStarted.Register(Publish);
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken cancellationToken)
	{
		_started.Dispose();
		try { _files.DeleteEndpoint(); }
		catch (IOException ex) { _logger.Warning(ex, "Could not remove the hook endpoint file."); }
		return Task.CompletedTask;
	}

	private void Publish()
	{
		var address = server.Features.Get<IServerAddressesFeature>()?.Addresses
			.Select(a => Uri.TryCreate(a, UriKind.Absolute, out var uri) ? uri : null)
			.FirstOrDefault(uri => uri is not null && uri.IsLoopback && uri.Port > 0);
		if (address is null)
		{
			_logger.Warning("No loopback listener address found; Claude Code hooks cannot reach the plugin.");
			return;
		}

		var endpoint = new Uri(address, HookEndpoint.Route);
		try
		{
			_files.WriteEndpoint(endpoint, token.Value);
			_logger.Information("Claude Code hooks post to {Endpoint}. Hook script: {Script}", endpoint, _files.ScriptPath);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			_logger.Error(ex, "Could not write the hook files to {Directory}.", _files.Directory);
		}
	}
}
