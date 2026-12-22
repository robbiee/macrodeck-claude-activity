using ClaudeActivity;
using ClaudeActivity.Hooks;
using MacroDeck.Plugin.Hosting;
using MacroDeck.Plugin.Serilog;
using Microsoft.Extensions.DependencyInjection;

// Identity, description and icon come from manifest.json at the content root.
var builder = MacroDeckPlugin.CreatePlugin(args)
	.UseMacroDeckLogging()
	.UseLocalization(Strings.LocalizationCatalog)
	.RegisterIntegration<ActivityIntegration>();
builder.Services.AddClaudeActivity();
builder.Services.AddHostedService<HookEndpointPublisher>();

var plugin = builder.Build();

// Claude Code's hooks post here, on the plugin's own loopback listener.
plugin.WebApplication.MapClaudeActivityHooks();

await plugin.RunAsync();
