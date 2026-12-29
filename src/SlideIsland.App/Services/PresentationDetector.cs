using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using SlideIsland.Core;

namespace SlideIsland.App.Services;

public sealed record PresentationInfo(
    IntPtr WindowHandle,
    string ProcessName,
    string ClassName,
    string Title,
    MonitorInfo Monitor)
{
    public string SourceDisplayName => ProcessName switch
    {
        "powerpnt" => "PowerPoint",
        "pptview" => "PowerPoint 查看器",
        "wps" or "wpp" or "kwpp" => "WPS 演示",
        _ => ProcessName,
    };
}

/// <summary>
/// Finds a slide show by inspecting top-level windows. It deliberately does not use
/// Office COM: it works for both PowerPoint and WPS, needs no plugins, and does not
/// care which presentation file is open.
/// </summary>
public sealed class PresentationDetector
{
    private sealed record ProcessCacheEntry(string Name, DateTimeOffset CheckedAt);

    private readonly Dictionary<uint, ProcessCacheEntry> _processCache = new();
    private static readonly TimeSpan ProcessCacheLifetime = TimeSpan.FromSeconds(5);

    public PresentationInfo? Detect()
    {
        PresentationInfo? firstMatch = null;
        PresentationInfo? foregroundMatch = null;
        var foregroundRoot = NativeMethods.GetAncestor(NativeMethods.GetForegroundWindow(), NativeMethods.GA_ROOT);

        try
        {
            NativeMethods.EnumWindows((hwnd, _) =>
            {
                try
                {
                    if (!NativeMethods.IsWindowVisible(hwnd) || NativeMethods.IsIconic(hwnd))
                    {
                        return true;
                    }

                    NativeMethods.GetWindowThreadProcessId(hwnd, out var processId);
                    if (processId == 0)
                    {
                        return true;
                    }

                    var processName = GetProcessName(processId);
                    if (!SlideshowHeuristics.IsSupportedProcess(processName))
                    {
                        return true;
                    }

                    if (!NativeMethods.GetWindowRect(hwnd, out var rect) || rect.Width <= 0 || rect.Height <= 0)
                    {
                        return true;
                    }

                    var monitorHandle = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
                    var monitor = MonitorService.FromHandle(monitorHandle);
                    if (monitor is null)
                    {
                        return true;
                    }

                    var classBuilder = new StringBuilder(256);
                    NativeMethods.GetClassName(hwnd, classBuilder, classBuilder.Capacity);
                    var titleLength = NativeMethods.GetWindowTextLength(hwnd);
                    var titleBuilder = new StringBuilder(Math.Clamp(titleLength + 1, 2, 1024));
                    NativeMethods.GetWindowText(hwnd, titleBuilder, titleBuilder.Capacity);

                    var style = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_STYLE);
                    var hasCaption = (style & NativeMethods.WS_CAPTION) == NativeMethods.WS_CAPTION;
                    var cloaked = 0;
                    NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, out cloaked, sizeof(int));

                    const int tolerance = 2;
                    var fullscreen =
                        Math.Abs(rect.Left - monitor.Left) <= tolerance &&
                        Math.Abs(rect.Top - monitor.Top) <= tolerance &&
                        Math.Abs(rect.Right - monitor.Right) <= tolerance &&
                        Math.Abs(rect.Bottom - monitor.Bottom) <= tolerance;

                    var assessment = new WindowAssessment(
                        processName,
                        classBuilder.ToString(),
                        titleBuilder.ToString(),
                        IsVisible: true,
                        IsMinimized: false,
                        IsCloaked: cloaked != 0,
                        IsFullscreen: fullscreen,
                        HasCaption: hasCaption,
                        Width: rect.Width,
                        Height: rect.Height,
                        MonitorWidth: monitor.Width,
                        MonitorHeight: monitor.Height);

                    if (!SlideshowHeuristics.IsPresentationWindow(assessment))
                    {
                        return true;
                    }

                    var info = new PresentationInfo(hwnd, processName, assessment.ClassName, assessment.Title, monitor);
                    if (hwnd == foregroundRoot)
                    {
                        foregroundMatch = info;
                        return false;
                    }

                    firstMatch ??= info;
                }
                catch
                {
                    // A window can disappear between EnumWindows and GetWindowRect.
                    // Skip it and keep looking; polling will pick up the next state.
                }

                return true;
            }, IntPtr.Zero);
        }
        catch
        {
            return foregroundMatch ?? firstMatch;
        }

        return foregroundMatch ?? firstMatch;
    }

    private string GetProcessName(uint processId)
    {
        var now = DateTimeOffset.UtcNow;
        if (_processCache.TryGetValue(processId, out var cached) &&
            now - cached.CheckedAt < ProcessCacheLifetime)
        {
            return cached.Name;
        }

        string name;
        try
        {
            using var process = Process.GetProcessById(unchecked((int)processId));
            name = SlideshowHeuristics.NormalizeProcessName(process.ProcessName);
        }
        catch
        {
            name = string.Empty;
        }

        _processCache[processId] = new ProcessCacheEntry(name, now);
        if (_processCache.Count > 256)
        {
            foreach (var stale in _processCache
                         .Where(pair => now - pair.Value.CheckedAt > ProcessCacheLifetime)
                         .Select(pair => pair.Key)
                         .ToList())
            {
                _processCache.Remove(stale);
            }
        }

        return name;
    }
}

/// <summary>Debounces the raw detection so a brief window flicker neither starts nor stops a round.</summary>
public sealed class PresentationMonitorService
{
    public static readonly TimeSpan StartDelay = TimeSpan.FromMilliseconds(160);
    public static readonly TimeSpan EndDelay = TimeSpan.FromMilliseconds(650);

    private readonly PresentationDetector _detector;
    private PresentationInfo? _pending;
    private DateTimeOffset _pendingSince;
    private DateTimeOffset? _missingSince;

    public PresentationMonitorService(PresentationDetector? detector = null)
    {
        _detector = detector ?? new PresentationDetector();
    }

    public PresentationInfo? Active { get; private set; }

    public void Poll(DateTimeOffset now, PresentationInfo? candidateOverride = null, bool useOverride = false)
    {
        var candidate = useOverride ? candidateOverride : _detector.Detect();
        if (candidate is not null)
        {
            _missingSince = null;
            if (Active is null)
            {
                if (_pending is null || _pending.WindowHandle != candidate.WindowHandle)
                {
                    _pending = candidate;
                    _pendingSince = now;
                }

                if (now - _pendingSince >= StartDelay)
                {
                    Active = candidate;
                    _pending = null;
                }
            }
            else
            {
                // Keep the freshest title/monitor; a newly appearing window means
                // the same continuous presentation unless it disappears long enough
                // to satisfy EndDelay below.
                Active = candidate;
            }
        }
        else
        {
            _pending = null;
            if (Active is not null)
            {
                _missingSince ??= now;
                if (now - _missingSince.Value >= EndDelay)
                {
                    Active = null;
                    _missingSince = null;
                }
            }
        }
    }

    public void Reset()
    {
        Active = null;
        _pending = null;
        _missingSince = null;
    }
}
