using System.Security.Cryptography;
using System.Text;
using System.Windows.Automation;

namespace WindowsA11yMCP.Core;

public sealed class ElementCache
{
    private readonly Dictionary<string, AutomationElement> _elements = new();
    private readonly Dictionary<int, string> _runtimeIdToId = new();

    public string Register(AutomationElement element)
    {
        try
        {
            var runtimeIds = element.GetRuntimeId();
            var runtimeKey = string.Join("-", runtimeIds);

            if (_runtimeIdToId.TryGetValue(runtimeKey.GetHashCode(), out var existingId))
            {
                _elements[existingId] = element;
                return existingId;
            }

            var id = GenerateStableId(element);
            _elements[id] = element;
            _runtimeIdToId[runtimeKey.GetHashCode()] = id;
            return id;
        }
        catch
        {
            return Guid.NewGuid().ToString("n")[..8];
        }
    }

    public AutomationElement? Get(string id)
    {
        _elements.TryGetValue(id, out var el);
        return el;
    }

    public void Invalidate()
    {
        _elements.Clear();
        _runtimeIdToId.Clear();
    }

    public void InvalidateWindow(string windowId)
    {
        if (_elements.TryGetValue(windowId, out var windowEl))
        {
            var toRemove = _elements
                .Where(kvp =>
                {
                    try
                    {
                        return kvp.Value.Current.ProcessId == windowEl.Current.ProcessId;
                    }
                    catch { return false; }
                })
                .Select(kvp => kvp.Key)
                .ToList();

            foreach (var key in toRemove)
            {
                _elements.Remove(key);
            }
        }
    }

    private static string GenerateStableId(AutomationElement el)
    {
        var pid = SafeGet(() => el.Current.ProcessId, 0);
        var ct = SafeGet(() => el.Current.ControlType.Id, 0);
        var aid = SafeGet(() => el.Current.AutomationId, "");
        var name = SafeGet(() => el.Current.Name, "");
        var cls = SafeGet(() => el.Current.ClassName, "");

        var raw = $"{pid}|{ct}|{aid}|{name}|{cls}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash)[..12].ToLowerInvariant();
    }

    private static T SafeGet<T>(Func<T> fn, T fallback)
    {
        try { return fn(); }
        catch { return fallback; }
    }
}
