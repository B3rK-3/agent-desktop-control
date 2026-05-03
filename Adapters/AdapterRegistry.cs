using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace WindowsA11yMCP.Adapters;

public class AdapterRegistry
{
    private readonly List<AdapterDefinition> _adapters = new();

    public IReadOnlyList<AdapterDefinition> Adapters => _adapters;

    public void LoadAll()
    {
        _adapters.Clear();

        var searchPaths = new[]
        {
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "apps"),
            Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                "..", "..", "..", "Adapters", "apps")),
        };

        var deserializer = new DeserializerBuilder()
            .WithNamingConvention(UnderscoredNamingConvention.Instance)
            .IgnoreUnmatchedProperties()
            .Build();

        foreach (var adaptersPath in searchPaths)
        {
            if (!Directory.Exists(adaptersPath)) continue;

            foreach (var file in Directory.GetFiles(adaptersPath, "*.yaml"))
            {
                try
                {
                    var yaml = File.ReadAllText(file);
                    var adapter = deserializer.Deserialize<AdapterDefinition>(yaml);
                    if (adapter != null && !string.IsNullOrEmpty(adapter.Name))
                    {
                        _adapters.Add(adapter);
                    }
                }
                catch
                {
                }
            }

            if (_adapters.Count > 0) break;
        }
    }

    public AdapterDefinition? FindMatch(string processName, string className, string title)
    {
        AdapterDefinition? best = null;
        int bestScore = -1;

        foreach (var a in _adapters)
        {
            var m = a.Match;
            var processOk = string.IsNullOrEmpty(m.Process) ||
                processName.Contains(m.Process, StringComparison.OrdinalIgnoreCase);
            var classOk = string.IsNullOrEmpty(m.ClassName) ||
                className.Contains(m.ClassName, StringComparison.OrdinalIgnoreCase);
            var titleOk = string.IsNullOrEmpty(m.TitleContains) ||
                title.Contains(m.TitleContains, StringComparison.OrdinalIgnoreCase);

            if (!processOk || !classOk || !titleOk) continue;

            int score = 0;
            if (!string.IsNullOrEmpty(m.Process)) score += 10;
            if (!string.IsNullOrEmpty(m.ClassName)) score += 10;
            if (!string.IsNullOrEmpty(m.TitleContains)) score += 5;

            if (score > bestScore) { bestScore = score; best = a; }
        }

        return best;
    }

    public AdapterDefinition? GetByName(string name)
    {
        return _adapters.FirstOrDefault(a =>
            string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
    }
}
