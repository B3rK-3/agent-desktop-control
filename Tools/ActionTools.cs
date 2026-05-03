using System.ComponentModel;
using System.Runtime.InteropServices;
using ModelContextProtocol.Server;
using WindowsA11yMCP.Core;
using WindowsA11yMCP.Models;

namespace WindowsA11yMCP.Tools;

[McpServerToolType]
public sealed class ActionTools
{
    private readonly UiaEngine _engine;

    public ActionTools(UiaEngine engine)
    {
        _engine = engine;
    }

    [McpServerTool, Description("Click/invoke an element by its ID. Uses InvokePattern or TogglePattern.")]
    public string Click(
        [Description("The element ID to click")] string element_id)
    {
        var el = _engine.Cache.Get(element_id);
        if (el == null)
            return SerializeResult(ToolResult.Fail("Element not found in cache"));

        try
        {
            var invokePattern = el.GetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern)
                as System.Windows.Automation.InvokePattern;
            if (invokePattern != null)
            {
                invokePattern.Invoke();
                return SerializeResult(ToolResult.Ok("Clicked (InvokePattern)"));
            }
        }
        catch { }

        try
        {
            var togglePattern = el.GetCurrentPattern(System.Windows.Automation.TogglePattern.Pattern)
                as System.Windows.Automation.TogglePattern;
            if (togglePattern != null)
            {
                togglePattern.Toggle();
                return SerializeResult(ToolResult.Ok($"Toggled to {togglePattern.Current.ToggleState}"));
            }
        }
        catch { }

