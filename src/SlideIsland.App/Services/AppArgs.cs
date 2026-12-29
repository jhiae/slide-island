using System;

namespace SlideIsland.App.Services;

public sealed record AppArgs(string? DataDirectory, bool Silent)
{
    public static AppArgs Parse(string[] args)
    {
        string? dataDirectory = null;
        var silent = false;
        for (var index = 0; index < args.Length; index++)
        {
            var arg = args[index];
            if (string.Equals(arg, "--data-dir", StringComparison.OrdinalIgnoreCase) &&
                index + 1 < args.Length)
            {
                dataDirectory = args[index + 1];
                index++;
            }
            else if (string.Equals(arg, "--autostart", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(arg, "--silent", StringComparison.OrdinalIgnoreCase))
            {
                silent = true;
            }
        }

        return new AppArgs(dataDirectory, silent);
    }
}
