using System.Text.Json.Serialization;

namespace WindowsA11yMCP.Models;

public class WindowInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("title")]
    public string Title { get; set; } = "";

    [JsonPropertyName("process_id")]
    public int ProcessId { get; set; }

    [JsonPropertyName("process_name")]
    public string ProcessName { get; set; } = "";

    [JsonPropertyName("class_name")]
    public string ClassName { get; set; } = "";

    [JsonPropertyName("is_focused")]
    public bool IsFocused { get; set; }

    [JsonPropertyName("bounding_rect")]
    public string BoundingRect { get; set; } = "";
}
