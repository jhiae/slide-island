using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Interop;
using System.Windows.Threading;
using SlideIsland.App.Services;
using SlideIsland.Core;

namespace SlideIsland.App;

public enum StatusTone
{
    Idle,
    Auto,
    Trial,
    TimeUp,
}

public sealed record SettingsApplyResult(bool Success, IReadOnlyList<string> Errors, string? Warning)
{
    public static SettingsApplyResult Ok(string? warning = null) => new(true, [], warning);

    public static SettingsApplyResult Fail(IEnumerable<string> errors) => new(false, errors.ToList(), null);
}

/// <summary>
/// Owns the app lifecycle and the small state machine that ties presentation
/// detection, the countdown engine and the island together.
/// </summary>
public sealed class AppController : IDisposable
{
    private readonly AppArgs _args;
    private readonly SettingsStore _store;
    private readonly string? _startupWarning;
    private readonly PresentationMonitorService _monitorService = new();
    private readonly DispatcherTimer _pollTimer = new();
    private readonly DispatcherTimer _uiTimer = new();
    private AppSettings _settings;
    private OverlayWindow? _overlay;
    private SettingsWindow? _settingsWindow;
    private TrayService? _tray;
    private CountdownEngine? _engine;
    private SessionMode _mode = SessionMode.Idle;
    private PresentationInfo? _presentation;
    private AppSettings? _sessionSettings;
    private bool _userPositionedThisShow;
    private bool _isExiting;
    private bool _disposed;
    private DateTimeOffset _lastTopmostAt;
    private string _lastStatusKey = string.Empty;

    public AppController(AppArgs args, SettingsStore store, AppSettings settings, string? startupWarning)
    {
        _args = args;
        _store = store;
        _settings = settings;
        _startupWarning = startupWarning;
    }

    public event Action? StateChanged;

    public AppSettings CurrentSettings => _settings;

    public bool IsTrialRunning => _mode == SessionMode.Trial;

    public bool IsExiting => _isExiting;

    public SessionMode CurrentMode => _mode;

    public string DataDirectory => System.IO.Path.GetDirectoryName(_store.FilePath) ?? string.Empty;

    public void Initialize()
    {
        _overlay = new OverlayWindow();
        _overlay.OpenSettingsRequested += ShowSettings;
        _overlay.RestartRequested += RestartCurrentRound;
        _overlay.StopTrialRequested += StopTrial;
        _overlay.ExitRequested += RequestExit;
        _overlay.PositionCommitted += OnOverlayMoved;

        _settingsWindow = new SettingsWindow(this, _startupWarning);
        _tray = new TrayService(
            ShowSettings,
            ToggleTrialFromTray,
            RestartCurrentRound,
            RequestExit,
            () => IsTrialRunning,
            () => _engine is not null);

        _pollTimer.Interval = TimeSpan.FromMilliseconds(120);
        _pollTimer.Tick += PollTimer_Tick;
        _uiTimer.Interval = TimeSpan.FromMilliseconds(100);
        _uiTimer.Tick += UiTimer_Tick;
        _pollTimer.Start();
        _uiTimer.Start();
        UpdateStatus();

        Log.Info($"Controller initialized. dataDir={DataDirectory}; duration={_settings.DurationSeconds}s; alerts={_settings.Alerts.Count}");
    }

    public void ShowSettings()
    {
        if (_isExiting)
        {
            return;
        }

        _settingsWindow?.ShowForUser();
    }

    public SettingsApplyResult ApplySettings(AppSettings draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        draft.NormalizeNulls();

        // Position is owned by drag/reset operations so saving other fields from
        // the form can never overwrite a freshly dragged position.
        draft.PositionAnchor = _settings.PositionAnchor;
        draft.RelativeX = _settings.RelativeX;
        draft.RelativeY = _settings.RelativeY;
        draft.LastMonitorDevice = _settings.LastMonitorDevice;

        var errors = SettingsValidator.Validate(draft);
        if (errors.Count > 0)
        {
            return SettingsApplyResult.Fail(errors);
        }

        var previousAutoStart = _settings.AutoStartWithWindows;
        try
        {
            _store.Save(draft);
        }
        catch (Exception ex)
        {
            Log.Error("Could not save settings", ex);
            return SettingsApplyResult.Fail([$"无法保存设置：{ex.Message}"]);
        }

        _settings = draft.Clone();
        string? warning = null;
        if (previousAutoStart != _settings.AutoStartWithWindows)
        {
            if (!AutoStartService.TrySet(_settings.AutoStartWithWindows, out var autoStartError))
            {
                _settings.AutoStartWithWindows = previousAutoStart;
                try
                {
                    _store.Save(_settings);
                }
                catch (Exception ex)
                {
                    Log.Error("Could not restore settings after auto-start failure", ex);
                }

                warning = $"设置已保存，但开机自动启动设置失败：{autoStartError}";
                Log.Warn(warning);
            }
            else
            {
                Log.Info($"Auto-start {( _settings.AutoStartWithWindows ? "enabled" : "disabled")}.");
            }
        }

        Log.Info($"Settings saved: duration={_settings.DurationSeconds}s; alerts={_settings.Alerts.Count}; sound={_settings.SoundMode}; scale={_settings.OverlayScale:0.00}; follow={_settings.FollowPresentationScreen}");
        return SettingsApplyResult.Ok(warning);
    }

