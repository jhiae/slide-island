using System;
using System.Collections.Generic;
using System.IO;

namespace SlideIsland.App.Services;

internal sealed record DataDirectoryResolution(
    string Path,
    string? Warning,
    IReadOnlyList<string> FailedAttempts);

/// <summary>
/// Picks a directory for settings and logs. The preferred location can be
/// blocked by a restricted host (for example a sandboxed or managed desktop), so
/// the default path falls back to a portable/app-local data folder and finally
/// the user's temporary directory instead of failing to start.
/// </summary>
internal static class DataDirectoryResolver
{
    public static DataDirectoryResolution Resolve(AppArgs args)
    {
        if (!string.IsNullOrWhiteSpace(args.DataDirectory))
        {
            return RequireWritable(Path.GetFullPath(args.DataDirectory), "命令行 --data-dir");
        }

        var environmentOverride = Environment.GetEnvironmentVariable("SLIDEISLAND_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(environmentOverride))
        {
            return RequireWritable(Path.GetFullPath(environmentOverride), "环境变量 SLIDEISLAND_DATA_DIR");
        }

        var candidates = new List<(string Label, string Path)>();
        var portableRoot = Environment.GetEnvironmentVariable("SLIDEISLAND_PORTABLE_ROOT");
        if (!string.IsNullOrWhiteSpace(portableRoot))
        {
            candidates.Add(("便携目录 data", Path.Combine(portableRoot, "data")));
            var localData = LocalDataPath();
            if (localData is not null)
            {
                candidates.Add(("用户本地数据目录", localData));
            }

            candidates.Add(("临时目录", TempDataPath()));
        }
        else
        {
            var localData = LocalDataPath();
            if (localData is not null)
            {
                candidates.Add(("用户本地数据目录", localData));
            }

            candidates.Add(("程序目录 data", Path.Combine(AppContext.BaseDirectory, "data")));
            candidates.Add(("临时目录", TempDataPath()));
        }

        var failures = new List<string>();
        foreach (var (label, path) in candidates)
        {
            if (TryPrepareWritable(path, out var error))
            {
                var warning = failures.Count == 0
                    ? null
                    : $"默认数据目录不可写，设置与日志已改存到「{label}」：{path}";
                return new DataDirectoryResolution(path, warning, failures);
            }

            failures.Add($"{label}（{path}）：{error}");
        }

        throw new IOException(
            "找不到可写的数据目录。已尝试：\n" + string.Join("\n", failures));
    }

    private static DataDirectoryResolution RequireWritable(string path, string source)
    {
        if (!TryPrepareWritable(path, out var error))
        {
            throw new IOException($"{source} 指定的数据目录不可写：{path}\n{error}");
        }

        return new DataDirectoryResolution(path, null, []);
    }

    private static string? LocalDataPath()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return string.IsNullOrWhiteSpace(root) ? null : Path.Combine(root, "SlideIsland");
    }

    private static string TempDataPath() => Path.Combine(Path.GetTempPath(), "SlideIsland");

    private static bool TryPrepareWritable(string path, out string error)
    {
        error = string.Empty;
        string? probe = null;
        try
        {
            Directory.CreateDirectory(path);
            probe = Path.Combine(path, $".write-test-{Environment.ProcessId}-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "SlideIsland");
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
        finally
        {
            if (probe is not null)
            {
                try
                {
                    File.Delete(probe);
                }
                catch
                {
                    // A leftover tiny probe file is harmless.
                }
            }
        }
    }
}
