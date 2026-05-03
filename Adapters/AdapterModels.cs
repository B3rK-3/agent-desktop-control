namespace WindowsA11yMCP.Adapters;

public class AdapterDefinition
{
    public string Name { get; set; } = "";
    public string Version { get; set; } = "1.0";
    public string Description { get; set; } = "";
    public AdapterMatch Match { get; set; } = new();
    public Dictionary<string, AdapterTool> Tools { get; set; } = new();
}

public class AdapterMatch
{
    public string Process { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string TitleContains { get; set; } = "";
}

public class AdapterTool
{
    public string Description { get; set; } = "";
    public List<AdapterArg>? Args { get; set; }
    public AdapterQuery? Query { get; set; }
    public AdapterQuery? FallbackQuery { get; set; }
    public string? Select { get; set; }
    public Dictionary<string, string>? Map { get; set; }
    public List<AdapterStep>? Steps { get; set; }
}

public class AdapterArg
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public bool Required { get; set; }
}

public class AdapterQuery
{
    public string? Type { get; set; }
    public string? Name { get; set; }
    public string? AutomationId { get; set; }
    public string? ClassName { get; set; }
    public string Scope { get; set; } = "descendants";
}

public class AdapterStep
{
    public AdapterQuery? Find { get; set; }
    public AdapterQuery? Fallback { get; set; }
    public string? As { get; set; }
    public string? Action { get; set; }
    public string? Value { get; set; }
    public string? Assert { get; set; }
    public int WaitMs { get; set; }
}
