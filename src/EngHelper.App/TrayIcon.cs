using System.Drawing;
using System.Windows.Forms;

namespace EngHelper.App;

public sealed class TrayIcon : IDisposable
{
    private readonly Settings _settings;
    private readonly Icon _image;
    private readonly NotifyIcon _icon;
    private readonly ToolStripMenuItem _capture;
    private readonly ToolStripMenuItem _lesson;
    private readonly ToolStripMenuItem _free;
    private readonly ToolStripMenuItem _claude;

    private Action? _onNotificationClick;

    public TrayIcon(Settings settings)
    {
        _settings = settings;
        using (var stream = System.Windows.Application.GetResourceStream(new Uri("app.ico", UriKind.Relative)).Stream)
        {
            _image = new Icon(stream, SystemInformation.SmallIconSize);
        }

        _capture = new ToolStripMenuItem("", null, (_, _) => CaptureRequested?.Invoke());
        _lesson = new ToolStripMenuItem("Повторити слова", null, (_, _) => LessonRequested?.Invoke());
        _free = new ToolStripMenuItem("Безкоштовний переклад", null, (_, _) => SetMode(useClaude: false));
        _claude = new ToolStripMenuItem("Claude (витрачає ліміт)", null, (_, _) => SetMode(useClaude: true));

        var menu = new ContextMenuStrip();
        menu.Items.AddRange(
        [
            _capture,
            new ToolStripMenuItem("Перекласти свій текст…", null, (_, _) => TextRequested?.Invoke()),
            new ToolStripSeparator(),
            _lesson,
            new ToolStripMenuItem("Словник…", null, (_, _) => VocabularyRequested?.Invoke()),
            new ToolStripSeparator(),
            _free,
            _claude,
            new ToolStripSeparator(),
            new ToolStripMenuItem("Налаштування…", null, (_, _) => SettingsRequested?.Invoke()),
            new ToolStripMenuItem("Вийти", null, (_, _) => ExitRequested?.Invoke()),
        ]);

        _icon = new NotifyIcon { Icon = _image, ContextMenuStrip = menu, Visible = true };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                CaptureRequested?.Invoke();
            }
        };

        _icon.BalloonTipClicked += (_, _) => _onNotificationClick?.Invoke();

        settings.Changed += Refresh;
        Refresh();
    }

    public event Action? CaptureRequested;

    public event Action? TextRequested;

    public event Action? LessonRequested;

    public event Action? VocabularyRequested;

    public event Action? SettingsRequested;

    public event Action? ExitRequested;

    public void Notify(string message, Action? onClick = null)
    {
        _onNotificationClick = onClick;
        _icon.ShowBalloonTip(5000, "EngHelperAV", message, ToolTipIcon.None);
    }

    public void ShowDue(int count) => _lesson.Text = count > 0 ? $"Повторити слова ({count})" : "Повторити слова";

    public void Refresh()
    {
        _capture.Text = $"Перекласти з екрана ({_settings.Capture})";
        _free.Checked = !_settings.UseClaude;
        _claude.Checked = _settings.UseClaude;
        _icon.Text = $"EngHelperAV: {_settings.Capture}, " + (_settings.UseClaude ? "Claude" : "безкоштовно");
    }

    public void Dispose()
    {
        _settings.Changed -= Refresh;
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        _image.Dispose();
    }

    private void SetMode(bool useClaude)
    {
        _settings.UseClaude = useClaude;
        _settings.Save();
    }
}
