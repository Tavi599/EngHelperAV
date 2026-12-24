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
        // The values of ModifierKeys are the same as the MOD_ constants of Windows.
        var modifiers = (uint)hotkey.Modifiers | NoRepeat;
        if (!RegisterHotKey(
            _window.Handle, _actions.Count, modifiers, (uint)KeyInterop.VirtualKeyFromKey(hotkey.Key)))
        {
            return false;
        }

        _actions.Add(action);
        return true;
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
}
