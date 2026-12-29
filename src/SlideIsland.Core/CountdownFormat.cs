namespace SlideIsland.Core;

public enum UrgencyLevel
{
    Normal,
    Warning,
    Critical,
}

public static class CountdownFormat
{
    /// <summary>Formats the remaining time for display, rounding up so a fresh 60s timer reads 01:00.</summary>
    public static string Clock(TimeSpan remaining)
    {
        var totalSeconds = DisplaySeconds(remaining);
        if (totalSeconds >= 3600)
        {
            var hours = totalSeconds / 3600;
            var minutes = (totalSeconds % 3600) / 60;
            var seconds = totalSeconds % 60;
            return $"{hours}:{minutes:00}:{seconds:00}";
        }

        return $"{totalSeconds / 60:00}:{totalSeconds % 60:00}";
    }

    public static int DisplaySeconds(TimeSpan remaining)
    {
        if (remaining <= TimeSpan.Zero)
        {
            return 0;
        }

        return checked((int)Math.Ceiling(remaining.TotalSeconds));
    }

    /// <summary>Human-friendly duration for the built-in alert messages, e.g. 60 -> "1 分钟".</summary>
    public static string Offset(int seconds)
    {
        if (seconds < 0)
        {
            seconds = 0;
        }

        if (seconds < 60)
        {
            return $"{seconds} 秒";
        }

        var hours = seconds / 3600;
        var minutes = seconds % 3600 / 60;
        var restSeconds = seconds % 60;
        var parts = new List<string>();

        if (hours > 0)
        {
            parts.Add($"{hours} 小时");
        }

        if (minutes > 0)
        {
            // "1 分 30 秒" but "1 小时 30 分钟" and "9 分钟".
            parts.Add(restSeconds > 0 ? $"{minutes} 分" : $"{minutes} 分钟");
        }

        if (restSeconds > 0)
        {
            parts.Add($"{restSeconds} 秒");
        }

        if (parts.Count == 0)
        {
            return $"{seconds} 秒";
        }

        return string.Join(" ", parts);
    }

    public static string DefaultMessage(AlertRule rule) => rule.Trigger == AlertTrigger.BeforeEnd
        ? $"还剩 {Offset(rule.OffsetSeconds)}"
        : $"已进行 {Offset(rule.OffsetSeconds)}";

    public static string NormalizeMessage(string? custom, AlertRule rule)
    {
        var text = custom?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return DefaultMessage(rule);
        }

        // Keep alert text on one line even if it was pasted with line breaks.
        return string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    public static string RuleDescription(AlertRule rule) =>
        $"{(rule.Trigger == AlertTrigger.BeforeEnd ? "结束前" : "开始后")} {Offset(rule.OffsetSeconds)}";

    public static UrgencyLevel UrgencyFor(TimeSpan remaining)
    {
        if (remaining <= TimeSpan.FromSeconds(10))
        {
            return UrgencyLevel.Critical;
        }

        return remaining <= TimeSpan.FromSeconds(60) ? UrgencyLevel.Warning : UrgencyLevel.Normal;
    }
}
