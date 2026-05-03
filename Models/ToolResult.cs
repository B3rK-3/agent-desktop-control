using System.Text.Json.Serialization;

namespace WindowsA11yMCP.Models;

public class ToolResult
{
    [JsonPropertyName("success")]
    public bool Success { get; set; } = true;

    [JsonPropertyName("data")]
    public object? Data { get; set; }

    [JsonPropertyName("error")]
    public string? Error { get; set; }

    public static ToolResult Ok(object data) => new() { Success = true, Data = data };
    public static ToolResult Fail(string error) => new() { Success = false, Error = error };
}