    public SettingsApplyResult StartTrialFromDraft(AppSettings draft)
    {
        var result = ApplySettings(draft);
        if (!result.Success)
        {
            return result;
        }

        if (_mode == SessionMode.Trial)
        {
            EndCurrentSession();
        }

        StartTrial();
        return result;
    }

    public void ToggleTrialFromTray()
    {
        if (_mode == SessionMode.Trial)
        {
            StopTrial();
        }
        else
        {
            StartTrial();
        }
    }

    public void StartTrial()
    {
        if (_isExiting || _mode == SessionMode.Trial)
        {
            return;
        }

        if (_mode == SessionMode.Auto)
        {
            EndCurrentSession();
        }

        try
        {
            StartSession(SessionMode.Trial, presentation: null);
        }
        catch (Exception ex)
        {
            Log.Error("Could not start trial", ex);
            EndCurrentSession();
        }
    }

    public void StopTrial()
    {
        if (_mode == SessionMode.Trial)
        {
            EndCurrentSession();
        }
    }

    public void RestartCurrentRound()
    {
        if (_engine is null || _overlay is null || _isExiting)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        _engine.Start(now);
        _overlay.StopFlash();
        _overlay.Pulse();
        _lastTopmostAt = DateTimeOffset.MinValue;
        Log.Info("Round restarted.");
        UpdateStatus(now: now);
    }

    /// <summary>Restores top-centre placement and repositions a visible island immediately.</summary>
    public bool ResetOverlayPosition()
    {
        _settings.PositionAnchor = OverlayAnchor.TopCenter;
        _settings.RelativeX = 0.5;
        _settings.RelativeY = 0.06;
        if (_sessionSettings is not null)
        {
            _sessionSettings.PositionAnchor = OverlayAnchor.TopCenter;
            _sessionSettings.RelativeX = 0.5;
            _sessionSettings.RelativeY = 0.06;
        }

        _userPositionedThisShow = false;
        try
        {
            _store.Save(_settings);
        }
        catch (Exception ex)
        {
            Log.Error("Could not save reset position", ex);
            return false;
        }

        if (_engine is not null && _overlay is not null && _sessionSettings is not null)
        {
            try
            {
                var target = ChooseTargetMonitor(_mode, _presentation);
                PlaceOverlay(target, _sessionSettings);
            }
            catch (Exception ex)
            {
                Log.Error("Could not reposition island after reset", ex);
            }
        }

        Log.Info("Overlay position reset to top-centre.");
        return true;
    }

    public void PrepareForExit()
    {
        _isExiting = true;
        _pollTimer.Stop();
        _uiTimer.Stop();
    }

    public void RequestExit()
    {
        if (_isExiting)
        {
            return;
        }

        PrepareForExit();
        Log.Info("Exit requested.");
        try
        {
            _tray?.Dispose();
            _tray = null;
        }
        catch (Exception ex)
        {
            Log.Error("Tray cleanup failed", ex);
        }

        try
        {
            if (_engine is not null)
            {
                _engine.Notified -= Engine_Notified;
                _engine.Stop();
                _engine = null;
            }

            _mode = SessionMode.Idle;
            _overlay?.Close();
            _settingsWindow?.Close();
        }
        catch (Exception ex)
        {
            Log.Error("Window cleanup failed", ex);
        }

        System.Windows.Application.Current?.Shutdown();
    }

    private void PollTimer_Tick(object? sender, EventArgs e)
    {
        if (_isExiting)
        {
            return;
        }

        try
        {
            var previous = _monitorService.Active;
            _monitorService.Poll(DateTimeOffset.UtcNow);
            var current = _monitorService.Active;

            if (_mode == SessionMode.Idle)
            {
                if (current is not null)
                {
                    StartSession(SessionMode.Auto, current);
                }

                return;
            }

            if (_mode != SessionMode.Auto)
            {
                // Manual trial mode intentionally ignores the presentation detector.
                return;
            }

            if (current is null)
            {
                EndCurrentSession();
                return;
            }

            _presentation = current;
            var monitorChanged =
                previous is null ||
                previous.WindowHandle != current.WindowHandle ||
                !string.Equals(previous.Monitor.DeviceName, current.Monitor.DeviceName, StringComparison.Ordinal);
            if (monitorChanged &&
                !_userPositionedThisShow &&
                _sessionSettings is { FollowPresentationScreen: true })
            {
                var target = ChooseTargetMonitor(SessionMode.Auto, current);
                PlaceOverlay(target, _sessionSettings);
                Log.Info($"Overlay followed presentation to {target.DeviceName}.");
            }
        }
        catch (Exception ex)
        {
            Log.Error("Presentation polling failed", ex);
        }
    }

