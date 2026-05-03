using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using WindowsA11yMCP.Adapters;
using WindowsA11yMCP.Core;
using WindowsA11yMCP.Tools;

var builder = Host.CreateApplicationBuilder(args);

builder.Logging.AddConsole(consoleLogOptions =>
{
    consoleLogOptions.LogToStandardErrorThreshold = LogLevel.Trace;
});

builder.Services.AddSingleton<UiaEngine>();
builder.Services.AddSingleton<AdapterRegistry>(sp =>
{
    var registry = new AdapterRegistry();
    registry.LoadAll();
    return registry;
});
builder.Services.AddSingleton<AdapterRunner>();
builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

await builder.Build().RunAsync();
