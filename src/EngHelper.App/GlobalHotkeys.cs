using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace EngHelper.App;

/// <summary>Hotkeys that work in every program.</summary>
public sealed partial class GlobalHotkeys : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint NoRepeat = 0x4000;
    private static readonly IntPtr MessageOnly = new(-3);

    private readonly HwndSource _window = new(new HwndSourceParameters("EngHelperAV hotkeys")
    {
        ParentWindow = MessageOnly,
        WindowStyle = 0,
    });

    private readonly List<Action> _actions = [];

    public GlobalHotkeys() => _window.AddHook(OnMessage);

    /// <returns>False when another program already uses this hotkey.</returns>
    public bool TryAdd(Hotkey hotkey, Action action)
    {
        var added = TryRegister(hotkey, action);
        Log.Write($"Hotkey {hotkey}: {(added ? "registered" : "taken by another program")}");
        if (added && hotkey.Modifiers.HasFlag(ModifierKeys.Alt) && !hotkey.Modifiers.HasFlag(ModifierKeys.Control)
            && !TypesWithRightAlt(hotkey.Key))
        {
            // With the Ukrainian layout and many others Windows reports the right Alt as Ctrl+Alt.
            var rightAlt = hotkey with { Modifiers = hotkey.Modifiers | ModifierKeys.Control };
            Log.Write($"Right Alt, {rightAlt}: {(TryRegister(rightAlt, action) ? "registered" : "taken by another program")}");
        }

        return added;
    }

    private bool TryRegister(Hotkey hotkey, Action action)
    {
        // The values of ModifierKeys are the same as the MOD_ constants of Windows.
        var modifiers = (uint)hotkey.Modifiers | NoRepeat;
        if (!RegisterHotKey(
            _window.Handle, _actions.Count, modifiers, (uint)KeyInterop.VirtualKeyFromKey(hotkey.Key)))
        {
            return false;
        }

        _actions.Add(() =>
        {
            Log.Write($"Pressed {hotkey}");
            action();
        });
        return true;
    }

    /// <summary>For example, the right Alt with U types "ґ". Such a key must keep typing.</summary>
    private static bool TypesWithRightAlt(Key key)
    {
        const byte down = 0x80;
        const int shift = 0x10, control = 0x11, alt = 0x12;
        const uint keepState = 1 << 2;
        var virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        var layouts = new IntPtr[GetKeyboardLayoutList(0, null)];
        _ = GetKeyboardLayoutList(layouts.Length, layouts);
        var state = new byte[256];
        state[control] = state[alt] = down;
        foreach (var layout in layouts)
        {
            foreach (var shiftState in new byte[] { 0, down })
            {
                state[shift] = shiftState;
                var text = new char[8];
                var length = ToUnicodeEx(virtualKey, 0, state, text, text.Length, keepState, layout);
                // A negative length is an accent that waits for the next letter.
                if (length < 0 || (length > 0 && !char.IsControl(text[0])))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public void Clear()
    {
        for (var id = 0; id < _actions.Count; id++)
        {
            UnregisterHotKey(_window.Handle, id);
        }

        _actions.Clear();
    }

    public void Dispose()
    {
        Clear();
        _window.Dispose();
    }

    private IntPtr OnMessage(IntPtr window, int message, IntPtr id, IntPtr data, ref bool handled)
    {
        if (message == WmHotkey && (int)id < _actions.Count)
        {
            handled = true;
            // Selection runs its own message loop, so it must not start inside this message.
            _window.Dispatcher.BeginInvoke(_actions[(int)id]);
        }

        return IntPtr.Zero;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(IntPtr window, int id);

    [LibraryImport("user32.dll")]
    private static partial int GetKeyboardLayoutList(int count, [Out] IntPtr[]? layouts);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int ToUnicodeEx(
        uint key, uint scanCode, byte[] state, [Out] char[] text, int size, uint flags, IntPtr layout);
}
