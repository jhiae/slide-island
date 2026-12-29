using System;
using System.IO;
using System.Text;

namespace SlideIsland.App.Services;

internal static class Log
{
    private static readonly object Gate = new();
    private static string? _filePath;

    public static bool IsInitialized => _filePath is not null;

    public static string? FilePath => _filePath;

    public static void Initialize(string filePath)
    {
        lock (Gate)
        {
            _filePath = filePath;
            var directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            try
            {
                var info = new FileInfo(filePath);
                if (info.Exists && info.Length > 1024 * 1024)
                {
                    File.Move(filePath, filePath + ".old", overwrite: true);
                }
            }
            catch
            {
                // Logging must never stop the application from starting.
            }
        }
    }

    public static void Info(string message) => Write("INFO", message);

    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message, Exception? exception = null)
    {
        var detail = exception is null ? message : $"{message} | {exception.GetType().Name}: {exception.Message}";
        Write("ERROR", detail);
    }

    private static void Write(string level, string message)
    {
        if (_filePath is null)
        {
            return;
        }

        try
        {
            lock (Gate)
            {
                var directory = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";
                File.AppendAllText(_filePath, line, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
        }
        catch
        {
            // Ignore disk/permission failures while logging.
        }
    }
}
