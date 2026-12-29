using System;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using SlideIsland.Core;

namespace SlideIsland.App.Services;

internal static class SoundService
{
    private const uint SndAsync = 0x0001;
    private const uint SndNoDefault = 0x0002;
    private const uint SndFileName = 0x00020000;

    [DllImport("winmm.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PlaySound(string? sound, IntPtr module, uint flags);

    public static string? ResolvePath(string? customSoundPath, string? dataDirectory)
    {
        if (string.IsNullOrWhiteSpace(customSoundPath))
        {
            return null;
        }

        var path = customSoundPath.Trim();
        if (!Path.IsPathRooted(path))
        {
            path = Path.Combine(dataDirectory ?? AppContext.BaseDirectory, path);
        }

        try
        {
            return Path.GetFullPath(path);
        }
        catch
        {
            return null;
        }
    }

    public static bool Play(
        AlertSoundMode mode,
        string? customSoundPath,
        bool final,
        string? dataDirectory)
    {
        try
        {
            switch (mode)
            {
                case AlertSoundMode.Silent:
                    return true;
                case AlertSoundMode.Custom:
                {
                    var path = ResolvePath(customSoundPath, dataDirectory);
                    if (path is null || !File.Exists(path))
                    {
                        return false;
                    }

                    // PlaySound supports WAV (PCM) and plays asynchronously.
                    return PlaySound(path, IntPtr.Zero, SndFileName | SndAsync | SndNoDefault);
                }
                default:
                    if (final)
                    {
                        SystemSounds.Hand.Play();
                    }
                    else
                    {
                        SystemSounds.Exclamation.Play();
                    }

                    return true;
            }
        }
        catch
        {
            return false;
        }
    }

    public static void Stop()
    {
        try
        {
            PlaySound(null, IntPtr.Zero, 0);
        }
        catch
        {
            // Stopping a preview must be safe in every environment.
        }
    }
}
