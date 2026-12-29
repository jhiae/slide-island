using SlideIsland.Core;

var tests = new List<(string Name, Action Body)>
{
    ("Clock formatting rounds up and handles hours", ClockFormatting),
    ("Human offsets read naturally", HumanOffsets),
    ("Default alert wording is generated per trigger", DefaultAlertWording),
    ("Default settings validate", DefaultSettingsValidate),
    ("Validation catches invalid duration, alerts and duplicates", ValidationCatchesErrors),
    ("Countdown counts down from the full duration", CountsDown),
    ("Start-of-round alert fires at the configured elapsed time", AfterStartAlert),
    ("End-of-round alert fires at the configured remaining time", BeforeEndAlert),
    ("Alerts fire at most once per round", AlertFiresOnce),
    ("Custom alert wording is used and empty wording falls back", CustomAlertWording),
    ("Simultaneous alerts are combined", SimultaneousAlerts),
    ("Suspend gap suppresses stale alerts", SuspendGap),
    ("Completion is emitted once and restart rearms alerts", CompletionAndRestart),
    ("Stop returns the timer to its initial value", StopResets),
    ("Settings round-trip through JSON and invalid files are backed up", SettingsPersistence),
    ("Legacy sound files migrate and new sound modes round-trip", SoundModeMigration),
    ("Overlay scale and custom sound settings are validated", OverlayAndSoundValidation),
    ("Slideshow heuristics accept Office shows and reject editors", Heuristics),
};

var failures = new List<string>();
foreach (var (name, body) in tests)
{
    try
    {
        body();
        Console.WriteLine($"PASS  {name}");
    }
    catch (Exception ex)
    {
        failures.Add($"{name}: {ex.Message}");
        Console.WriteLine($"FAIL  {name}: {ex.Message}");
    }
}

Console.WriteLine();
Console.WriteLine($"{tests.Count - failures.Count}/{tests.Count} tests passed.");
if (failures.Count > 0)
{
    Console.Error.WriteLine();
    Console.Error.WriteLine("Failures:");
    foreach (var failure in failures)
    {
        Console.Error.WriteLine("  - " + failure);
    }

    return 1;
}

return 0;

static void ClockFormatting()
{
    Equal("01:00", CountdownFormat.Clock(TimeSpan.FromSeconds(60)), "full minute");
    Equal("00:59", CountdownFormat.Clock(TimeSpan.FromSeconds(58.01)), "rounding up");
    Equal("00:00", CountdownFormat.Clock(TimeSpan.FromSeconds(-3)), "negative clamp");
    Equal("30:00", CountdownFormat.Clock(TimeSpan.FromSeconds(1800)), "30 minutes");
    Equal("1:00:00", CountdownFormat.Clock(TimeSpan.FromSeconds(3600)), "one hour");
    Equal("1:02:03", CountdownFormat.Clock(TimeSpan.FromSeconds(3723)), "hours and minutes");
}

static void HumanOffsets()
{
    Equal("45 秒", CountdownFormat.Offset(45), "seconds");
    Equal("1 分钟", CountdownFormat.Offset(60), "one minute");
    Equal("9 分钟", CountdownFormat.Offset(540), "nine minutes");
    Equal("1 分 30 秒", CountdownFormat.Offset(90), "minute and seconds");
    Equal("1 小时", CountdownFormat.Offset(3600), "hour");
    Equal("1 小时 30 分钟", CountdownFormat.Offset(5400), "hour and minutes");
    Equal("1 小时 30 分 15 秒", CountdownFormat.Offset(5415), "all units");
}

static void DefaultAlertWording()
{
    var before = new AlertRule { Trigger = AlertTrigger.BeforeEnd, OffsetSeconds = 60 };
    var after = new AlertRule { Trigger = AlertTrigger.AfterStart, OffsetSeconds = 540 };
    Equal("还剩 1 分钟", CountdownFormat.DefaultMessage(before), "before end");
    Equal("已进行 9 分钟", CountdownFormat.DefaultMessage(after), "after start");
    Equal("结束前 1 分钟", CountdownFormat.RuleDescription(before), "description");
}

