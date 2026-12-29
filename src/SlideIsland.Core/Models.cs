namespace SlideIsland.Core;

public enum AlertTrigger
{
    BeforeEnd,
    AfterStart,
}

public enum OverlayAnchor
{
    TopLeft,
    TopCenter,
    TopRight,
    BottomLeft,
    BottomCenter,
    BottomRight,
    Custom,
}

public enum TimerPhase
{
    Ready,
    Running,
    Completed,
}

public enum SessionMode
{
    Idle,
    Auto,
    Trial,
}

public enum AlertSoundMode
{
    Silent,
    System,
    Custom,
}

public sealed class AlertRule
{
    public AlertTrigger Trigger { get; set; } = AlertTrigger.BeforeEnd;

    /// <summary>Minutes/seconds before the end, or after the start, according to Trigger.</summary>
    public int OffsetSeconds { get; set; } = 60;

    /// <summary>Optional custom wording. Empty means the built-in wording is used.</summary>
    public string Message { get; set; } = string.Empty;

    public AlertRule Clone() => new()
    {
        Trigger = Trigger,
        OffsetSeconds = OffsetSeconds,
        Message = Message,
    };
}

public sealed class AppSettings
{
    public int Version { get; set; } = 1;

    public int DurationSeconds { get; set; } = 1800;

    public List<AlertRule> Alerts { get; set; } =
    [
        new AlertRule { Trigger = AlertTrigger.BeforeEnd, OffsetSeconds = 300 },
        new AlertRule { Trigger = AlertTrigger.BeforeEnd, OffsetSeconds = 60 },
    ];

    public bool SoundEnabled { get; set; } = true;

    public AlertSoundMode SoundMode { get; set; } = AlertSoundMode.System;

    public string CustomSoundPath { get; set; } = string.Empty;

    public double OverlayScale { get; set; } = 1.0;

    public bool FollowPresentationScreen { get; set; } = true;

    public OverlayAnchor PositionAnchor { get; set; } = OverlayAnchor.TopCenter;

    public double RelativeX { get; set; } = 0.5;

    public double RelativeY { get; set; } = 0.06;

    public string LastMonitorDevice { get; set; } = string.Empty;

    public bool AutoStartWithWindows { get; set; }

    public static AppSettings CreateDefault() => new();

    public AppSettings Clone() => new()
    {
        Version = Version,
        DurationSeconds = DurationSeconds,
        Alerts = Alerts?.Select(rule => rule.Clone()).ToList() ?? [],
        SoundEnabled = SoundEnabled,
        SoundMode = SoundMode,
        CustomSoundPath = CustomSoundPath ?? string.Empty,
        OverlayScale = OverlayScale,
        FollowPresentationScreen = FollowPresentationScreen,
        PositionAnchor = PositionAnchor,
        RelativeX = RelativeX,
        RelativeY = RelativeY,
        LastMonitorDevice = LastMonitorDevice ?? string.Empty,
        AutoStartWithWindows = AutoStartWithWindows,
    };

    /// <summary>Repairs nulls that an older or hand-edited JSON file may contain.</summary>
    public void NormalizeNulls()
    {
        Alerts ??= [];
        Alerts = Alerts.Where(rule => rule is not null).ToList();
        foreach (var rule in Alerts)
        {
            rule.Message ??= string.Empty;
        }

        LastMonitorDevice ??= string.Empty;
        CustomSoundPath ??= string.Empty;
    }
}
