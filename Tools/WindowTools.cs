using System.ComponentModel;
using ModelContextProtocol.Server;
using WindowsA11yMCP.Core;
using WindowsA11yMCP.Models;

namespace WindowsA11yMCP.Tools;

[McpServerToolType]
public sealed class WindowTools
{
    private readonly UiaEngine _engine;

    public WindowTools(UiaEngine engine)
    {
        _engine = engine;
    }

    [McpServerTool, Description("List all top-level windows with pid, title, app name. Optionally filter by title or process name.")]
    public string ListWindows(
        [Description("Optional filter text to match against window title or process name")] string? filter = null)
    {
        var windows = _engine.ListWindows(filter);
        return System.Text.Json.JsonSerializer.Serialize(windows, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        });
    }

    [McpServerTool, Description("Focus a window by its ID. Returns the window info with available adapters.")]
    public string FocusWindow(
        [Description("The window ID from list_windows")] string window_id)
    {
        var el = _engine.FocusWindow(window_id);
        if (el == null)
            return System.Text.Json.JsonSerializer.Serialize(ToolResult.Fail("Window not found or cannot be focused"));

        var windowInfo = _engine.GetWindowForElement(el);
        return System.Text.Json.JsonSerializer.Serialize(windowInfo, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true
        });
    }
}