static void DefaultSettingsValidate()
{
    var errors = SettingsValidator.Validate(AppSettings.CreateDefault());
    True(errors.Count == 0, "default settings should be valid: " + string.Join(" | ", errors));
}

static void ValidationCatchesErrors()
{
    var settings = AppSettings.CreateDefault();
    settings.DurationSeconds = 60;
    settings.Alerts =
    [
        new AlertRule { Trigger = AlertTrigger.BeforeEnd, OffsetSeconds = 60 },
        new AlertRule { Trigger = AlertTrigger.BeforeEnd, OffsetSeconds = 120 },
        new AlertRule { Trigger = AlertTrigger.AfterStart, OffsetSeconds = 0 },
        new AlertRule { Trigger = AlertTrigger.AfterStart, OffsetSeconds = 1, Message = new string('长', 21) },
        new AlertRule { Trigger = AlertTrigger.AfterStart, OffsetSeconds = 1 },
    ];
    var errors = SettingsValidator.Validate(settings);
    True(errors.Any(e => e.Contains("超出了倒计时范围")), "offset equal to duration should be rejected");
    True(errors.Any(e => e.Contains("必须大于 0")), "zero offset should be rejected");
    True(errors.Any(e => e.Contains("不能超过")), "long message should be rejected");
    True(errors.Any(e => e.Contains("重复")), "duplicate rule should be rejected");

    settings = AppSettings.CreateDefault();
    settings.DurationSeconds = 4;
    settings.Alerts.Clear();
    True(SettingsValidator.Validate(settings).Any(e => e.Contains("5 秒")), "too short duration");

    settings = AppSettings.CreateDefault();
    settings.DurationSeconds = 43201;
    settings.Alerts.Clear();
    True(SettingsValidator.Validate(settings).Any(e => e.Contains("12 小时")), "too long duration");
}

static void CountsDown()
{
    var (engine, _) = NewEngine(120, new AlertRule { Trigger = AlertTrigger.BeforeEnd, OffsetSeconds = 30 });
    var t0 = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    engine.Start(t0);
    var start = engine.GetSnapshot(t0);
    Equal(TimerPhase.Running, start.Phase, "phase");
    Equal(120, start.DisplaySeconds, "initial display");

    var middle = engine.Tick(t0.AddSeconds(45));
    Equal(TimerPhase.Running, middle.Phase, "still running");
    Equal(75, middle.DisplaySeconds, "remaining");
    Equal(0.625, Math.Round(middle.RemainingFraction, 3), "fraction");
    Equal(120, engine.GetSnapshot(t0.AddSeconds(-10)).DisplaySeconds, "clock rollback is clamped");
}

static void AfterStartAlert()
{
    var (engine, events) = NewEngine(1800, new AlertRule { Trigger = AlertTrigger.AfterStart, OffsetSeconds = 540 });
    var t0 = Start(engine);
    engine.Tick(t0.AddSeconds(539.9));
    Equal(0, events.Count, "not early");
    engine.Tick(t0.AddSeconds(540));
    Equal(1, events.Count, "fires at 9 minutes");
    Equal(CountdownEventKind.Alert, events[0].Kind, "kind");
    Equal("已进行 9 分钟", events[0].Message, "wording");
    Equal(AlertTrigger.AfterStart, events[0].Rules[0].Trigger, "rule trigger");
}

static void BeforeEndAlert()
{
    var (engine, events) = NewEngine(600, new AlertRule { Trigger = AlertTrigger.BeforeEnd, OffsetSeconds = 60 });
    var t0 = Start(engine);
    engine.Tick(t0.AddSeconds(538));
    Equal(0, events.Count, "not early");
    engine.Tick(t0.AddSeconds(540));
    Equal(1, events.Count, "fires with 60 seconds left");
    Equal(60, engine.GetSnapshot(t0.AddSeconds(540)).DisplaySeconds, "remaining at alert");
    Equal("还剩 1 分钟", events[0].Message, "wording");
}

