using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using SlideIsland.Core;

namespace SlideIsland.App.Services;

public sealed record MonitorInfo(string DeviceName, int Left, int Top, int Width, int Height, bool IsPrimary)
{
    public int Right => Left + Width;

    public int Bottom => Top + Height;

    public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;
}

internal static class MonitorService
{
    public static IReadOnlyList<MonitorInfo> GetMonitors()
    {
        var monitors = new List<MonitorInfo>();
        NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMonitor, IntPtr hdc, ref NativeMethods.RECT rect, IntPtr data) =>
        {
            var monitor = FromHandle(hMonitor);
            if (monitor is not null && monitors.All(existing => existing.DeviceName != monitor.DeviceName))
            {
                monitors.Add(monitor);
            }

            return true;
        }, IntPtr.Zero);
        return monitors;
    }

    public static MonitorInfo? FromHandle(IntPtr hMonitor)
    {
        if (hMonitor == IntPtr.Zero)
        {
            return null;
        }

        var info = new NativeMethods.MONITORINFOEX
        {
            cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEX>(),
            szDevice = string.Empty,
        };
        if (!NativeMethods.GetMonitorInfo(hMonitor, ref info))
        {
            return null;
        }

        return new MonitorInfo(
            (info.szDevice ?? string.Empty).TrimEnd('\0'),
            info.rcMonitor.Left,
            info.rcMonitor.Top,
            info.rcMonitor.Width,
            info.rcMonitor.Height,
            (info.dwFlags & 1) != 0);
    }

    public static MonitorInfo? FromWindow(IntPtr hwnd)
    {
        var handle = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
        return FromHandle(handle);
    }

    public static MonitorInfo? FromPoint(int x, int y)
    {
        var point = new NativeMethods.POINT { X = x, Y = y };
        var handle = NativeMethods.MonitorFromPoint(point, NativeMethods.MONITOR_DEFAULTTONEAREST);
        return FromHandle(handle);
    }

    public static MonitorInfo Primary(IReadOnlyList<MonitorInfo> monitors)
    {
        return monitors.FirstOrDefault(monitor => monitor.IsPrimary)
               ?? monitors.FirstOrDefault()
               ?? throw new InvalidOperationException("Windows 未返回任何显示屏幕。");
    }

    public static MonitorInfo? FindByDevice(IReadOnlyList<MonitorInfo> monitors, string? deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName))
        {
            return null;
        }

        return monitors.FirstOrDefault(monitor =>
            string.Equals(monitor.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));
    }
}

internal readonly record struct PixelPosition(int Left, int Top);

internal static class OverlayPositioner
{
    private const int Margin = 14;

    public static PixelPosition Calculate(MonitorInfo monitor, AppSettings settings, int windowWidth, int windowHeight)
    {
        var availableX = Math.Max(0, monitor.Width - windowWidth);
        var availableY = Math.Max(0, monitor.Height - windowHeight);
        double x;
        double y;
        switch (settings.PositionAnchor)
        {
            case OverlayAnchor.TopLeft:
                x = Margin;
                y = Margin;
                break;
            case OverlayAnchor.TopRight:
                x = availableX - Margin;
                y = Margin;
                break;
            case OverlayAnchor.BottomLeft:
                x = Margin;
                y = availableY - Margin;
                break;
            case OverlayAnchor.BottomCenter:
                x = availableX / 2.0;
                y = availableY - Margin;
                break;
            case OverlayAnchor.BottomRight:
                x = availableX - Margin;
                y = availableY - Margin;
                break;
            case OverlayAnchor.Custom:
                x = availableX * Math.Clamp(settings.RelativeX, 0, 1);
                y = availableY * Math.Clamp(settings.RelativeY, 0, 1);
                break;
            case OverlayAnchor.TopCenter:
            default:
                x = availableX / 2.0;
                y = Margin;
                break;
        }

        var left = monitor.Left + (int)Math.Round(Math.Clamp(x, 0, availableX));
        var top = monitor.Top + (int)Math.Round(Math.Clamp(y, 0, availableY));
        return new PixelPosition(left, top);
    }

    public static PixelPosition PlaceWindow(IntPtr hwnd, MonitorInfo monitor, AppSettings settings)
    {
        PixelPosition position = default;
        for (var pass = 0; pass < 2; pass++)
        {
            if (!NativeMethods.GetWindowRect(hwnd, out var rect))
            {
                break;
            }

            var width = rect.Width;
            var height = rect.Height;
            position = Calculate(monitor, settings, width, height);
            NativeMethods.SetWindowPos(
                hwnd,
                NativeMethods.HWND_TOPMOST,
                position.Left,
                position.Top,
                0,
                0,
                NativeMethods.SWP_NOSIZE |
                NativeMethods.SWP_NOACTIVATE |
                NativeMethods.SWP_SHOWWINDOW |
                NativeMethods.SWP_NOOWNERZORDER);

            // Moving to a monitor with another DPI can make WPF resize the window
            // (WM_DPICHANGED). If that happened, recompute the anchor once.
            if (!NativeMethods.GetWindowRect(hwnd, out var after) ||
                (after.Width == width && after.Height == height))
            {
                break;
            }
        }

        return position;
    }

    public static void RaiseTopmost(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        NativeMethods.SetWindowPos(
            hwnd,
            NativeMethods.HWND_TOPMOST,
            0,
            0,
            0,
            0,
            NativeMethods.SWP_NOMOVE |
            NativeMethods.SWP_NOSIZE |
            NativeMethods.SWP_NOACTIVATE |
            NativeMethods.SWP_NOOWNERZORDER);
    }

    public static (double RelativeX, double RelativeY) Normalize(NativeMethods.RECT rect, MonitorInfo monitor)
    {
        var availableX = Math.Max(1, monitor.Width - rect.Width);
        var availableY = Math.Max(1, monitor.Height - rect.Height);
        return (
            Math.Clamp((rect.Left - monitor.Left) / (double)availableX, 0, 1),
            Math.Clamp((rect.Top - monitor.Top) / (double)availableY, 0, 1));
    }
}
