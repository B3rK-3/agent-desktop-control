using System.ComponentModel;
using ModelContextProtocol.Server;
using WindowsA11yMCP.Core;
using WindowsA11yMCP.Models;

namespace WindowsA11yMCP.Tools;

[McpServerToolType]
public sealed class ElementTools
{
    private readonly UiaEngine _engine;

    public ElementTools(UiaEngine engine)
    {
        _engine = engine;
    }

    [McpServerTool, Description("Find UI elements matching criteria. Returns matching elements with stable IDs.")]
    public string FindElements(
        [Description("ControlType name, e.g. Button, Edit, TabItem, Document")] string? type = null,
        [Description("Element name (exact match)")] string? name = null,
        [Description("AutomationId of the element")] string? automationId = null,
        [Description("ClassName of the element")] string? className = null,
        [Description("Window ID or title substring to search within")] string? window = null,
        [Description("Search scope: 'children' or 'descendants' (default)")] string? scope = "descendants")
    {
        var elements = _engine.FindElements(type, name, automationId, className, window, scope);
        return System.Text.Json.JsonSerializer.Serialize(elements, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        });
    }

    [McpServerTool, Description("Get full properties, supported patterns, and children of an element by its ID.")]
    public string GetElement(
        [Description("The element ID from find_elements")] string element_id)
    {
        var detail = _engine.GetElement(element_id);
        if (detail == null)
            return System.Text.Json.JsonSerializer.Serialize(ToolResult.Fail("Element not found in cache"));

        return System.Text.Json.JsonSerializer.Serialize(detail, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        });
    }

    [McpServerTool, Description("Read the text/value of an element. Tries ValuePattern first, then Name property.")]
    public string ReadText(
        [Description("The element ID to read")] string element_id)
    {
        var text = _engine.ReadText(element_id);
        if (text == null)
            return System.Text.Json.JsonSerializer.Serialize(ToolResult.Fail("Element not found"));

        return System.Text.Json.JsonSerializer.Serialize(new { text }, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true
        });
    }

    [McpServerTool, Description("Find interactive elements (buttons, list items, etc.) that match a text query. Use \"*\" to return all interactive elements.")]
    public string FindInteractive(
        [Description("Text to search for in element Name/Value. Use \"*\" or empty to return all interactive elements.")] string query,
        [Description("Optional window ID to search within")] string? window_id = null)
    {
        var elements = _engine.FindInteractiveElements(
            string.IsNullOrEmpty(query) ? "*" : query, window_id);
        return System.Text.Json.JsonSerializer.Serialize(elements, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        });
    }

    [McpServerTool, Description("Get the currently focused element and its context.")]
    public string GetFocused()
    {
        var focused = _engine.GetFocusedElement();
        if (focused == null)
            return System.Text.Json.JsonSerializer.Serialize(ToolResult.Fail("Could not get focused element"));

        return System.Text.Json.JsonSerializer.Serialize(focused, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        });
    }
}
