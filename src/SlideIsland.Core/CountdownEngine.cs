namespace SlideIsland.Core;

public enum CountdownEventKind
{
    Alert,
    Completed,
}

public sealed record CountdownNotification(
    CountdownEventKind Kind,
    string Message,
    IReadOnlyList<AlertRule> Rules);

public sealed record CountdownSnapshot(
    TimerPhase Phase,
    TimeSpan Remaining,
    TimeSpan Elapsed,
    TimeSpan Duration)
{
    public double RemainingFraction =>
        Duration.TotalSeconds <= 0 ? 0 : Math.Clamp(Remaining.TotalSeconds / Duration.TotalSeconds, 0, 1);

    public int DisplaySeconds => CountdownFormat.DisplaySeconds(Remaining);
}

/// <summary>
/// A wall-clock countdown state machine. It is independent of WPF and Win32, so the
/// alert rules, overtime handling and restart semantics are directly testable.
/// </summary>
public sealed class CountdownEngine
{
    private sealed class ScheduledRule
    {
        public required AlertRule Rule { get; init; }
        public required double TriggerAtSeconds { get; init; }
        public bool Fired { get; set; }
    }

    private readonly double _durationSeconds;
    private readonly List<ScheduledRule> _schedule = [];
    private DateTimeOffset _startedAt;
    private DateTimeOffset _lastTickAt;

    public CountdownEngine(int durationSeconds, IEnumerable<AlertRule>? alerts)
    {
        if (durationSeconds < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(durationSeconds), "Duration must be positive.");
        }

        _durationSeconds = durationSeconds;
        foreach (var rule in alerts ?? [])
        {
            if (rule is null)
            {
                continue;
            }

            double triggerAt = rule.Trigger switch
            {
                AlertTrigger.AfterStart => rule.OffsetSeconds,
                AlertTrigger.BeforeEnd => durationSeconds - rule.OffsetSeconds,
                _ => double.NaN,
            };

            if (!double.IsFinite(triggerAt) || triggerAt <= 0 || triggerAt >= durationSeconds)
            {
                continue;
            }

            _schedule.Add(new ScheduledRule { Rule = rule.Clone(), TriggerAtSeconds = triggerAt });
        }

        _schedule.Sort((left, right) => left.TriggerAtSeconds.CompareTo(right.TriggerAtSeconds));
    }

    public TimerPhase Phase { get; private set; } = TimerPhase.Ready;

    public int DurationSeconds => (int)_durationSeconds;

    public event Action<CountdownNotification>? Notified;

    /// <summary>Starts a fresh round. Calling it during a running or completed round resets all alerts.</summary>
    public void Start(DateTimeOffset now)
    {
        _startedAt = now;
        _lastTickAt = now;
        Phase = TimerPhase.Running;
        foreach (var scheduled in _schedule)
        {
            scheduled.Fired = false;
        }
    }

    public void Stop()
    {
        Phase = TimerPhase.Ready;
        foreach (var scheduled in _schedule)
        {
            scheduled.Fired = false;
        }
    }

    public CountdownSnapshot GetSnapshot(DateTimeOffset now)
    {
        if (Phase == TimerPhase.Ready)
        {
            return new CountdownSnapshot(
                TimerPhase.Ready,
                TimeSpan.FromSeconds(_durationSeconds),
                TimeSpan.Zero,
                TimeSpan.FromSeconds(_durationSeconds));
        }

        if (Phase == TimerPhase.Completed)
        {
            return new CountdownSnapshot(
                TimerPhase.Completed,
                TimeSpan.Zero,
                TimeSpan.FromSeconds(_durationSeconds),
                TimeSpan.FromSeconds(_durationSeconds));
        }

        var elapsed = Math.Clamp((now - _startedAt).TotalSeconds, 0, _durationSeconds);
        return new CountdownSnapshot(
            TimerPhase.Running,
            TimeSpan.FromSeconds(_durationSeconds - elapsed),
            TimeSpan.FromSeconds(elapsed),
            TimeSpan.FromSeconds(_durationSeconds));
    }

    /// <summary>
    /// Advances the timer. Each alert fires once per round. If the process was suspended
    /// for more than two seconds, only the newest due alert is shown rather than a burst
    /// of stale messages.
    /// </summary>
    public CountdownSnapshot Tick(DateTimeOffset now)
    {
        if (Phase != TimerPhase.Running)
        {
            return GetSnapshot(now);
        }

        var elapsed = Math.Max(0, (now - _startedAt).TotalSeconds);
        if (elapsed >= _durationSeconds)
        {
            foreach (var scheduled in _schedule)
            {
                scheduled.Fired = true;
            }

            Phase = TimerPhase.Completed;
            _lastTickAt = now;
            Notified?.Invoke(new CountdownNotification(CountdownEventKind.Completed, "时间到", []));
            return GetSnapshot(now);
        }

        var due = _schedule
            .Where(scheduled => !scheduled.Fired && scheduled.TriggerAtSeconds <= elapsed + 1e-9)
            .ToList();

        if (due.Count > 0)
        {
            foreach (var scheduled in due)
            {
                scheduled.Fired = true;
            }

            var gap = Math.Max(0, (now - _lastTickAt).TotalSeconds);
            IReadOnlyList<ScheduledRule> chosen = due;
            if (gap > 2.0)
            {
                var newest = due.Max(scheduled => scheduled.TriggerAtSeconds);
                // After a sleep, do not replay a warning that is already stale. If
                // the newest due rule is the one we just reached, show it; otherwise
                // simply consume the past-due rules.
                chosen = elapsed - newest <= 2.0
                    ? due.Where(scheduled => Math.Abs(scheduled.TriggerAtSeconds - newest) < 1e-9).ToList()
                    : [];
            }

            if (chosen.Count > 0)
            {
                var message = string.Join(
                    "  ·  ",
                    chosen.Select(scheduled => CountdownFormat.NormalizeMessage(scheduled.Rule.Message, scheduled.Rule)));
                var rules = chosen.Select(scheduled => scheduled.Rule).ToList();
                Notified?.Invoke(new CountdownNotification(CountdownEventKind.Alert, message, rules));
            }
        }

        _lastTickAt = now;
        return GetSnapshot(now);
    }
}
