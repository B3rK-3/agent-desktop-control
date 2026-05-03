using System.Windows.Automation;
using WindowsA11yMCP.Core;
using WindowsA11yMCP.Models;

namespace WindowsA11yMCP.Adapters;

public class AdapterRunner
{
    private readonly UiaEngine _engine;

    public AdapterRunner(UiaEngine engine)
    {
        _engine = engine;
    }

    public object ExecuteTool(AdapterDefinition adapter, string toolName,
        Dictionary<string, string> args, string windowId)
    {
        if (!adapter.Tools.TryGetValue(toolName, out var tool))
            return new { success = false, error = $"Tool '{toolName}' not found in adapter '{adapter.Name}'" };

        var windowEl = _engine.Cache.Get(windowId);
        if (windowEl == null)
            return new { success = false, error = "Window not found in cache. Run list_windows first." };

        try { windowEl.SetFocus(); } catch { }

        if (tool.Args != null)
        {
            foreach (var arg in tool.Args)
            {
                if (arg.Required && (!args.TryGetValue(arg.Name, out var val) || string.IsNullOrEmpty(val)))
                    return new { success = false, error = $"Required argument '{arg.Name}' is missing" };
            }
        }

        try
        {
            if (tool.Query != null && tool.Map != null)
                return ExecuteQueryTool(tool, args, windowId);

            if (tool.Steps != null)
                return ExecuteStepsTool(tool, args, windowId);

            return new { success = false, error = $"Tool '{toolName}' has no query+map or steps defined" };
        }
        catch (Exception ex)
        {
            return new { success = false, error = $"Execution failed: {ex.Message}" };
        }
    }

    private object ExecuteQueryTool(AdapterTool tool, Dictionary<string, string> args, string windowId)
    {
        var query = tool.Query!;
        var elements = _engine.FindElements(
            query.Type, query.Name, query.AutomationId, query.ClassName,
            windowId, query.Scope);

        if (elements.Count == 0 && tool.FallbackQuery != null)
        {
            var fb = tool.FallbackQuery;
            elements = _engine.FindElements(
                fb.Type, fb.Name, fb.AutomationId, fb.ClassName,
                windowId, fb.Scope);
        }

        if (elements.Count == 0)
            return new { success = false, error = "No elements found matching query" };

        var selectMode = tool.Select ?? "first";
        var map = tool.Map!;

        if (selectMode == "all")
        {
            var results = elements.Select(el => MapElement(el, map, args)).ToList();
            return new { success = true, count = results.Count, results };
        }

        return new { success = true, result = MapElement(elements[0], map, args) };
    }

    private Dictionary<string, object?> MapElement(ElementInfo element,
        Dictionary<string, string> map, Dictionary<string, string> args)
    {
        var result = new Dictionary<string, object?>();
        foreach (var (key, reference) in map)
            result[key] = ResolvePropertyReference(element, reference, args);
        return result;
    }

    private static object? ResolvePropertyReference(ElementInfo element,
        string reference, Dictionary<string, string> args)
    {
        if (!reference.StartsWith("$")) return reference;

        var prop = reference[1..];
        return prop switch
        {
            "value" => element.Value,
            "name" => element.Name,
            "automation_id" => element.AutomationId,
            "id" => element.Id,
            "class_name" => element.ClassName,
            "type" or "control_type" => element.ControlType,
            "is_enabled" => element.IsEnabled,
            "is_offscreen" => element.IsOffscreen,
            "is_selected" => element.IsSelected,
            "bounding_rect" => element.BoundingRect,
            "process_id" => element.ProcessId,
            "patterns" => element.Patterns,
            "children_count" => element.ChildrenCount,
            _ when prop.StartsWith("args.") => args.GetValueOrDefault(prop[5..]),
            _ => reference
        };
    }

    private object ExecuteStepsTool(AdapterTool tool, Dictionary<string, string> args, string windowId)
    {
        var aliases = new Dictionary<string, string>();

        for (int i = 0; i < tool.Steps!.Count; i++)
        {
            var step = tool.Steps[i];

            if (step.WaitMs > 0)
                Thread.Sleep(step.WaitMs);

            if (step.Action == "press_keys" && step.Find == null && string.IsNullOrEmpty(step.As))
            {
                var resolvedValue = ResolveTemplate(step.Value!, args);
                SendKeysInternal(ConvertToSendKeys(resolvedValue));
                continue;
            }

            string? elementId = null;

            if (step.Find != null)
            {
                var elements = _engine.FindElements(
                    step.Find.Type, step.Find.Name, step.Find.AutomationId,
                    step.Find.ClassName, windowId, step.Find.Scope);

                if (elements.Count == 0 && step.Fallback != null)
                {
                    elements = _engine.FindElements(
                        step.Fallback.Type, step.Fallback.Name, step.Fallback.AutomationId,
                        step.Fallback.ClassName, windowId, step.Fallback.Scope);
                }

                if (elements.Count == 0)
                    return new { success = false, error = $"Step {i}: element not found", step_detail = DescribeFind(step.Find) };

                elementId = elements[0].Id;
            }
            else if (!string.IsNullOrEmpty(step.As) && aliases.TryGetValue(step.As, out var aliasId))
            {
                elementId = aliasId;
            }

            if (!string.IsNullOrEmpty(step.As) && elementId != null)
                aliases[step.As] = elementId;

            if (elementId == null && step.Action != null)
                return new { success = false, error = $"Step {i}: no element to act on" };

            if (elementId != null && !string.IsNullOrEmpty(step.Action))
            {
                var err = ExecuteAction(step.Action, elementId, step.Value, args);
                if (err != null)
                    return new { success = false, error = $"Step {i}: {err}" };
            }
        }