        try
        {
            el.SetFocus();
            return SerializeResult(ToolResult.Ok("Focused element (no invoke/toggle pattern available)"));
        }
        catch
        {
            return SerializeResult(ToolResult.Fail("Element does not support click or toggle"));
        }
    }

    [McpServerTool, Description("Find and click an interactive element by its text. Uses ranked matching: exact name > starts-with > contains > automationId.")]
    public string SemanticClick(
        [Description("The text of the element to click")] string text,
        [Description("Optional window ID")] string? window_id = null)
    {
        var match = _engine.SemanticFind(text, window_id);
        if (match == null)
        {
            var suggestions = _engine.FindInteractiveElements(null, window_id)
                .Where(e => !string.IsNullOrEmpty(e.Name))
                .Take(5)
                .Select(e => $"  - {e.Name} ({e.ControlType})");
            return SerializeResult(ToolResult.Fail(
                $"No interactive element matching '{text}' found. Top interactive elements:\n{string.Join("\n", suggestions)}"));
        }

        var el = _engine.Cache.Get(match.Id);
        if (el == null)
            return SerializeResult(ToolResult.Fail("Matched element but it was evicted from cache"));

        string actionType;

        try
        {
            var invokePattern = el.GetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern)
                as System.Windows.Automation.InvokePattern;
            if (invokePattern != null)
            {
                invokePattern.Invoke();
                actionType = "InvokePattern";
                return SerializeResult(ToolResult.Ok(new
                {
                    action = "clicked",
                    via = actionType,
                    element = new { match.Id, type = match.ControlType, name = match.Name }
                }));
            }
        }
        catch { }

        try
        {
            var togglePattern = el.GetCurrentPattern(System.Windows.Automation.TogglePattern.Pattern)
                as System.Windows.Automation.TogglePattern;
            if (togglePattern != null)
            {
                togglePattern.Toggle();
                actionType = "TogglePattern";
                return SerializeResult(ToolResult.Ok(new
                {
                    action = "toggled",
                    via = actionType,
                    state = togglePattern.Current.ToggleState.ToString(),
                    element = new { match.Id, type = match.ControlType, name = match.Name }
                }));
            }
        }
        catch { }

        try
        {
            el.SetFocus();
            return SerializeResult(ToolResult.Ok(new
            {
                action = "focused",
                via = "SetFocus",
                element = new { match.Id, type = match.ControlType, name = match.Name }
            }));
        }
        catch
        {
            return SerializeResult(ToolResult.Fail(
                $"Found '{match.Name}' ({match.ControlType}) but could not click or focus it"));
        }
    }

    [McpServerTool, Description("Set text value on an element using ValuePattern.")]
    public string SetText(
        [Description("The element ID")] string element_id,
        [Description("The text value to set")] string value)
    {
        var el = _engine.Cache.Get(element_id);
        if (el == null)
            return SerializeResult(ToolResult.Fail("Element not found in cache"));

        try
        {
            var valuePattern = el.GetCurrentPattern(System.Windows.Automation.ValuePattern.Pattern)
                as System.Windows.Automation.ValuePattern;
            if (valuePattern != null)
            {
                valuePattern.SetValue(value);
                return SerializeResult(ToolResult.Ok($"Set text to: {value}"));
            }

            return SerializeResult(ToolResult.Fail("Element does not support ValuePattern"));
        }
        catch (Exception ex)
        {
            return SerializeResult(ToolResult.Fail($"Failed to set text: {ex.Message}"));
        }
    }

    [McpServerTool, Description("Send keystrokes to the focused element. Supports modifiers like Ctrl+S, Alt+F4, Enter, etc. Multiple chords (e.g. 'Ctrl+K Ctrl+S') can be separated by spaces.")]
    public string PressKeys(
        [Description("Keystrokes to send, e.g. 'Ctrl+K Ctrl+S', 'Enter', 'Alt+F4'")] string keys,
        [Description("Optional window ID to focus before sending keys. Use list_windows to get the ID.")] string? window_id = null)
    {
        try
        {
            // Focus the target window first if provided
            if (!string.IsNullOrEmpty(window_id))
            {
                _engine.ListWindows(); // ensures all windows are registered in cache
                var target = _engine.Cache.Get(window_id);
                if (target == null)
                    return SerializeResult(ToolResult.Fail($"Window '{window_id}' not found"));
                try { target.SetFocus(); } catch { }
                System.Threading.Thread.Sleep(200);
            }

            // Detect if this is a shortcut sequence vs literal text
            bool isShortcutSequence = keys.Contains("+") || 
                                     IsSpecialKey(keys);

            if (isShortcutSequence)
            {
                // Split multi-chord sequences like "Ctrl+K Ctrl+S" or "Ctrl+L https://x.com Enter"
                var chords = keys.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                foreach (var chord in chords)
                {
                    if (chord.Contains("+") || IsSpecialKey(chord))
                    {
                        SendChordViaSendInput(chord);
                    }
                    else
                    {
                        SendTextViaSendInput(chord);
                    }
                    System.Threading.Thread.Sleep(150);
                }
            }
            else
            {
                // Plain text — use Unicode SendInput
                SendTextViaSendInput(keys);
            }

            return SerializeResult(ToolResult.Ok($"Sent keys: {keys}"));
        }
        catch (Exception ex)
        {
            return SerializeResult(ToolResult.Fail($"Failed to send keys: {ex.Message}"));
        }
    }

    [McpServerTool, Description("Take a screenshot of a window or the full screen. Returns base64 PNG.")]
    public string Screenshot(
        [Description("Optional window ID to screenshot. Omit for full screen.")] string? window_id = null)
    {
        try
        {
            System.Drawing.Rectangle bounds;

            if (!string.IsNullOrEmpty(window_id))
            {
                var el = _engine.Cache.Get(window_id);
                if (el == null)
                    return SerializeResult(ToolResult.Fail("Window not found"));

                var rect = el.Current.BoundingRectangle;
                bounds = new System.Drawing.Rectangle(
                    (int)rect.X, (int)rect.Y, (int)rect.Width, (int)rect.Height);
            }
            else
            {
                bounds = System.Windows.Forms.Screen.PrimaryScreen?.Bounds
                         ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);
            }

            using var bmp = new System.Drawing.Bitmap(bounds.Width, bounds.Height);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(bounds.Location, System.Drawing.Point.Empty, bounds.Size);
            }

            using var ms = new MemoryStream();
            bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            var base64 = Convert.ToBase64String(ms.ToArray());

            return SerializeResult(ToolResult.Ok(new
            {
                image = base64,
                width = bounds.Width,
                height = bounds.Height
            }));
        }
        catch (Exception ex)
        {
            return SerializeResult(ToolResult.Fail($"Screenshot failed: {ex.Message}"));
        }
    }

    // ── SendInput-based key injection (works with Electron/Chrome apps) ──

    private static void SendChordViaSendInput(string chord)
    {
        // Parse "Ctrl+K" into modifiers + main key
        var parts = chord.Split('+');
        var modifierVks = new List<ushort>();
        ushort mainVk = 0;

        foreach (var part in parts)
        {
            var trimmed = part.Trim();
            switch (trimmed.ToLowerInvariant())
            {
                case "ctrl":  modifierVks.Add(VK_CONTROL); break;
                case "alt":   modifierVks.Add(VK_MENU);    break;
                case "shift": modifierVks.Add(VK_SHIFT);   break;
                case "win":   modifierVks.Add(VK_LWIN);    break;
                default:
                    mainVk = MapNameToVk(trimmed);
                    break;
            }
        }

        var inputs = new List<INPUT>();

        // Press modifiers down
        foreach (var mod in modifierVks)
            inputs.Add(KeyDown(mod));

        // Press and release main key
        if (mainVk != 0)
        {
            inputs.Add(KeyDown(mainVk));
            inputs.Add(KeyUp(mainVk));
        }

        // Release modifiers in reverse order
        for (int i = modifierVks.Count - 1; i >= 0; i--)
            inputs.Add(KeyUp(modifierVks[i]));

        var arr = inputs.ToArray();
        SendInput((uint)arr.Length, arr, Marshal.SizeOf<INPUT>());
    }

    private static bool IsSpecialKey(string keys)
    {
        var specials = new[] { "Ctrl", "Alt", "Shift", "Win", "Enter", "Tab", "Escape",
            "Backspace", "Delete", "Up", "Down", "Left", "Right", "Home", "End",
            "PageUp", "PageDown", "F1", "F2", "F3", "F4", "F5", "F6",
            "F7", "F8", "F9", "F10", "F11", "F12" };
        return specials.Any(s => keys.Contains(s, StringComparison.OrdinalIgnoreCase));
    }

    private static ushort MapNameToVk(string name)
    {
        var map = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase)
        {
            ["Enter"] = VK_RETURN, ["Tab"] = VK_TAB, ["Escape"] = VK_ESCAPE, ["Esc"] = VK_ESCAPE,
            ["Backspace"] = VK_BACK, ["Delete"] = VK_DELETE, ["Space"] = VK_SPACE,
            ["Up"] = VK_UP, ["Down"] = VK_DOWN, ["Left"] = VK_LEFT, ["Right"] = VK_RIGHT,
            ["Home"] = VK_HOME, ["End"] = VK_END, ["PageUp"] = VK_PRIOR, ["PageDown"] = VK_NEXT,
            ["Insert"] = VK_INSERT, ["Plus"] = VK_OEM_PLUS, ["Minus"] = VK_OEM_MINUS,
            ["F1"] = VK_F1, ["F2"] = VK_F2, ["F3"] = VK_F3, ["F4"] = VK_F4,
            ["F5"] = VK_F5, ["F6"] = VK_F6, ["F7"] = VK_F7, ["F8"] = VK_F8,
            ["F9"] = VK_F9, ["F10"] = VK_F10, ["F11"] = VK_F11, ["F12"] = VK_F12,
        };

        if (map.TryGetValue(name, out var vk))
            return vk;

        // Single character — use its ASCII/VK code
        if (name.Length == 1)
        {
            var c = char.ToUpperInvariant(name[0]);
            if (c >= 'A' && c <= 'Z') return (ushort)c;
            if (c >= '0' && c <= '9') return (ushort)c;
        }

        return 0;
    }

    private static INPUT KeyDown(ushort vk) => new()
    {
        type = INPUT_KEYBOARD,
        u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = 0 } }
    };

    private static INPUT KeyUp(ushort vk) => new()
    {
        type = INPUT_KEYBOARD,
        u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = KEYEVENTF_KEYUP } }
    };

    private static void SendTextViaSendInput(string text)
    {
        var inputs = new List<INPUT>();
        foreach (var c in text)
        {
            inputs.Add(UnicodeDown(c));
            inputs.Add(UnicodeUp(c));
        }
        var arr = inputs.ToArray();
        SendInput((uint)arr.Length, arr, Marshal.SizeOf<INPUT>());
    }

    private static INPUT UnicodeDown(char c) => new()
    {
        type = INPUT_KEYBOARD,
        u = new InputUnion { ki = new KEYBDINPUT { wVk = 0, wScan = c, dwFlags = KEYEVENTF_UNICODE } }
    };

    private static INPUT UnicodeUp(char c) => new()
    {
        type = INPUT_KEYBOARD,
        u = new InputUnion { ki = new KEYBDINPUT { wVk = 0, wScan = c, dwFlags = KEYEVENTF_KEYUP | KEYEVENTF_UNICODE } }
    };

    // ── Win32 P/Invoke declarations ──

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    private const int INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint KEYEVENTF_UNICODE = 0x0004;


    // Virtual key codes
    private const ushort VK_CONTROL = 0x11;
    private const ushort VK_MENU    = 0x12; // Alt
    private const ushort VK_SHIFT   = 0x10;
    private const ushort VK_LWIN    = 0x5B;
    private const ushort VK_RETURN  = 0x0D;
    private const ushort VK_TAB     = 0x09;
    private const ushort VK_ESCAPE  = 0x1B;
    private const ushort VK_BACK    = 0x08;
    private const ushort VK_DELETE  = 0x2E;
    private const ushort VK_SPACE   = 0x20;
    private const ushort VK_UP      = 0x26;
    private const ushort VK_DOWN    = 0x28;
    private const ushort VK_LEFT    = 0x25;
    private const ushort VK_RIGHT   = 0x27;
    private const ushort VK_HOME    = 0x24;
    private const ushort VK_END     = 0x23;
    private const ushort VK_PRIOR   = 0x21; // PageUp
    private const ushort VK_NEXT    = 0x22; // PageDown
    private const ushort VK_INSERT  = 0x2D;
    private const ushort VK_OEM_PLUS  = 0xBB;
    private const ushort VK_OEM_MINUS = 0xBD;
    private const ushort VK_F1  = 0x70; private const ushort VK_F2  = 0x71;
    private const ushort VK_F3  = 0x72; private const ushort VK_F4  = 0x73;
    private const ushort VK_F5  = 0x74; private const ushort VK_F6  = 0x75;
    private const ushort VK_F7  = 0x76; private const ushort VK_F8  = 0x77;
    private const ushort VK_F9  = 0x78; private const ushort VK_F10 = 0x79;
    private const ushort VK_F11 = 0x7A; private const ushort VK_F12 = 0x7B;

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public int type;
        public InputUnion u;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx, dy;
        public uint mouseData, dwFlags, time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL, wParamH;
    }

    // ── Serialization ──

    private static string SerializeResult(ToolResult result)
    {
        return System.Text.Json.JsonSerializer.Serialize(result, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        });
    }
}
