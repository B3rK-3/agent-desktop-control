using System.Text.Json.Serialization;

namespace WindowsA11yMCP.Models;

public class ElementInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("type")]
    public string ControlType { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("automation_id")]
    public string AutomationId { get; set; } = "";

    [JsonPropertyName("class_name")]
    public string ClassName { get; set; } = "";

    [JsonPropertyName("is_enabled")]
    public bool IsEnabled { get; set; }

    [JsonPropertyName("is_offscreen")]
    public bool IsOffscreen { get; set; }

    [JsonPropertyName("value")]
    public string? Value { get; set; }

    [JsonPropertyName("bounding_rect")]
    public string BoundingRect { get; set; } = "";

    [JsonPropertyName("process_id")]
    public int ProcessId { get; set; }

    [JsonPropertyName("patterns")]
    public List<string> Patterns { get; set; } = new();

    [JsonPropertyName("children_count")]
    public int ChildrenCount { get; set; }

    [JsonPropertyName("is_selected")]
    public bool IsSelected { get; set; }
}

public class ElementDetail : ElementInfo
{
    [JsonPropertyName("children")]
    public List<ElementInfo> Children { get; set; } = new();
}