    private void StartSession(SessionMode mode, PresentationInfo? presentation)
    {
        if (_overlay is null)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        _sessionSettings = _settings.Clone();
        _mode = mode;
        _presentation = presentation;
        _userPositionedThisShow = false;
        _lastTopmostAt = DateTimeOffset.MinValue;

        _engine = new CountdownEngine(_sessionSettings.DurationSeconds, _sessionSettings.Alerts);
        _engine.Notified += Engine_Notified;
        _engine.Start(now);

        _overlay.PrepareSession(mode, _sessionSettings.OverlayScale);
        try
        {
            var monitor = ChooseTargetMonitor(mode, presentation);
            PlaceOverlay(monitor, _sessionSettings);
            _overlay.FadeIn();
        }
        catch
        {
            DetachEngine();
            _overlay.HideOverlay();
            _mode = SessionMode.Idle;
            _presentation = null;
            _sessionSettings = null;
            throw;
        }

        if (mode == SessionMode.Auto)
        {
            if (_presentation is not null)
            {
                Log.Info($"Presentation session started: {_presentation.SourceDisplayName}; process={_presentation.ProcessName}; class={_presentation.ClassName}; monitor={_presentation.Monitor.DeviceName}; hwnd=0x{_presentation.WindowHandle.ToInt64():X}");
            }

            if (_settingsWindow is { IsVisible: true })
            {
                _settingsWindow.Hide();
            }
        }
        else
        {
            Log.Info($"Trial session started: duration={_sessionSettings.DurationSeconds}s; alerts={_sessionSettings.Alerts.Count}");
        }

        StateChanged?.Invoke();
        UpdateStatus(now: now);
    }

    private void EndCurrentSession()
    {
        var endedMode = _mode;
        if (_engine is null && _mode == SessionMode.Idle)
        {
            return;
        }

        DetachEngine();
        _overlay?.HideOverlay();
        _mode = SessionMode.Idle;
        _presentation = null;
        _sessionSettings = null;
        _userPositionedThisShow = false;

        if (endedMode != SessionMode.Idle)
        {
            Log.Info(endedMode == SessionMode.Auto
                ? "Presentation session ended; countdown reset and overlay hidden."
                : "Trial session stopped; countdown reset.");
        }

        StateChanged?.Invoke();
        UpdateStatus();
    }

    private void DetachEngine()
    {
        if (_engine is not null)
        {
            _engine.Notified -= Engine_Notified;
            _engine.Stop();
            _engine = null;
        }
    }

    private void UiTimer_Tick(object? sender, EventArgs e)
    {
        if (_isExiting)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        if (_engine is null || _overlay is null)
        {
            UpdateStatus(now: now);
            return;
        }

        try
        {
            var snapshot = _engine.Tick(now);
            _overlay.Render(snapshot);
            if ((now - _lastTopmostAt).TotalMilliseconds >= 500 &&
                _settingsWindow is not { IsVisible: true })
            {
                _overlay.EnsureTopmost();
                _lastTopmostAt = now;
            }

            UpdateStatus(snapshot, now);
        }
        catch (Exception ex)
        {
            Log.Error("Countdown UI update failed", ex);
        }
    }

    private void Engine_Notified(CountdownNotification notification)
    {
        var now = DateTimeOffset.UtcNow;
        if (notification.Kind == CountdownEventKind.Alert)
        {
            _overlay?.FlashAlert(final: false);
            Log.Info($"Alert: {notification.Message}");
            PlayNotificationSound(final: false);
        }
        else
        {
            // Render once before flashing so the final red base colour is already
            // in place when the warning-light animation ends.
            if (_engine is not null && _overlay is not null)
            {
                _overlay.Render(_engine.GetSnapshot(now));
            }

            _overlay?.FlashAlert(final: true);
            Log.Info("Countdown completed.");
            PlayNotificationSound(final: true);
        }
    }

    private void PlayNotificationSound(bool final)
    {
        var session = _sessionSettings;
        if (session is null || session.SoundMode == AlertSoundMode.Silent)
        {
            return;
        }

        if (!SoundService.Play(session.SoundMode, session.CustomSoundPath, final, DataDirectory))
        {
            Log.Warn($"Could not play reminder sound (mode={session.SoundMode}, final={final}, path={session.CustomSoundPath}).");
        }
    }

