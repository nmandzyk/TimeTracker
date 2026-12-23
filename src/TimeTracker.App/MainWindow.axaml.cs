using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TimeTracker.Core.Idle;
using TimeTracker.Core.Reports;
using TimeTracker.Core.Settings;
using TimeTracker.Core.Tracking;

namespace TimeTracker.App;

public partial class MainWindow : Window
{
    private static readonly IBrush Green = new SolidColorBrush(Color.Parse("#2EA043"));
    private static readonly IBrush Amber = new SolidColorBrush(Color.Parse("#D29922"));
    private static readonly IBrush Red = new SolidColorBrush(Color.Parse("#E5484D"));

    private readonly TrackingService _tracking = null!;
    private readonly IReportStore _store = null!;
    private readonly IdleMonitor _idleMonitor = null!;
    private TimeSpan _savedToday;
    private DateOnly _listDay;
    private bool _justShownWithoutActivating;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    public MainWindow()
    {
        InitializeComponent();
    }

    public MainWindow(TrackingService tracking, IReportStore store, AppSettings settings, IdleMonitor idleMonitor) : this()
    {
        _tracking = tracking;
        _store = store;
        _idleMonitor = idleMonitor;
        SetUpIdleTimeout(settings);
        store.ReportAdded += _ => Dispatcher.UIThread.Post(async () => await RefreshTodayAsync());
        TodayExpander.PropertyChanged += (_, e) =>
        {
            if (e.Property == Expander.IsExpandedProperty && TodayExpander.IsExpanded)
                _ = RefreshTodayAsync();
        };
        _ = RefreshTodayAsync();

        PointerPressed += (_, e) =>
        {
            var source = e.Source as Visual;
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
                && source?.FindAncestorOfType<TextBox>(true) is null
                && source?.FindAncestorOfType<Button>(true) is null)
                BeginMoveDrag(e);
        };
        CloseButton.Click += (_, _) => Hide();
        ToggleButton.Click += async (_, _) => await ToggleAsync();
        PauseButton.Click += async (_, _) =>
        {
            await _idleMonitor.CheckAsync();
            if (_tracking.Current?.IsPaused == true) _tracking.Resume();
            else _tracking.Pause();
        };
        DescriptionBox.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter) await ToggleAsync();
        };
        DescriptionBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty) RefreshCanToggle();
        };
        _timer.Tick += async (_, _) =>
        {
            await _idleMonitor.CheckAsync();
            RefreshIdleAvailability();
            if (DateOnly.FromDateTime(DateTime.UtcNow) != _listDay) await RefreshTodayAsync();
            RefreshElapsed();
        };
        _timer.Start();
        _tracking.StateChanged += () => Dispatcher.UIThread.Post(Refresh);

        Closing += (_, e) =>
        {
            if (!App.IsExiting)
            {
                e.Cancel = true;
                Hide();
            }
        };

        // Some window managers (e.g. Sway) activate the window even when asked not to. Avalonia then focuses the last
        // used control right after this event, and Space or Enter would press it.
        Activated += (_, _) =>
        {
            if (_justShownWithoutActivating) Dispatcher.UIThread.Post(() => FocusManager?.ClearFocus(), DispatcherPriority.Send);
        };

        Refresh();
    }

    public event Action? CanToggleChanged;

    // Stopping is always possible; starting needs a description.
    public bool CanToggle => _tracking.IsRunning || _tracking.IsIdle || TrackingService.CanStartWith(DescriptionBox.Text);

    public void ShowAndActivate()
    {
        ShowActivated = true;
        Show();
        Topmost = true;
        Activate();
    }

    // Leaves the keyboard focus where it is, so that keys pressed on return do not land in this window.
    public void ShowWithoutActivating()
    {
        if (IsVisible) return;
        ShowActivated = false;
        // Limited in time, so that a later click into the window keeps its focus.
        _justShownWithoutActivating = true;
        DispatcherTimer.RunOnce(() => _justShownWithoutActivating = false, TimeSpan.FromSeconds(1));
        Show();
    }

    public async Task ToggleAsync()
    {
        if (!_tracking.IsRunning && !_tracking.IsIdle)
        {
            _tracking.Start(DescriptionBox.Text ?? "");
            return;
        }

        // Right after waking from sleep, the time asleep has to be cut off before the session is closed.
        if (_tracking.IsRunning) await _idleMonitor.CheckAsync();
        await _tracking.StopAsync();
    }

    private void SetUpIdleTimeout(AppSettings settings)
    {
        IdleTimeoutBox.Minimum = 0;
        IdleTimeoutBox.Maximum = AppSettings.MaxIdleTimeoutMinutes;
        // NumericUpDown uses Convert for text to value and ConvertBack for value to text.
        IdleTimeoutBox.TextConverter = new FuncValueConverter<string?, decimal?>(
            text => text?.Trim() is not { } t ? null
                : t.Equals("Off", StringComparison.OrdinalIgnoreCase) ? 0
                : decimal.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null,
            v => v == 0 ? "Off" : v?.ToString("0", CultureInfo.InvariantCulture));
        IdleTimeoutBox.Value = settings.IdleTimeoutMinutes;
        IdleTimeoutBox.ValueChanged += (_, e) =>
        {
            if (e.NewValue is { } minutes) settings.IdleTimeoutMinutes = (int)minutes;
        };
        IdleTimeoutBox.LostFocus += (_, _) => IdleTimeoutBox.Value ??= settings.IdleTimeoutMinutes;
    }

    private void RefreshIdleAvailability()
    {
        var available = _idleMonitor.IsAvailable;
        IdleTimeoutBox.IsEnabled = available;
        IdleTimeoutLabel.Text = available ? "Idle timeout (min)" : "Idle timeout (not supported here)";
    }

    private void Refresh()
    {
        var running = _tracking.IsRunning;
        var active = running || _tracking.IsIdle;
        ToggleButton.Content = active ? "■" : "▶";
        ToggleButton.Background = active ? Red : Green;
        ToolTip.SetTip(ToggleButton, active ? "Stop" : "Start");
        DescriptionBox.IsReadOnly = active;

        var paused = _tracking.Current?.IsPaused == true;
        PauseButton.IsVisible = running;
        PauseButton.Content = paused ? "▶" : "⏸";
        PauseButton.Background = paused ? Green : Amber;
        ToolTip.SetTip(PauseButton, paused ? "Resume" : "Pause");

        DescriptionBox.Text = _tracking.Current?.Description ?? _tracking.IdleDescription ?? "";
        RefreshCanToggle();

        RefreshElapsed();
    }

    private void RefreshCanToggle()
    {
        ToggleButton.IsEnabled = CanToggle;
        CanToggleChanged?.Invoke();
    }

    private async Task RefreshTodayAsync()
    {
        _listDay = DateOnly.FromDateTime(DateTime.UtcNow);
        var entries = (await _store.GetByDateAsync(_listDay)).OrderBy(e => e.StartUtc).ToList();
        _savedToday = TimeSpan.FromTicks(entries.Sum(e => (e.EndUtc - e.StartUtc).Ticks));
        var total = _savedToday;
        RefreshElapsed();
        TodayExpander.Header = $"Today ({entries.Count}) – {(int)total.TotalHours:00}:{total.Minutes:00}:{total.Seconds:00}";

        TodayList.Items.Clear();
        if (entries.Count == 0)
        {
            TodayList.Items.Add(new TextBlock { Text = "No activity yet", Opacity = 0.6 });
            return;
        }

        foreach (var e in entries)
        {
            var span = e.EndUtc - e.StartUtc;
            TodayList.Items.Add(new TextBlock
            {
                Text = $"{e.StartUtc.ToLocalTime():HH:mm}–{e.EndUtc.ToLocalTime():HH:mm}  " +
                       $"({(int)span.TotalHours}h {span.Minutes:00}m)  {e.Description}",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2),
            });
        }
    }

    private void RefreshElapsed()
    {
        var now = DateTime.UtcNow;
        var elapsed = _tracking.Current?.ActiveElapsed(now) ?? TimeSpan.Zero;
        ElapsedText.Text = _tracking.IsIdle ? "Idle"
            : $"{(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
        var today = _savedToday + (_tracking.Current?.ActiveElapsedOn(_listDay, now) ?? TimeSpan.Zero);
        TotalText.Text = $"Today {(int)today.TotalHours:00}:{today.Minutes:00}";
    }
}
