using System.ComponentModel;
using ModelContextProtocol.Server;
using WindowsA11yMCP.Core;

namespace WindowsA11yMCP.Tools;

[McpServerToolType]
public sealed class WaitTools
{
    private readonly UiaEngine _engine;

    public WaitTools(UiaEngine engine)
    {
        _engine = engine;
    }

    [McpServerTool, Description("Wait for an element matching criteria to appear. Blocks until found or timeout.")]
    public string WaitFor(
        [Description("ControlType name to wait for")] string? type = null,
        [Description("Element name to wait for")] string? name = null,
        [Description("AutomationId to wait for")] string? automationId = null,
        [Description("Window ID or title to search within")] string? window = null,
        [Description("Timeout in milliseconds (default 5000)")] int timeout_ms = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeout_ms);
        var found = new List<Models.ElementInfo>();

        while (DateTime.UtcNow < deadline)
        {
            found = _engine.FindElements(type, name, automationId, window, "descendants");
            if (found.Count > 0)
            {
                return System.Text.Json.JsonSerializer.Serialize(new
                {
                    success = true,
                    elements = found,
                    elapsed_ms = (int)(deadline - DateTime.UtcNow).TotalMilliseconds
                }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            }

            Thread.Sleep(200);
        }

        return System.Text.Json.JsonSerializer.Serialize(new
        {
            success = false,
            error = $"Element not found within {timeout_ms}ms"
        }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
    }
}
