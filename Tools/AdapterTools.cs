using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol.Server;
using WindowsA11yMCP.Adapters;
using WindowsA11yMCP.Core;

namespace WindowsA11yMCP.Tools;

[McpServerToolType]
public sealed class AdapterTools
{
    private readonly AdapterRegistry _registry;
    private readonly AdapterRunner _runner;
    private readonly UiaEngine _engine;

    public AdapterTools(AdapterRegistry registry, AdapterRunner runner, UiaEngine engine)
    {
        _registry = registry;
        _runner = runner;
        _engine = engine;
    }

    [McpServerTool, Description("List available adapters and their tools. Optionally filter by window to see matching adapters.")]
    public string ListAdapters(
        [Description("Optional window ID to match against adapters")] string? window_id = null)
    {
        if (!string.IsNullOrEmpty(window_id))
        {
            var windowEl = _engine.Cache.Get(window_id);
            if (windowEl == null)
                return Serialize(new { success = false, error = "Window not found" });

            var processName = SafeGet(() =>
                Process.GetProcessById(windowEl.Current.ProcessId).ProcessName, "");
            var className = SafeGet(() => windowEl.Current.ClassName, "");
            var title = SafeGet(() => windowEl.Current.Name, "");

            var matched = _registry.FindMatch(processName, className, title);
            if (matched == null)
                return Serialize(new
                {
                    success = true,
                    window = new { process_name = processName, class_name = className, title },
                    matched_adapter = (object?)null,
                    available_adapters = _registry.Adapters.Select(a => a.Name).ToList()
                });

            return Serialize(new
            {
                success = true,
                window = new { process_name = processName, class_name = className, title },
                matched_adapter = SummarizeAdapter(matched)
            });
        }

        var all = _registry.Adapters.Select(SummarizeAdapter).ToList();
        return Serialize(new { success = true, adapters = all });
    }

    [McpServerTool, Description("Run an adapter tool on a specific window. The adapter is auto-detected from the window's process/class.")]
    public string RunAdapterTool(
        [Description("Window ID to operate on")] string window_id,
        [Description("Tool name to run (e.g. 'navigate', 'get_url')")] string tool_name,
        [Description("JSON object with tool arguments, e.g. {\"url\": \"https://example.com\"}")] string? args = null)
    {
        var windowEl = _engine.Cache.Get(window_id);
        if (windowEl == null)
            return Serialize(new { success = false, error = "Window not found" });

        var processName = SafeGet(() =>
            Process.GetProcessById(windowEl.Current.ProcessId).ProcessName, "");
        var className = SafeGet(() => windowEl.Current.ClassName, "");
        var title = SafeGet(() => windowEl.Current.Name, "");

        var adapter = _registry.FindMatch(processName, className, title);
        if (adapter == null)
            return Serialize(new
            {
                success = false,
                error = $"No adapter found for process='{processName}' class='{className}'",
                available_adapters = _registry.Adapters.Select(a => a.Name).ToList()
            });

        var toolArgs = new Dictionary<string, string>();
        if (!string.IsNullOrEmpty(args))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(args);
                if (parsed != null) toolArgs = parsed;
            }
            catch
            {
                return Serialize(new { success = false, error = "Invalid args JSON" });
            }
        }

        var result = _runner.ExecuteTool(adapter, tool_name, toolArgs, window_id);
        return Serialize(result);
    }

    private static object SummarizeAdapter(AdapterDefinition adapter)
    {
        return new
        {
            adapter.Name,
            adapter.Version,
            adapter.Description,
            match = new
            {
                process = adapter.Match.Process,
                class_name = adapter.Match.ClassName,
                title_contains = adapter.Match.TitleContains
            },
            tools = adapter.Tools.ToDictionary(
                kvp => kvp.Key,
                kvp => (object)new
                {
                    kvp.Value.Description,
                    args = kvp.Value.Args?.Select(a => new { a.Name, a.Description, a.Required }).ToList(),
                    type = kvp.Value.Query != null ? "query" : kvp.Value.Steps != null ? "action" : "unknown"
                })
        };
    }

    private static T SafeGet<T>(Func<T> fn, T fallback)
    {
        try { return fn(); }
        catch { return fallback; }
    }

    private static string Serialize(object obj)
    {
        return JsonSerializer.Serialize(obj, new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        });
    }
}
