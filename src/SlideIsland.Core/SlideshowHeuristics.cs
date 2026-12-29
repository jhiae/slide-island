namespace SlideIsland.Core;

/// <summary>Window properties collected by the Win32 detector and judged by pure logic.</summary>
public sealed record WindowAssessment(
    string ProcessName,
    string ClassName,
    string Title,
    bool IsVisible,
    bool IsMinimized,
    bool IsCloaked,
    bool IsFullscreen,
    bool HasCaption,
    int Width,
    int Height,
    int MonitorWidth,
    int MonitorHeight);

public static class SlideshowHeuristics
{
    private static readonly HashSet<string> SupportedProcessNames =
    [
        "powerpnt",
        "pptview",
        "wps",
        "wpp",
        "kwpp",
    ];

    public static bool IsSupportedProcess(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return false;
        }

        var normalized = Path.GetFileNameWithoutExtension(processName.Trim()).ToLowerInvariant();
        return SupportedProcessNames.Contains(normalized);
    }

    public static string NormalizeProcessName(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return string.Empty;
        }

        return Path.GetFileNameWithoutExtension(processName.Trim()).ToLowerInvariant();
    }

    /// <summary>
    /// Recognises slide-show windows without touching any Office COM object or document:
    ///   * the PowerPoint slide-show window class ("screenClass") is accepted directly;
    ///   * other WPS/PowerPoint show windows are accepted when they are a borderless
    ///     fullscreen window on a supported presentation process;
    ///   * a fullscreen window with a caption is accepted only when its title clearly
    ///     indicates a slide show. This keeps the normal Office editor from triggering.
    /// </summary>
    public static bool IsPresentationWindow(WindowAssessment window)
    {
        if (window is null ||
            !window.IsVisible ||
            window.IsMinimized ||
            window.IsCloaked ||
            !IsSupportedProcess(window.ProcessName) ||
            window.Width <= 0 ||
            window.Height <= 0 ||
            window.MonitorWidth <= 0 ||
            window.MonitorHeight <= 0)
        {
            return false;
        }

        var className = window.ClassName?.Trim().ToLowerInvariant() ?? string.Empty;
        var isKnownShowClass =
            className == "screenclass" ||
            className.Contains("slideshow", StringComparison.Ordinal) ||
            className == "kppshowwindow";

        if (isKnownShowClass)
        {
            // The class is specific enough to also support a windowed slide show.
            return window.Width >= window.MonitorWidth * 0.35 &&
                   window.Height >= window.MonitorHeight * 0.35;
        }

        if (!window.IsFullscreen)
        {
            return false;
        }

        if (!window.HasCaption)
        {
            return true;
        }

        var title = window.Title?.ToLowerInvariant() ?? string.Empty;
        return title.Contains("幻灯片放映", StringComparison.Ordinal) ||
               title.Contains("slide show", StringComparison.Ordinal) ||
               title.Contains("slideshow", StringComparison.Ordinal) ||
               title.Contains("放映", StringComparison.Ordinal);
    }
}
