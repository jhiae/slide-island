namespace SlideIsland.Core;

public static class SettingsValidator
{
    public const int MinDurationSeconds = 5;
    public const int MaxDurationSeconds = 12 * 60 * 60;
    public const int MaxAlertCount = 12;
    public const int MaxAlertMessageLength = 20;
    public const double MinOverlayScale = 0.7;
    public const double MaxOverlayScale = 1.6;

    public static IReadOnlyList<string> Validate(AppSettings? settings)
    {
        var errors = new List<string>();
        if (settings is null)
        {
            errors.Add("设置数据为空。");
            return errors;
        }

        settings.NormalizeNulls();

        if (settings.DurationSeconds < MinDurationSeconds || settings.DurationSeconds > MaxDurationSeconds)
        {
            errors.Add("倒计时时长需在 5 秒到 12 小时之间。");
        }

        if (!double.IsFinite(settings.OverlayScale) ||
            settings.OverlayScale < MinOverlayScale ||
            settings.OverlayScale > MaxOverlayScale)
        {
            errors.Add("悬浮岛大小需在 70% 到 160% 之间。");
        }

        if (!Enum.IsDefined(settings.SoundMode))
        {
            errors.Add("提醒声音设置无效。");
        }
        else if (settings.SoundMode == AlertSoundMode.Custom &&
                 string.IsNullOrWhiteSpace(settings.CustomSoundPath))
        {
            errors.Add("选择自定义提示音时，请先录音或选择一个 WAV 文件。");
        }

        if (settings.CustomSoundPath.Length > 1024)
        {
            errors.Add("自定义提示音文件路径过长。");
        }

        if (!Enum.IsDefined(settings.PositionAnchor))
        {
            errors.Add("悬浮窗位置设置无效，请恢复默认位置。");
        }
        else if (settings.PositionAnchor == OverlayAnchor.Custom &&
                 (!double.IsFinite(settings.RelativeX) || !double.IsFinite(settings.RelativeY) ||
                  settings.RelativeX < 0 || settings.RelativeX > 1 ||
                  settings.RelativeY < 0 || settings.RelativeY > 1))
        {
            errors.Add("悬浮窗位置数据无效，请重新拖动或恢复默认位置。");
        }

        if (settings.Alerts.Count > MaxAlertCount)
        {
            errors.Add($"最多添加 {MaxAlertCount} 条提醒。");
        }

        var seen = new HashSet<(AlertTrigger, int)>();
        for (var index = 0; index < settings.Alerts.Count; index++)
        {
            var rule = settings.Alerts[index];
            var number = index + 1;

            if (!Enum.IsDefined(rule.Trigger))
            {
                errors.Add($"第 {number} 条提醒的触发时机无效。");
            }

            if (rule.OffsetSeconds <= 0)
            {
                errors.Add($"第 {number} 条提醒的间隔必须大于 0。");
            }
            else if (rule.OffsetSeconds >= settings.DurationSeconds)
            {
                errors.Add($"第 {number} 条提醒「{CountdownFormat.RuleDescription(rule)}」超出了倒计时范围，请缩短间隔或删除它。");
            }

            if (CountdownFormat.NormalizeMessage(rule.Message, rule).Length > MaxAlertMessageLength)
            {
                errors.Add($"第 {number} 条提醒的提示文字不能超过 {MaxAlertMessageLength} 个字。");
            }

            if (!seen.Add((rule.Trigger, rule.OffsetSeconds)))
            {
                errors.Add($"提醒时间重复：{CountdownFormat.RuleDescription(rule)}。请删除其中一条。");
            }
        }

        return errors;
    }
}
