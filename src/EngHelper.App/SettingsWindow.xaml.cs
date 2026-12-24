using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace EngHelper.App;

public partial class SettingsWindow : Window
{
    private readonly Settings _settings;
    private readonly Func<string?> _register;
    private Hotkey _capture;
    private Hotkey _claude;

    /// <param name="register">Turns the hotkeys on and returns a message when one of them is taken.</param>
    public SettingsWindow(Settings settings, Func<string?> register)
    {
        InitializeComponent();
        _settings = settings;
        _register = register;
        _capture = settings.Capture;
        _claude = settings.CaptureWithClaude;
        RemindBox.IsChecked = settings.Remind;
        ShowHotkeys();
    }

    private void OnHotkey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;
        if (modifiers is ModifierKeys.None or ModifierKeys.Shift)
        {
            // Tab, Enter and Escape keep working in the window. Other keys need a modifier.
            return;
        }

        e.Handled = true;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            return;
        }

        if (ReferenceEquals(sender, CaptureBox))
        {
            _capture = new Hotkey(modifiers, key);
        }
        else
        {
            _claude = new Hotkey(modifiers, key);
        }

        ShowHotkeys();
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (_capture == _claude)
        {
            ShowProblem("Комбінації мають бути різними.");
            return;
        }

        var previous = (_settings.Capture, _settings.CaptureWithClaude);
        (_settings.Capture, _settings.CaptureWithClaude) = (_capture, _claude);
        if (_register() is { } problem)
        {
            (_settings.Capture, _settings.CaptureWithClaude) = previous;
            ShowProblem(problem);
            return;
        }

        _settings.Remind = RemindBox.IsChecked == true;
        _settings.Save();
        Close();
    }

    private void ShowHotkeys()
    {
        CaptureBox.Text = _capture.ToString();
        ClaudeBox.Text = _claude.ToString();
    }

    private void ShowProblem(string message)
    {
        Problem.Text = message;
        Problem.Visibility = Visibility.Visible;
    }
}