        return new { success = true };
    }

    private string? ExecuteAction(string action, string elementId, string? value, Dictionary<string, string> args)
    {
        var el = _engine.Cache.Get(elementId);
        if (el == null) return "Element not found in cache";

        switch (action.ToLowerInvariant())
        {
            case "click":
                return ClickElement(el);

            case "set_text":
                if (value == null) return "No value provided for set_text";
                var textValue = ResolveTemplate(value, args);
                return SetElementText(el, textValue);

            case "focus":
                try { el.SetFocus(); return null; }
                catch (Exception ex) { return ex.Message; }

            case "press_keys":
                if (value == null) return "No value for press_keys";
                var keysValue = ResolveTemplate(value, args);
                SendKeysInternal(ConvertToSendKeys(keysValue));
                return null;

            default:
                return $"Unknown action: {action}";
        }
    }

    private static string? ClickElement(AutomationElement el)
    {
        try
        {
            var invoke = el.GetCurrentPattern(InvokePattern.Pattern) as InvokePattern;
            if (invoke != null) { invoke.Invoke(); return null; }
        }
        catch { }

        try
        {
            var toggle = el.GetCurrentPattern(TogglePattern.Pattern) as TogglePattern;
            if (toggle != null) { toggle.Toggle(); return null; }
        }
        catch { }

        try { el.SetFocus(); return null; }
        catch (Exception ex) { return ex.Message; }
    }

    private static string? SetElementText(AutomationElement el, string value)
    {
        try
        {
            var vp = el.GetCurrentPattern(ValuePattern.Pattern) as ValuePattern;
            if (vp != null) { vp.SetValue(value); return null; }
            return "Element does not support ValuePattern";
        }
        catch (Exception ex) { return ex.Message; }
    }

    private static void SendKeysInternal(string keys)
    {
        System.Windows.Forms.SendKeys.SendWait(keys);
    }

    private static string ResolveTemplate(string template, Dictionary<string, string> args)
    {
        if (string.IsNullOrEmpty(template)) return template;
        var result = template;
        foreach (var (key, val) in args)
            result = result.Replace($"{{{{args.{key}}}}}", val);
        return result;
    }

    private static string ConvertToSendKeys(string keys)
    {
        var modifiers = new Dictionary<string, string>
        {
            ["Ctrl+"] = "^", ["Alt+"] = "%", ["Shift+"] = "+"
        };
        var result = keys;
        foreach (var (name, code) in modifiers)
            result = result.Replace(name, code);

        var specialKeys = new Dictionary<string, string>
        {
            ["Enter"] = "{ENTER}", ["Tab"] = "{TAB}", ["Escape"] = "{ESC}",
            ["Backspace"] = "{BACKSPACE}", ["Delete"] = "{DELETE}",
            ["Up"] = "{UP}", ["Down"] = "{DOWN}", ["Left"] = "{LEFT}", ["Right"] = "{RIGHT}",
            ["Home"] = "{HOME}", ["End"] = "{END}",
            ["PageUp"] = "{PGUP}", ["PageDown"] = "{PGDN}",
            ["F1"] = "{F1}", ["F2"] = "{F2}", ["F3"] = "{F3}", ["F4"] = "{F4}",
            ["F5"] = "{F5}", ["F6"] = "{F6}", ["F7"] = "{F7}", ["F8"] = "{F8}",
            ["F9"] = "{F9}", ["F10"] = "{F10}", ["F11"] = "{F11}", ["F12"] = "{F12}",
        };
        foreach (var (name, code) in specialKeys)
            result = result.Replace(name, code);
        return result;
    }

    private static string DescribeFind(AdapterQuery q)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(q.Type)) parts.Add($"type={q.Type}");
        if (!string.IsNullOrEmpty(q.Name)) parts.Add($"name={q.Name}");
        if (!string.IsNullOrEmpty(q.AutomationId)) parts.Add($"automation_id={q.AutomationId}");
        if (!string.IsNullOrEmpty(q.ClassName)) parts.Add($"class_name={q.ClassName}");
        return string.Join(", ", parts);
    }
}