static void AlertFiresOnce()
{
    var (engine, events) = NewEngine(600, new AlertRule { Trigger = AlertTrigger.BeforeEnd, OffsetSeconds = 60 });
    var t0 = Start(engine);
    engine.Tick(t0.AddSeconds(540));
    engine.Tick(t0.AddSeconds(541));
    engine.Tick(t0.AddSeconds(545));
    Equal(1, events.Count, "only one notification");
}

static void CustomAlertWording()
{
    var (engine, events) = NewEngine(
        300,
        new AlertRule { Trigger = AlertTrigger.BeforeEnd, OffsetSeconds = 60, Message = "请开始收尾" },
        new AlertRule { Trigger = AlertTrigger.AfterStart, OffsetSeconds = 120, Message = "   " });
    var t0 = Start(engine);
    engine.Tick(t0.AddSeconds(120));
    engine.Tick(t0.AddSeconds(240));
    Equal(2, events.Count, "two alerts");
    Equal("已进行 2 分钟", events[0].Message, "blank custom message falls back");
    Equal("请开始收尾", events[1].Message, "custom message preserved");
}

static void SimultaneousAlerts()
{
    var (engine, events) = NewEngine(
        300,
        new AlertRule { Trigger = AlertTrigger.BeforeEnd, OffsetSeconds = 60, Message = "收尾" },
        new AlertRule { Trigger = AlertTrigger.AfterStart, OffsetSeconds = 240, Message = "结束前四分钟" });
    var t0 = Start(engine);
    engine.Tick(t0.AddSeconds(240));
    Equal(1, events.Count, "one combined notification");
    True(events[0].Message.Contains("收尾") && events[0].Message.Contains("结束前四分钟"), "both wordings present");
    Equal(2, events[0].Rules.Count, "both rules reported");
}

static void SuspendGap()
{
    var (engine, events) = NewEngine(
        600,
        new AlertRule { Trigger = AlertTrigger.BeforeEnd, OffsetSeconds = 300 },
        new AlertRule { Trigger = AlertTrigger.BeforeEnd, OffsetSeconds = 240 },
        new AlertRule { Trigger = AlertTrigger.BeforeEnd, OffsetSeconds = 60 });
    var t0 = Start(engine);
    // A suspend/resume jump consumes the five-minute and four-minute warnings
    // without replaying them, then the one-minute warning still fires on time.
    engine.Tick(t0.AddSeconds(500));
    Equal(0, events.Count, "stale alerts are not replayed");
    engine.Tick(t0.AddSeconds(540));
    Equal(1, events.Count, "the one-minute alert still fires");
    Equal("还剩 1 分钟", events[0].Message, "newest alert");
    engine.Tick(t0.AddSeconds(541));
    Equal(1, events.Count, "older alerts stay consumed");
}

static void CompletionAndRestart()
{
    var (engine, events) = NewEngine(30, new AlertRule { Trigger = AlertTrigger.AfterStart, OffsetSeconds = 5 });
    var t0 = Start(engine);
    engine.Tick(t0.AddSeconds(5));
    engine.Tick(t0.AddSeconds(30));
    Equal(2, events.Count, "alert then completion");
    Equal(CountdownEventKind.Completed, events[1].Kind, "completion kind");
    Equal(TimerPhase.Completed, engine.Phase, "completed phase");
    Equal(0, engine.GetSnapshot(t0.AddSeconds(45)).DisplaySeconds, "stays at zero");
    engine.Tick(t0.AddSeconds(40));
    Equal(2, events.Count, "completion fires once");

    engine.Start(t0.AddSeconds(100));
    Equal(TimerPhase.Running, engine.Phase, "restarted");
    Equal(30, engine.GetSnapshot(t0.AddSeconds(100)).DisplaySeconds, "full duration again");
    engine.Tick(t0.AddSeconds(105));
    Equal(3, events.Count, "alert fires again after restart");
}

