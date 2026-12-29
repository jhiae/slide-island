using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using SlideIsland.Core;

namespace SlideIsland.App;

public sealed class AlertRowViewModel : INotifyPropertyChanged
{
    private static readonly string[] Triggers = ["结束前", "开始后"];
    private static readonly string[] Units = ["分钟", "秒"];

    private int _triggerIndex;
    private string _offsetText = "1";
    private int _unitIndex;
    private string _message = string.Empty;

    public IReadOnlyList<string> TriggerLabels => Triggers;

    public IReadOnlyList<string> UnitLabels => Units;

    public int TriggerIndex
    {
        get => _triggerIndex;
        set => SetField(ref _triggerIndex, value);
    }

    public string OffsetText
    {
        get => _offsetText;
        set => SetField(ref _offsetText, value);
    }

    public int UnitIndex
    {
        get => _unitIndex;
        set => SetField(ref _unitIndex, value);
    }

    public string Message
    {
        get => _message;
        set => SetField(ref _message, value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public static AlertRowViewModel FromRule(AlertRule rule)
    {
        var useSeconds = rule.OffsetSeconds < 60 || rule.OffsetSeconds % 60 != 0;
        return new AlertRowViewModel
        {
            TriggerIndex = rule.Trigger == AlertTrigger.AfterStart ? 1 : 0,
            OffsetText = (useSeconds ? rule.OffsetSeconds : rule.OffsetSeconds / 60).ToString(),
            UnitIndex = useSeconds ? 1 : 0,
            Message = rule.Message ?? string.Empty,
        };
    }

    public AlertRule ToRule()
    {
        var value = int.TryParse(OffsetText?.Trim(), out var parsed) ? Math.Max(0, parsed) : 0;
        var offsetSeconds = UnitIndex == 0 ? value * 60 : value;
        return new AlertRule
        {
            Trigger = TriggerIndex == 1 ? AlertTrigger.AfterStart : AlertTrigger.BeforeEnd,
            OffsetSeconds = offsetSeconds,
            Message = (Message ?? string.Empty).Trim(),
        };
    }

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
