using System.Diagnostics;
using System.Windows.Automation;
using WindowsA11yMCP.Models;

namespace WindowsA11yMCP.Core;

public sealed class UiaEngine
{
    private readonly ElementCache _cache = new();

    public ElementCache Cache => _cache;

    private static readonly ControlType[] InteractiveControlTypes =
    [
        ControlType.Button, ControlType.Edit, ControlType.Hyperlink,
        ControlType.MenuItem, ControlType.ListItem, ControlType.ComboBox,
        ControlType.CheckBox, ControlType.RadioButton, ControlType.Slider,
        ControlType.SplitButton, ControlType.TabItem, ControlType.TreeItem
    ];

    public List<WindowInfo> ListWindows(string? filter = null)
    {
        var root = AutomationElement.RootElement;
        var children = root.FindAll(TreeScope.Children, Condition.TrueCondition);

        var windows = new List<WindowInfo>();

        foreach (AutomationElement child in children)
        {
            try
            {
                var ct = child.Current.ControlType.ProgrammaticName;
                if (ct != "ControlType.Window") continue;

                var title = SafeGet(() => child.Current.Name, "");
                if (string.IsNullOrWhiteSpace(title)) continue;

                var processName = SafeGet(() =>
                {
                    var pid = child.Current.ProcessId;
                    return Process.GetProcessById(pid).ProcessName;
                }, "");

                if (!string.IsNullOrEmpty(filter))
                {
                    var f = filter.ToLowerInvariant();
                    if (!title.ToLowerInvariant().Contains(f) &&
                        !processName.ToLowerInvariant().Contains(f))
                        continue;
                }

                var rect = SafeGet(() => child.Current.BoundingRectangle, default(System.Windows.Rect));
                var id = _cache.Register(child);

                windows.Add(new WindowInfo
                {
                    Id = id,
                    Title = title,
                    ProcessId = SafeGet(() => child.Current.ProcessId, 0),
                    ProcessName = processName,
                    ClassName = SafeGet(() => child.Current.ClassName, ""),
                    IsFocused = SafeGet(() => child.Current.HasKeyboardFocus, false),
                    BoundingRect = rect != default ? $"{(int)rect.X},{(int)rect.Y} {(int)rect.Width}x{(int)rect.Height}" : ""
                });
            }
            catch { }
        }

        return windows;
    }

    public AutomationElement? FocusWindow(string windowId)
    {
        var el = _cache.Get(windowId);

        // If not in cache, try to find it by scanning current windows
        if (el == null)
        {
            var allWindows = AutomationElement.RootElement.FindAll(
                TreeScope.Children, Condition.TrueCondition);

            foreach (AutomationElement w in allWindows)
            {
                try
                {
                    var candidate = _cache.Register(w);
                    if (candidate == windowId)
                    {
                        el = w;
                        break;
                    }
                }
                catch { }
            }
        }

        if (el == null) return null;

        try
        {
            el.SetFocus();
            return el;
        }
        catch
        {
            return null;
        }
    }

    public WindowInfo? GetWindowForElement(AutomationElement el)
    {
        var treeWalker = TreeWalker.ControlViewWalker;
        var current = el;
        while (current != null)
        {
            try
            {
                if (current.Current.ControlType == ControlType.Window)
                {
                    var id = _cache.Register(current);
                    var processName = SafeGet(() =>
                    {
                        var pid = current.Current.ProcessId;
                        return Process.GetProcessById(pid).ProcessName;
                    }, "");
                    var rect = SafeGet(() => current.Current.BoundingRectangle, default(System.Windows.Rect));

                    return new WindowInfo
                    {
                        Id = id,
                        Title = SafeGet(() => current.Current.Name, ""),
                        ProcessId = SafeGet(() => current.Current.ProcessId, 0),
                        ProcessName = processName,
                        ClassName = SafeGet(() => current.Current.ClassName, ""),
                        IsFocused = SafeGet(() => current.Current.HasKeyboardFocus, false),
                        BoundingRect = rect != default ? $"{(int)rect.X},{(int)rect.Y} {(int)rect.Width}x{(int)rect.Height}" : ""
                    };
                }
            }
            catch { break; }

            try { current = treeWalker.GetParent(current); }
            catch { break; }
        }
        return null;
    }

