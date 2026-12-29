using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using SlideIsland.App.Services;
using SlideIsland.Core;

namespace SlideIsland.App;

public partial class SettingsWindow : Window
{
    private enum MessageTone
    {
        Success,
        Error,
        Warning,
    }

    private readonly AppController _controller;
    private readonly ObservableCollection<AlertRowViewModel> _alerts = [];
    private readonly string? _startupWarning;
    private readonly DispatcherTimer _recordingTimer = new();
    private readonly Stopwatch _recordingStopwatch = new();
    private AudioRecorder? _recorder;
    private string _customSoundPath = string.Empty;
    private double _overlayScale = 1.0;
    private bool _recording;
    private bool _loading;
    private bool _ready;
    private bool _dirty;
    private bool _positioned;
    private bool _startupWarningShown;

    public SettingsWindow(AppController controller, string? startupWarning)
    {
        _controller = controller;
        _startupWarning = startupWarning;
        InitializeComponent();
        SoundModeCombo.ItemsSource = new[] { "静音", "系统提示音", "自定义声音" };
        AlertsItems.ItemsSource = _alerts;
        _recordingTimer.Interval = TimeSpan.FromMilliseconds(200);
        _recordingTimer.Tick += RecordingTimer_Tick;
        _ready = true;
        LoadFromSettings(_controller.CurrentSettings);
        _controller.StateChanged += Controller_StateChanged;
    }

    public void ShowForUser()
    {
        if (!_ready)
        {
            return;
        }

        if (!_dirty)
        {
            LoadFromSettings(_controller.CurrentSettings);
        }
        else
        {
            RefreshTrialButton();
        }

        if (!_positioned)
        {
            CenterOnWorkArea();
        }

        if (!IsVisible)
        {
            Show();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Topmost = true;
        Activate();
        ShowStartupWarningIfNeeded();
    }

    private void Controller_StateChanged()
    {
        RefreshTrialButton();
    }

    public void SetStatus(string title, string detail, StatusTone tone)
    {
        if (StatusTitleText is null)
        {
            return;
        }

        if (!string.Equals(StatusTitleText.Text, title, StringComparison.Ordinal))
        {
            StatusTitleText.Text = title;
        }

        if (!string.Equals(StatusDetailText.Text, detail, StringComparison.Ordinal))
        {
            StatusDetailText.Text = detail;
        }

        StatusDot.Fill = tone switch
        {
            StatusTone.Auto => (Brush)FindResource("Accent"),
            StatusTone.Trial => (Brush)FindResource("WarningBrush"),
            StatusTone.TimeUp => (Brush)FindResource("DangerBrush"),
            _ => (Brush)FindResource("IdleBrush"),
        };
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_positioned)
        {
            CenterOnWorkArea();
        }
    }

    private void CenterOnWorkArea()
    {
        var workArea = SystemParameters.WorkArea;
        Width = Math.Min(960, Math.Max(660, workArea.Width - 16));
        Height = Math.Min(740, Math.Max(460, workArea.Height - 24));
        Left = workArea.Left + Math.Max(0, (workArea.Width - Width) / 2);
        Top = workArea.Top + Math.Max(0, (workArea.Height - Height) / 2);
        _positioned = true;
    }

    private void LoadFromSettings(AppSettings settings)
    {
        _loading = true;
        try
        {
            ClearRows();
            DurationMinutesBox.Text = (settings.DurationSeconds / 60).ToString();
            DurationSecondsBox.Text = (settings.DurationSeconds % 60).ToString();
            foreach (var rule in settings.Alerts)
            {
                AddRow(rule);
            }

            _customSoundPath = settings.CustomSoundPath ?? string.Empty;
            _overlayScale = Math.Clamp(
                settings.OverlayScale,
                SettingsValidator.MinOverlayScale,
                SettingsValidator.MaxOverlayScale);
            SoundModeCombo.SelectedIndex = settings.SoundMode switch
            {
                AlertSoundMode.Silent => 0,
                AlertSoundMode.Custom => 2,
                _ => 1,
            };
            FollowCheck.IsChecked = settings.FollowPresentationScreen;
            AutoStartCheck.IsChecked = settings.AutoStartWithWindows;
            UpdateAlertsEmptyState();
            UpdatePreviewDuration();
            UpdateSizeDisplay();
            UpdateSoundHint();
            SetMessage(string.Empty, MessageTone.Success);
            _dirty = false;
        }
        finally
        {
            _loading = false;
        }

        RefreshTrialButton();
    }

