using System;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

namespace SlideIsland.App.Services;

internal static class AutoStartService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SlideIsland";

    public static bool TrySet(bool enable, out string? error)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is null)
            {
                error = "无法打开当前用户的开机启动注册表项。";
                return false;
            }

            if (enable)
            {
                key.SetValue(ValueName, BuildCommand(), RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            error = null;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static string BuildCommand()
    {
        // The portable launcher sets this so Windows starts the launcher (which
        // provides the local runtime) rather than the inner dotnet host directly.
        var launcherPath = Environment.GetEnvironmentVariable("SLIDEISLAND_LAUNCHER_PATH");
        if (!string.IsNullOrWhiteSpace(launcherPath) && File.Exists(launcherPath))
        {
            return $"\"{launcherPath}\" --autostart";
        }

        var executable = Environment.ProcessPath
                         ?? throw new InvalidOperationException("无法确定程序路径。");
        var entryAssembly = Assembly.GetEntryAssembly()?.Location;

        // `dotnet SlideIsland.dll --autostart` is the development-host shape.
        if (string.Equals(Path.GetFileName(executable), "dotnet.exe", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrEmpty(entryAssembly))
        {
            return $"\"{executable}\" \"{entryAssembly}\" --autostart";
        }

        return $"\"{executable}\" --autostart";
    }
}