    private void OnOverlayMoved(double relativeX, double relativeY, string monitorDevice)
    {
        _settings.PositionAnchor = OverlayAnchor.Custom;
        _settings.RelativeX = Math.Clamp(relativeX, 0, 1);
        _settings.RelativeY = Math.Clamp(relativeY, 0, 1);
        _settings.LastMonitorDevice = monitorDevice;

        if (_sessionSettings is not null)
        {
            _sessionSettings.PositionAnchor = OverlayAnchor.Custom;
            _sessionSettings.RelativeX = _settings.RelativeX;
            _sessionSettings.RelativeY = _settings.RelativeY;
            _sessionSettings.LastMonitorDevice = monitorDevice;
        }

        _userPositionedThisShow = true;
        try
        {
            _store.Save(_settings);
            Log.Info($"Overlay moved: monitor={monitorDevice}; x={_settings.RelativeX:0.000}; y={_settings.RelativeY:0.000}");
        }
        catch (Exception ex)
        {
            Log.Error("Could not save dragged overlay position", ex);
        }
    }

    private MonitorInfo ChooseTargetMonitor(SessionMode mode, PresentationInfo? presentation)
    {
        IReadOnlyList<MonitorInfo> monitors;
        try
        {
            monitors = MonitorService.GetMonitors();
        }
        catch
        {
            monitors = [];
        }

        MonitorInfo? primary = monitors.Count > 0 ? MonitorService.Primary(monitors) : null;
        primary ??= presentation?.Monitor ?? new MonitorInfo(
            @"\\.\DISPLAY1",
            0,
            0,
            Math.Max(800, NativeMethods.GetSystemMetrics(0)),
            Math.Max(600, NativeMethods.GetSystemMetrics(1)),
            IsPrimary: true);

        if (mode == SessionMode.Auto && presentation is not null && _sessionSettings?.FollowPresentationScreen == true)
        {
            return presentation.Monitor;
        }

        if (mode == SessionMode.Trial || _sessionSettings?.FollowPresentationScreen == false)
        {
            var saved = MonitorService.FindByDevice(monitors, _settings.LastMonitorDevice);
            if (saved is not null)
            {
                return saved;
            }
        }

        return primary;
    }

    private void PlaceOverlay(MonitorInfo monitor, AppSettings settings)
    {
        if (_overlay is null)
        {
            return;
        }

        var handle = new WindowInteropHelper(_overlay).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        OverlayPositioner.PlaceWindow(handle, monitor, settings);
    }

    private void UpdateStatus(CountdownSnapshot? snapshot = null, DateTimeOffset? now = null)
    {
        if (_settingsWindow is null)
        {
            return;
        }

        var nowUtc = now ?? DateTimeOffset.UtcNow;
        string title;
        string detail;
        StatusTone tone;

        if (_mode == SessionMode.Idle)
        {
            title = "等待放映";
            detail = "开始 PowerPoint 或 WPS 放映后，倒计时会自动出现。";
            tone = StatusTone.Idle;
        }
        else if (_mode == SessionMode.Auto)
        {
            var current = snapshot ?? _engine?.GetSnapshot(nowUtc);
            var completed = current?.Phase == TimerPhase.Completed;
            title = completed
                ? "放映中 · 时间到"
                : $"放映中 · 剩余 {CountdownFormat.Clock(current?.Remaining ?? TimeSpan.Zero)}";
            detail = $"{_presentation?.SourceDisplayName ?? "幻灯片"} · 已自动启动";
            tone = completed ? StatusTone.TimeUp : StatusTone.Auto;
        }
        else
        {
            var current = snapshot ?? _engine?.GetSnapshot(nowUtc);
            var completed = current?.Phase == TimerPhase.Completed;
            title = completed
                ? "试运行 · 时间到"
                : $"试运行中 · 剩余 {CountdownFormat.Clock(current?.Remaining ?? TimeSpan.Zero)}";
            detail = "手动试运行 · 可拖动悬浮岛";
            tone = completed ? StatusTone.TimeUp : StatusTone.Trial;
        }

        var key = $"{title}\u001f{detail}\u001f{tone}";
        if (string.Equals(_lastStatusKey, key, StringComparison.Ordinal))
        {
            return;
        }

        _lastStatusKey = key;
        _settingsWindow.SetStatus(title, detail, tone);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        PrepareForExit();
        try
        {
            _engine?.Notified -= Engine_Notified;
            _engine?.Stop();
        }
        catch
        {
            // Best effort during shutdown.
        }

        _engine = null;
        try
        {
            _tray?.Dispose();
        }
        catch
        {
            // Best effort during shutdown.
        }

        _tray = null;
        try
        {
            _overlay?.Close();
        }
        catch
        {
            // Best effort during shutdown.
        }

        try
        {
            _settingsWindow?.Close();
        }
        catch
        {
            // Best effort during shutdown.
        }

        _overlay = null;
        _settingsWindow = null;
    }
}