    private void ClearRows()
    {
        foreach (var row in _alerts)
        {
            row.PropertyChanged -= AlertRow_PropertyChanged;
        }

        _alerts.Clear();
    }

    private void AddRow(AlertRule rule)
    {
        var row = AlertRowViewModel.FromRule(rule);
        row.PropertyChanged += AlertRow_PropertyChanged;
        _alerts.Add(row);
    }

    private void AlertRow_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        MarkDirty();
    }

    private void UpdateAlertsEmptyState()
    {
        EmptyAlertsPanel.Visibility = _alerts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void MarkDirty()
    {
        if (_loading)
        {
            return;
        }

        _dirty = true;
        SetMessage(string.Empty, MessageTone.Success);
    }

    private void RefreshTrialButton()
    {
        if (TrialButton is null)
        {
            return;
        }

        TrialButton.Content = _controller.IsTrialRunning ? "停止试运行" : "开始试运行";
    }

    private void ShowStartupWarningIfNeeded()
    {
        if (_startupWarningShown || string.IsNullOrWhiteSpace(_startupWarning))
        {
            return;
        }

        _startupWarningShown = true;
        SetMessage(_startupWarning, MessageTone.Warning);
    }

    private void SetMessage(string text, MessageTone tone)
    {
        ValidationText.Text = text;
        ValidationText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        ValidationText.Foreground = tone switch
        {
            MessageTone.Error => (Brush)FindResource("DangerBrush"),
            MessageTone.Warning => (Brush)FindResource("WarningBrush"),
            _ => (Brush)FindResource("Accent"),
        };
    }

    private void ShowErrors(IReadOnlyList<string> errors)
    {
        if (errors.Count == 0)
        {
            return;
        }

        if (errors.Count == 1)
        {
            SetMessage(errors[0], MessageTone.Error);
            return;
        }

        var lines = new List<string> { $"还有 {errors.Count} 处需要修正：" };
        foreach (var error in errors)
        {
            lines.Add("• " + error);
        }

        SetMessage(string.Join("\n", lines), MessageTone.Error);
    }

    private AppSettings? BuildDraft(out List<string> errors)
    {
        errors = [];
        var draft = _controller.CurrentSettings.Clone();
        var durationValid = true;

        if (!int.TryParse(DurationMinutesBox.Text.Trim(), out var minutes) || minutes < 0)
        {
            errors.Add("分钟请输入 0–720 的整数。");
            durationValid = false;
        }

        if (!int.TryParse(DurationSecondsBox.Text.Trim(), out var seconds) || seconds < 0 || seconds > 59)
        {
            errors.Add("秒数请输入 0–59 的整数。");
            durationValid = false;
        }

        if (durationValid)
        {
            var total = minutes * 60L + seconds;
            if (total < SettingsValidator.MinDurationSeconds || total > SettingsValidator.MaxDurationSeconds)
            {
                errors.Add("倒计时时长需在 5 秒到 12 小时之间。");
                durationValid = false;
            }
            else
            {
                draft.DurationSeconds = (int)total;
            }
        }

        var rules = new List<AlertRule>();
        for (var index = 0; index < _alerts.Count; index++)
        {
            var row = _alerts[index];
            var number = index + 1;
            if (!int.TryParse(row.OffsetText?.Trim(), out var value) || value <= 0)
            {
                errors.Add($"第 {number} 条提醒的数值请输入正整数。");
                continue;
            }

            if (row.UnitIndex is not (0 or 1) || row.TriggerIndex is not (0 or 1))
            {
                errors.Add($"第 {number} 条提醒的选项无效。");
                continue;
            }

            var offset = row.UnitIndex == 0 ? value * 60L : value;
            if (offset > SettingsValidator.MaxDurationSeconds)
            {
                errors.Add($"第 {number} 条提醒的间隔过长。");
                continue;
            }

            rules.Add(new AlertRule
            {
                Trigger = row.TriggerIndex == 1 ? AlertTrigger.AfterStart : AlertTrigger.BeforeEnd,
                OffsetSeconds = (int)offset,
                Message = string.Empty,
            });
        }

        draft.Alerts = rules;
        var soundMode = SoundModeCombo.SelectedIndex switch
        {
            0 => AlertSoundMode.Silent,
            2 => AlertSoundMode.Custom,
            _ => AlertSoundMode.System,
        };
        draft.SoundMode = soundMode;
        draft.SoundEnabled = soundMode != AlertSoundMode.Silent;
        draft.CustomSoundPath = _customSoundPath ?? string.Empty;
        draft.OverlayScale = _overlayScale;
        if (soundMode == AlertSoundMode.Custom)
        {
            var resolved = SoundService.ResolvePath(_customSoundPath, _controller.DataDirectory);
            if (string.IsNullOrWhiteSpace(_customSoundPath) || resolved is null || !File.Exists(resolved))
            {
                errors.Add("自定义提示音文件不存在，请先点击“录音”或“选择 WAV…”。");
            }
        }

        draft.FollowPresentationScreen = FollowCheck.IsChecked == true;
        draft.AutoStartWithWindows = AutoStartCheck.IsChecked == true;

        if (errors.Count == 0 && durationValid)
        {
            errors.AddRange(SettingsValidator.Validate(draft));
        }

        if (errors.Count > 0)
        {
            return null;
        }

        return draft;
    }

    private void AddAlert_Click(object sender, RoutedEventArgs e)
    {
        if (_alerts.Count >= SettingsValidator.MaxAlertCount)
        {
            SetMessage($"最多添加 {SettingsValidator.MaxAlertCount} 条提醒。", MessageTone.Warning);
            return;
        }

        var row = new AlertRowViewModel
        {
            TriggerIndex = 0,
            OffsetText = "1",
            UnitIndex = 0,
            Message = string.Empty,
        };
        row.PropertyChanged += AlertRow_PropertyChanged;
        _alerts.Add(row);
        UpdateAlertsEmptyState();
        MarkDirty();
    }

    private void RemoveAlert_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: AlertRowViewModel row })
        {
            row.PropertyChanged -= AlertRow_PropertyChanged;
            _alerts.Remove(row);
            UpdateAlertsEmptyState();
            MarkDirty();
        }
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (_recording)
        {
            SetMessage("正在录音，请先点击“停止并保存”或“取消”。", MessageTone.Warning);
            return;
        }

        var draft = BuildDraft(out var errors);
        if (draft is null)
        {
            ShowErrors(errors);
            return;
        }

        var result = _controller.ApplySettings(draft);
        if (!result.Success)
        {
            ShowErrors(result.Errors);
            return;
        }

        _dirty = false;
        SyncAutoStartCheckbox();
        if (!string.IsNullOrEmpty(result.Warning))
        {
            SetMessage(result.Warning, MessageTone.Warning);
        }
        else
        {
            SetMessage("已保存，将在下一次放映或试运行开始时生效。", MessageTone.Success);
        }
    }

    private void TrialButton_Click(object sender, RoutedEventArgs e)
    {
        if (_controller.IsTrialRunning)
        {
            _controller.StopTrial();
            RefreshTrialButton();
            SetMessage("试运行已停止。", MessageTone.Success);
            return;
        }

        if (_recording)
        {
            SetMessage("正在录音，请先点击“停止并保存”或“取消”。", MessageTone.Warning);
            return;
        }

        var draft = BuildDraft(out var errors);
        if (draft is null)
        {
            ShowErrors(errors);
            return;
        }

        var result = _controller.StartTrialFromDraft(draft);
        if (!result.Success)
        {
            ShowErrors(result.Errors);
            return;
        }

        _dirty = false;
        SyncAutoStartCheckbox();
        RefreshTrialButton();
        if (!string.IsNullOrEmpty(result.Warning))
        {
            SetMessage(result.Warning, MessageTone.Warning);
        }
        else
        {
            SetMessage("试运行已开始，可在屏幕上拖动悬浮岛。", MessageTone.Success);
        }
    }

    private void SyncAutoStartCheckbox()
    {
        _loading = true;
        try
        {
            AutoStartCheck.IsChecked = _controller.CurrentSettings.AutoStartWithWindows;
        }
        finally
        {
            _loading = false;
        }
    }

    private void ResetPosition_Click(object sender, RoutedEventArgs e)
    {
        if (_controller.ResetOverlayPosition())
        {
            SetMessage("已恢复顶部居中。", MessageTone.Success);
        }
        else
        {
            SetMessage("无法保存位置设置，请查看日志。", MessageTone.Error);
        }
    }

    private void DurationInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading || !_ready)
        {
            return;
        }

        MarkDirty();
        UpdatePreviewDuration();
    }

    private void UpdatePreviewDuration()
    {
        if (!_ready)
        {
            return;
        }

        if (int.TryParse(DurationMinutesBox.Text.Trim(), out var minutes) &&
            int.TryParse(DurationSecondsBox.Text.Trim(), out var seconds) &&
            minutes >= 0 && seconds is >= 0 and <= 59)
        {
            var total = minutes * 60L + seconds;
            if (total is >= SettingsValidator.MinDurationSeconds and <= SettingsValidator.MaxDurationSeconds)
            {
                PreviewTimeText.Text = CountdownFormat.Clock(TimeSpan.FromSeconds(total));
                return;
            }
        }

        PreviewTimeText.Text = "--:--";
    }

    private void DurationPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && int.TryParse(tag, out var totalSeconds) && totalSeconds >= 0)
        {
            _loading = true;
            try
            {
                DurationMinutesBox.Text = (totalSeconds / 60).ToString();
                DurationSecondsBox.Text = (totalSeconds % 60).ToString();
            }
            finally
            {
                _loading = false;
            }

            MarkDirty();
            UpdatePreviewDuration();
        }
    }

    private void FormToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || !_ready)
        {
            return;
        }

        MarkDirty();
    }

    private void Window_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (e.OriginalSource is TextBox { Tag: "Numeric" } && e.Text.Any(character => !char.IsDigit(character)))
        {
            e.Handled = true;
        }
    }

    private AlertSoundMode SelectedSoundMode => SoundModeCombo.SelectedIndex switch
    {
        0 => AlertSoundMode.Silent,
        2 => AlertSoundMode.Custom,
        _ => AlertSoundMode.System,
    };

    private void SoundModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || !_ready)
        {
            return;
        }

        UpdateSoundHint();
        MarkDirty();
    }

    private void UpdateSoundHint()
    {
        if (SoundHintText is null)
        {
            return;
        }

        switch (SoundModeCombo.SelectedIndex)
        {
            case 0:
                SoundHintText.Text = "静音：到达提醒时间时只闪动，不播放声音。";
                break;
            case 2:
            {
                var resolved = SoundService.ResolvePath(_customSoundPath, _controller.DataDirectory);
                if (string.IsNullOrWhiteSpace(_customSoundPath))
                {
                    SoundHintText.Text = "还没有自定义声音，请点击“录音”或“选择 WAV…”。";
                }
                else if (resolved is null || !File.Exists(resolved))
                {
                    SoundHintText.Text = $"自定义声音文件不存在：{_customSoundPath}。请重新录音或选择 WAV。";
                }
                else
                {
                    SoundHintText.Text = $"使用自定义声音：{Path.GetFileName(resolved)}。可点击“试听”或重新录音。";
                }

                break;
            }
            default:
                SoundHintText.Text = "使用 Windows 系统提示音；可点击“试听”。";
                break;
        }
    }

    private void PreviewSound_Click(object sender, RoutedEventArgs e)
    {
        if (_recording)
        {
            return;
        }

        var mode = SelectedSoundMode;
        if (mode == AlertSoundMode.Silent)
        {
            SetMessage("当前为静音，提醒时只会闪动。", MessageTone.Warning);
            return;
        }

        if (mode == AlertSoundMode.Custom)
        {
            var resolved = SoundService.ResolvePath(_customSoundPath, _controller.DataDirectory);
            if (resolved is null || !File.Exists(resolved))
            {
                SetMessage("还没有可用的自定义声音，请先点击“录音”或“选择 WAV…”。", MessageTone.Warning);
                return;
            }
        }

        SoundService.Stop();
        if (SoundService.Play(mode, _customSoundPath, final: false, _controller.DataDirectory))
        {
            SetMessage("正在试听当前提醒声音。", MessageTone.Success);
        }
        else
        {
            SetMessage("无法播放这段声音，请确认它是有效的 WAV 文件。", MessageTone.Error);
        }
    }

    private void ChooseSound_Click(object sender, RoutedEventArgs e)
    {
        if (_recording)
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "选择提醒声音（WAV）",
            Filter = "WAV 音频 (*.wav)|*.wav",
            CheckFileExists = true,
            Multiselect = false,
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            if (!string.Equals(Path.GetExtension(dialog.FileName), ".wav", StringComparison.OrdinalIgnoreCase))
            {
                SetMessage("请选择 .wav 格式的音频文件。", MessageTone.Error);
                return;
            }

            var destination = Path.Combine(_controller.DataDirectory, "custom-alert.wav");
            if (!string.Equals(
                    Path.GetFullPath(dialog.FileName),
                    Path.GetFullPath(destination),
                    StringComparison.OrdinalIgnoreCase))
            {
                Directory.CreateDirectory(_controller.DataDirectory);
                File.Copy(dialog.FileName, destination, overwrite: true);
            }

            _customSoundPath = "custom-alert.wav";
            _loading = true;
            try
            {
                SoundModeCombo.SelectedIndex = 2;
            }
            finally
            {
                _loading = false;
            }

            UpdateSoundHint();
            MarkDirty();
            SetMessage("已选择 WAV 文件并设为提醒声音。", MessageTone.Success);
        }
        catch (Exception ex)
        {
            SetMessage("无法使用这个音频文件：" + ex.Message, MessageTone.Error);
        }
    }

    private void RecordButton_Click(object sender, RoutedEventArgs e)
    {
        if (_recording)
        {
            return;
        }

        SoundService.Stop();
        _recorder?.Dispose();
        var recorder = new AudioRecorder();
        if (!recorder.Start(out var error))
        {
            recorder.Dispose();
            SetMessage($"无法开始录音：{error} 你仍然可以选择已有的 WAV 文件。", MessageTone.Error);
            return;
        }

        _recorder = recorder;
        _recording = true;
        _recordingStopwatch.Restart();
        RecordingStatusText.Text = "正在录音… 00:00 / 最长 20 秒";
        RecordingPanel.Visibility = Visibility.Visible;
        SoundModeCombo.IsEnabled = false;
        PreviewSoundButton.IsEnabled = false;
        RecordButton.IsEnabled = false;
        ChooseSoundButton.IsEnabled = false;
        _recordingTimer.Start();
        SetMessage("正在录音，请说话；点击“停止并保存”结束。", MessageTone.Warning);
    }

    private void RecordingTimer_Tick(object? sender, EventArgs e)
    {
        if (!_recording)
        {
            return;
        }

        var elapsed = _recordingStopwatch.Elapsed;
        RecordingStatusText.Text = $"正在录音… {elapsed.ToString(@"mm\:ss")} / 最长 20 秒";
        if (elapsed.TotalSeconds >= 20)
        {
            StopRecordingAndSave();
        }
    }

    private void StopRecordingButton_Click(object sender, RoutedEventArgs e)
    {
        StopRecordingAndSave();
    }

    private void StopRecordingAndSave()
    {
        if (!_recording || _recorder is null)
        {
            return;
        }

        var elapsed = _recordingStopwatch.Elapsed;
        var destination = Path.Combine(_controller.DataDirectory, "custom-alert.wav");
        var saved = _recorder.StopAndSave(destination, out var error);
        EndRecordingUi();
        if (saved)
        {
            _customSoundPath = "custom-alert.wav";
            _loading = true;
            try
            {
                SoundModeCombo.SelectedIndex = 2;
            }
            finally
            {
                _loading = false;
            }

            UpdateSoundHint();
            MarkDirty();
            SetMessage($"录音已保存（约 {(int)Math.Round(elapsed.TotalSeconds)} 秒），并已设为提醒声音。", MessageTone.Success);
            SoundService.Play(AlertSoundMode.Custom, _customSoundPath, final: false, _controller.DataDirectory);
        }
        else
        {
            UpdateSoundHint();
            SetMessage("录音保存失败：" + error, MessageTone.Error);
        }
    }

    private void CancelRecordingButton_Click(object sender, RoutedEventArgs e)
    {
        CancelRecordingInternal(silent: false);
    }

    private void CancelRecordingInternal(bool silent)
    {
        if (!_recording)
        {
            return;
        }

        _recorder?.Cancel();
        EndRecordingUi();
        UpdateSoundHint();
        if (!silent)
        {
            SetMessage("已取消录音。", MessageTone.Success);
        }
    }

    private void EndRecordingUi()
    {
        _recordingTimer.Stop();
        _recording = false;
        _recordingStopwatch.Reset();
        RecordingPanel.Visibility = Visibility.Collapsed;
        SoundModeCombo.IsEnabled = true;
        PreviewSoundButton.IsEnabled = true;
        RecordButton.IsEnabled = true;
        ChooseSoundButton.IsEnabled = true;
        _recorder?.Dispose();
        _recorder = null;
    }

    private void SizeMinus_Click(object sender, RoutedEventArgs e) => ChangeOverlayScale(-0.1);

    private void SizePlus_Click(object sender, RoutedEventArgs e) => ChangeOverlayScale(0.1);

    private void ChangeOverlayScale(double delta)
    {
        if (_loading || !_ready)
        {
            return;
        }

        var next = Math.Clamp(
            Math.Round((_overlayScale + delta) / 0.1) * 0.1,
            SettingsValidator.MinOverlayScale,
            SettingsValidator.MaxOverlayScale);
        if (Math.Abs(next - _overlayScale) < 0.001)
        {
            return;
        }

        _overlayScale = Math.Round(next, 2);
        UpdateSizeDisplay();
        MarkDirty();
    }

    private void UpdateSizeDisplay()
    {
        if (SizeValueText is null)
        {
            return;
        }

        SizeValueText.Text = $"{(int)Math.Round(_overlayScale * 100)}%";
        SizeMinusButton.IsEnabled = _overlayScale > SettingsValidator.MinOverlayScale + 0.001;
        SizePlusButton.IsEnabled = _overlayScale < SettingsValidator.MaxOverlayScale - 0.001;
    }

    private void Chrome_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        // Do not steal clicks from the close button and other controls in a chrome area.
        for (var source = e.OriginalSource as DependencyObject;
             source is Visual;
             source = VisualTreeHelper.GetParent(source))
        {
            if (source is System.Windows.Controls.Primitives.ButtonBase)
            {
                return;
            }
        }

        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        NativeMethods.ReleaseCapture();
        NativeMethods.SendMessage(
            handle,
            NativeMethods.WM_NCLBUTTONDOWN,
            new IntPtr(NativeMethods.HTCAPTION),
            IntPtr.Zero);
        e.Handled = true;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_recording)
        {
            CancelRecordingInternal(silent: true);
        }

        if (_controller.IsExiting)
        {
            return;
        }

        e.Cancel = true;
        Topmost = false;
        Hide();
    }

    private void Window_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsVisible && _recording)
        {
            // The controller hides the window automatically when a show starts.
            CancelRecordingInternal(silent: true);
        }
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        // Settings float above a running slide show when opened on purpose, but
        // should not remain always-on-top after the user switches away.
        if (!_controller.IsExiting)
        {
            Topmost = false;
        }
    }
}