    public List<ElementInfo> FindInteractiveElements(string? query = null, string? windowId = null)
    {
        var rootElement = ResolveRoot(windowId);
        if (rootElement == null) return new List<ElementInfo>();

        var conditions = InteractiveControlTypes
            .Select(ct => (Condition)new PropertyCondition(AutomationElement.ControlTypeProperty, ct))
            .ToArray();
        var interactiveCondition = new OrCondition(conditions);

        AutomationElementCollection found;
        try
        {
            found = rootElement.FindAll(TreeScope.Descendants, interactiveCondition);
        }
        catch (Exception ex)
        {
            return new List<ElementInfo>
            {
                new() { Name = $"Search error: {ex.Message}" }
            };
        }

        var results = new List<(ElementInfo Info, bool IsOffscreen, double Y, double X, double Area)>();

        foreach (AutomationElement el in found)
        {
            try
            {
                var name = SafeGet(() => el.Current.Name, "");
                var value = SafeGet(() =>
                {
                    try
                    {
                        var vp = el.GetCurrentPattern(ValuePattern.Pattern) as ValuePattern;
                        return vp?.Current.Value;
                    }
                    catch { return null; }
                }, null as string);

                if (!string.IsNullOrEmpty(query) && query != "*")
                {
                    var q = query;
                    bool matches = false;
                    if (!string.IsNullOrEmpty(name) && name.Contains(q, StringComparison.OrdinalIgnoreCase))
                        matches = true;
                    if (!matches && value != null && value.Contains(q, StringComparison.OrdinalIgnoreCase))
                        matches = true;
                    if (!matches) continue;
                }

                var info = ToElementInfo(el);
                if (info == null) continue;

                var rect = SafeGet(() => el.Current.BoundingRectangle, default(System.Windows.Rect));
                var isOffscreen = SafeGet(() => el.Current.IsOffscreen, true);
                var area = rect != default ? rect.Width * rect.Height : 0;

                results.Add((info, isOffscreen, rect.Y, rect.X, area));
            }
            catch { }
        }

        var sorted = results
            .OrderBy(r => r.IsOffscreen)
            .ThenBy(r => r.Y)
            .ThenBy(r => r.X)
            .Take(50)
            .Select(r => r.Info)
            .ToList();

        return sorted;
    }

    public ElementInfo? SemanticFind(string text, string? windowId = null)
    {
        var candidates = FindInteractiveElements(null, windowId);

        var scored = new List<(ElementInfo El, int Priority, bool Enabled, bool OnScreen, double Area)>();

        foreach (var el in candidates)
        {
            int priority = -1;

            if (!string.IsNullOrEmpty(el.Name) &&
                el.Name.Equals(text, StringComparison.OrdinalIgnoreCase))
            {
                priority = 1;
            }
            else if (!string.IsNullOrEmpty(el.Name) &&
                     el.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase))
            {
                priority = 2;
            }
            else if (!string.IsNullOrEmpty(el.Name) &&
                     el.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                priority = 3;
            }
            else if (!string.IsNullOrEmpty(el.AutomationId) &&
                     el.AutomationId.Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                priority = 4;
            }

            if (priority < 0) continue;

            var rectParts = el.BoundingRect.Split(' ');
            double area = 0;
            if (rectParts.Length == 2)
            {
                var dims = rectParts[1].Split('x');
                if (dims.Length == 2 && double.TryParse(dims[0], out var w) && double.TryParse(dims[1], out var h))
                    area = w * h;
            }

            scored.Add((el, priority, el.IsEnabled, !el.IsOffscreen, area));
        }