static void StopResets()
{
    var (engine, events) = NewEngine(30, new AlertRule { Trigger = AlertTrigger.AfterStart, OffsetSeconds = 5 });
    var t0 = Start(engine);
    engine.Tick(t0.AddSeconds(5));
    Equal(1, events.Count, "alert fired");
    engine.Stop();
    Equal(TimerPhase.Ready, engine.Phase, "ready");
    Equal("00:30", CountdownFormat.Clock(engine.GetSnapshot(t0.AddSeconds(10)).Remaining), "restored duration");
    engine.Start(t0.AddSeconds(20));
    engine.Tick(t0.AddSeconds(24));
    Equal(1, events.Count, "no fired state survives stop");
}

static void SettingsPersistence()
{
    var directory = Path.Combine(Path.GetTempPath(), "slide-island-tests-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(directory);
    try
    {
        var file = Path.Combine(directory, "settings.json");
        var store = new SettingsStore(file);
        var settings = AppSettings.CreateDefault();
        settings.DurationSeconds = 1234;
        settings.Alerts.Add(new AlertRule { Trigger = AlertTrigger.AfterStart, OffsetSeconds = 540, Message = "开始九分钟了" });
        store.Save(settings);

        var loaded = store.Load(out var warning);
        True(warning is null, "valid file has no warning");
        Equal(1234, loaded.DurationSeconds, "duration");
        Equal(3, loaded.Alerts.Count, "alerts");
        Equal(AlertTrigger.AfterStart, loaded.Alerts[2].Trigger, "trigger");
        Equal("开始九分钟了", loaded.Alerts[2].Message, "message");

        File.WriteAllText(file, "{ broken json");
        var recovered = store.Load(out warning);
        True(warning is not null, "invalid file reports warning");
        Equal(AppSettings.CreateDefault().DurationSeconds, recovered.DurationSeconds, "defaults after corruption");
        True(Directory.GetFiles(directory, "settings.invalid-*.json").Length == 1, "invalid file backed up");
    }
    finally
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch
        {
            // Best-effort cleanup.
        }
    }
}

static void SoundModeMigration()
{
    var directory = Path.Combine(Path.GetTempPath(), "slide-island-tests-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(directory);
    try
    {
        var file = Path.Combine(directory, "settings.json");
        var store = new SettingsStore(file);
        File.WriteAllText(file, """{"durationSeconds":300,"alerts":[],"soundEnabled":false}""");
        var muted = store.Load(out var warning);
        True(warning is null, "legacy muted file should load without warning");
        Equal(AlertSoundMode.Silent, muted.SoundMode, "legacy soundEnabled=false becomes Silent");
        Equal(1.0, muted.OverlayScale, "legacy file gets the default scale");

        File.WriteAllText(file, """{"durationSeconds":300,"alerts":[],"soundEnabled":true}""");
        var audible = store.Load(out warning);
        True(warning is null, "legacy audible file should load without warning");
        Equal(AlertSoundMode.System, audible.SoundMode, "legacy soundEnabled=true becomes System");

        audible.SoundMode = AlertSoundMode.Custom;
        audible.CustomSoundPath = Path.Combine(directory, "voice.wav");
        audible.SoundEnabled = true;
        audible.OverlayScale = 1.3;
        store.Save(audible);
        var loaded = store.Load(out warning);
        True(warning is null, "new sound settings should round-trip");
        Equal(AlertSoundMode.Custom, loaded.SoundMode, "custom mode");
        Equal(audible.CustomSoundPath, loaded.CustomSoundPath, "custom path");
        Equal(1.3, loaded.OverlayScale, "overlay scale");
    }
    finally
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch
        {
            // Best-effort cleanup.
        }
    }
}

static void OverlayAndSoundValidation()
{
    var settings = AppSettings.CreateDefault();
    settings.Alerts.Clear();
    settings.OverlayScale = 0.69;
    True(SettingsValidator.Validate(settings).Any(e => e.Contains("70%")), "scale below minimum should be rejected");
    settings.OverlayScale = 1.61;
    True(SettingsValidator.Validate(settings).Any(e => e.Contains("160%")), "scale above maximum should be rejected");
    settings.OverlayScale = 1.3;
    True(SettingsValidator.Validate(settings).Count == 0, "valid scale should pass");

    settings.SoundMode = AlertSoundMode.Custom;
    settings.CustomSoundPath = "";
    True(SettingsValidator.Validate(settings).Any(e => e.Contains("WAV")), "custom mode needs a file");
    settings.CustomSoundPath = "voice.wav";
    True(SettingsValidator.Validate(settings).Count == 0, "custom mode with a path should pass");
}

static void Heuristics()
{
    True(SlideshowHeuristics.IsSupportedProcess("POWERPNT.EXE"), "PowerPoint");
    True(SlideshowHeuristics.IsSupportedProcess("wpp.exe"), "WPS Presentation");
    True(SlideshowHeuristics.IsSupportedProcess("kwpp"), "legacy WPS Presentation");
    True(!SlideshowHeuristics.IsSupportedProcess("chrome.exe"), "browser excluded");

    True(SlideshowHeuristics.IsPresentationWindow(Assess("powerpnt", "screenClass", "PowerPoint Slide Show", fullscreen: true, caption: false, width: 1920, height: 1080)), "PowerPoint show class");
    True(SlideshowHeuristics.IsPresentationWindow(Assess("wpp", "wpsWppFrame", "WPS 演示", fullscreen: true, caption: false, width: 1920, height: 1080)), "WPS borderless fullscreen");
    True(SlideshowHeuristics.IsPresentationWindow(Assess("wpp", "screenClass", "WPS 演示", fullscreen: false, caption: false, width: 1000, height: 600)), "windowed show class");
    True(!SlideshowHeuristics.IsPresentationWindow(Assess("powerpnt", "PPTFrameClass", "demo.pptx - PowerPoint", fullscreen: true, caption: true, width: 1920, height: 1080)), "editor with caption rejected");
    True(!SlideshowHeuristics.IsPresentationWindow(Assess("chrome", "Chrome_WidgetWin_1", "Slides", fullscreen: true, caption: false, width: 1920, height: 1080)), "browser fullscreen rejected");
    True(!SlideshowHeuristics.IsPresentationWindow(Assess("powerpnt", "screenClass", "PowerPoint Slide Show", fullscreen: true, caption: false, width: 1920, height: 1080, visible: false)), "hidden window rejected");
    True(!SlideshowHeuristics.IsPresentationWindow(Assess("wpp", "screenClass", "WPS", fullscreen: true, caption: false, width: 400, height: 220)), "tiny window rejected");
    True(!SlideshowHeuristics.IsPresentationWindow(Assess("wpscloudsvr", "screenClass", "WPS", fullscreen: true, caption: false, width: 1920, height: 1080)), "background WPS service rejected");
    True(SlideshowHeuristics.IsPresentationWindow(Assess("powerpnt", "somethingElse", "演示文稿 - 幻灯片放映", fullscreen: true, caption: true, width: 1920, height: 1080)), "captioned show title accepted");
}

static WindowAssessment Assess(
    string process,
    string className,
    string title,
    bool fullscreen,
    bool caption,
    int width,
    int height,
    bool visible = true) =>
    new(process, className, title, visible, IsMinimized: false, IsCloaked: false, fullscreen, caption, width, height, 1920, 1080);

static (CountdownEngine Engine, List<CountdownNotification> Events) NewEngine(int duration, params AlertRule[] rules)
{
    var events = new List<CountdownNotification>();
    var engine = new CountdownEngine(duration, rules);
    engine.Notified += events.Add;
    return (engine, events);
}

static DateTimeOffset Start(CountdownEngine engine)
{
    var t0 = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    engine.Start(t0);
    return t0;
}

static void Equal<T>(T expected, T actual, string what)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new Exception($"{what}: expected <{expected}>, got <{actual}>");
    }
}

static void True(bool condition, string what)
{
    if (!condition)
    {
        throw new Exception(what);
    }
}