        return scored
            .OrderBy(s => s.Priority)
            .ThenByDescending(s => s.Enabled)
            .ThenByDescending(s => s.OnScreen)
            .ThenBy(s => s.Area)
            .Select(s => s.El)
            .FirstOrDefault();
    }

    public List<ElementInfo> FindElements(string? type = null, string? name = null,
        string? automationId = null, string? className = null, string? window = null,
        string? scope = "descendants", int maxDepth = 30)
    {
        var rootElement = ResolveRoot(window);
        if (rootElement == null) return new List<ElementInfo>();

        var treeScope = scope?.ToLowerInvariant() == "children"
            ? TreeScope.Children
            : TreeScope.Descendants;

        var conditions = new List<Condition>();
        if (type != null)
        {
            var ct = ParseControlType(type);
            if (ct != null)
                conditions.Add(new PropertyCondition(AutomationElement.ControlTypeProperty, ct));
        }
        if (name != null)
        {
            conditions.Add(new PropertyCondition(AutomationElement.NameProperty, name));
        }
        if (automationId != null)
        {
            conditions.Add(new PropertyCondition(AutomationElement.AutomationIdProperty, automationId));
        }
        if (className != null)
        {
            conditions.Add(new PropertyCondition(AutomationElement.ClassNameProperty, className));
        }

        Condition condition = conditions.Count switch
        {
            0 => Condition.TrueCondition,
            1 => conditions[0],
            _ => new AndCondition(conditions.ToArray())
        };

        var results = new List<ElementInfo>();

        try
        {
            var found = rootElement.FindAll(treeScope, condition);
            foreach (AutomationElement el in found)
            {
                var info = ToElementInfo(el);
                if (info != null) results.Add(info);
            }
        }
        catch (Exception ex)
        {
            results.Add(new ElementInfo
            {
                Name = $"Search error: {ex.Message}"
            });
        }

        return results;
    }

    public ElementDetail? GetElement(string elementId)
    {
        var el = _cache.Get(elementId);
        if (el == null) return null;

        var detail = ToElementDetail(el);

        try
        {
            var children = el.FindAll(TreeScope.Children, Condition.TrueCondition);
            foreach (AutomationElement child in children)
            {
                var childInfo = ToElementInfo(child);
                if (childInfo != null) detail.Children.Add(childInfo);
            }
        }
        catch { }

        return detail;
    }

    public string? ReadText(string elementId)
    {
        var el = _cache.Get(elementId);
        if (el == null) return null;

        try
        {
            var valuePattern = el.GetCurrentPattern(ValuePattern.Pattern) as ValuePattern;
            if (valuePattern != null)
                return valuePattern.Current.Value;
        }
        catch { }

        return SafeGet(() => el.Current.Name, null);
    }

    public ElementInfo? GetFocusedElement()
    {
        try
        {
            var focused = AutomationElement.FocusedElement;
            return focused != null ? ToElementInfo(focused) : null;
        }
        catch
        {
            return null;
        }
    }

    private AutomationElement? ResolveRoot(string? window)
    {
        if (string.IsNullOrEmpty(window))
            return AutomationElement.RootElement;

        var el = _cache.Get(window);
        if (el != null) return el;

        var windows = AutomationElement.RootElement.FindAll(
            TreeScope.Children, Condition.TrueCondition);

        foreach (AutomationElement w in windows)
        {
            try
            {
                var title = w.Current.Name ?? "";
                if (title.Contains(window, StringComparison.OrdinalIgnoreCase))
                    return w;
            }
            catch { }
        }

        return AutomationElement.RootElement;
    }

    internal ElementInfo? ToElementInfo(AutomationElement el)
    {
        try
        {
            var id = _cache.Register(el);
            var rect = SafeGet(() => el.Current.BoundingRectangle, default(System.Windows.Rect));

            return new ElementInfo
            {
                Id = id,
                ControlType = SafeGet(() => el.Current.ControlType.ProgrammaticName.Replace("ControlType.", ""), "?"),
                Name = SafeGet(() => el.Current.Name, ""),
                AutomationId = SafeGet(() => el.Current.AutomationId, ""),
                ClassName = SafeGet(() => el.Current.ClassName, ""),
                IsEnabled = SafeGet(() => el.Current.IsEnabled, false),
                IsOffscreen = SafeGet(() => el.Current.IsOffscreen, false),
                Value = SafeGet(() =>
                {
                    try
                    {
                        var vp = el.GetCurrentPattern(ValuePattern.Pattern) as ValuePattern;
                        return vp?.Current.Value;
                    }
                    catch { return null; }
                }, null as string),
                BoundingRect = rect != default ? $"{(int)rect.X},{(int)rect.Y} {(int)rect.Width}x{(int)rect.Height}" : "",
                ProcessId = SafeGet(() => el.Current.ProcessId, 0),
                Patterns = GetSupportedPatterns(el),
                ChildrenCount = SafeGet(() => el.FindAll(TreeScope.Children, Condition.TrueCondition).Count, 0),
                IsSelected = SafeGet(() =>
                {
                    var sip = el.GetCurrentPattern(SelectionItemPattern.Pattern) as SelectionItemPattern;
                    return sip?.Current.IsSelected ?? false;
                }, false)
            };
        }
        catch
        {
            return null;
        }
    }

    private ElementDetail ToElementDetail(AutomationElement el)
    {
        var info = ToElementInfo(el) ?? new ElementDetail();
        var detail = new ElementDetail
        {
            Id = info.Id,
            ControlType = info.ControlType,
            Name = info.Name,
            AutomationId = info.AutomationId,
            ClassName = info.ClassName,
            IsEnabled = info.IsEnabled,
            IsOffscreen = info.IsOffscreen,
            Value = info.Value,
            BoundingRect = info.BoundingRect,
            ProcessId = info.ProcessId,
            Patterns = info.Patterns,
            ChildrenCount = info.ChildrenCount
        };
        return detail;
    }

    private static List<string> GetSupportedPatterns(AutomationElement el)
    {
        var patterns = new List<string>();
        var knownPatterns = new[]
        {
            ValuePattern.Pattern, InvokePattern.Pattern, TogglePattern.Pattern,
            ExpandCollapsePattern.Pattern, SelectionPattern.Pattern,
            SelectionItemPattern.Pattern, ScrollPattern.Pattern,
            ScrollItemPattern.Pattern, TextPattern.Pattern,
            RangeValuePattern.Pattern, TransformPattern.Pattern,
            WindowPattern.Pattern, DockPattern.Pattern,
            TablePattern.Pattern, GridPattern.Pattern,
            GridItemPattern.Pattern, MultipleViewPattern.Pattern,
            WindowPattern.Pattern
        };

        foreach (var p in knownPatterns)
        {
            try
            {
                if (el.GetCurrentPattern(p) != null)
                    patterns.Add(p.ProgrammaticName.Replace("PatternIdentifiers.", "").Replace("Pattern", ""));
            }
            catch { }
        }

        return patterns;
    }

    private static T SafeGet<T>(Func<T> fn, T fallback)
    {
        try { return fn(); }
        catch { return fallback; }
    }

    private static ControlType? ParseControlType(string name)
    {
        var map = new Dictionary<string, ControlType>(StringComparer.OrdinalIgnoreCase)
        {
            ["Button"] = ControlType.Button,
            ["Calendar"] = ControlType.Calendar,
            ["CheckBox"] = ControlType.CheckBox,
            ["ComboBox"] = ControlType.ComboBox,
            ["Custom"] = ControlType.Custom,
            ["DataGrid"] = ControlType.DataGrid,
            ["DataItem"] = ControlType.DataItem,
            ["Document"] = ControlType.Document,
            ["Edit"] = ControlType.Edit,
            ["Group"] = ControlType.Group,
            ["Header"] = ControlType.Header,
            ["HeaderItem"] = ControlType.HeaderItem,
            ["Hyperlink"] = ControlType.Hyperlink,
            ["Image"] = ControlType.Image,
            ["List"] = ControlType.List,
            ["ListItem"] = ControlType.ListItem,
            ["Menu"] = ControlType.Menu,
            ["MenuBar"] = ControlType.MenuBar,
            ["MenuItem"] = ControlType.MenuItem,
            ["Pane"] = ControlType.Pane,
            ["ProgressBar"] = ControlType.ProgressBar,
            ["RadioButton"] = ControlType.RadioButton,
            ["ScrollBar"] = ControlType.ScrollBar,
            ["Separator"] = ControlType.Separator,
            ["Slider"] = ControlType.Slider,
            ["Spinner"] = ControlType.Spinner,
            ["SplitButton"] = ControlType.SplitButton,
            ["StatusBar"] = ControlType.StatusBar,
            ["Tab"] = ControlType.Tab,
            ["TabItem"] = ControlType.TabItem,
            ["Table"] = ControlType.Table,
            ["Text"] = ControlType.Text,
            ["Thumb"] = ControlType.Thumb,
            ["TitleBar"] = ControlType.TitleBar,
            ["ToolBar"] = ControlType.ToolBar,
            ["ToolTip"] = ControlType.ToolTip,
            ["Tree"] = ControlType.Tree,
            ["TreeItem"] = ControlType.TreeItem,
            ["Window"] = ControlType.Window
        };
        return map.TryGetValue(name, out var ct) ? ct : null;
    }
}
