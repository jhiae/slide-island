using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace SlideIsland.App.Services;

public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _trialItem;
    private readonly ToolStripMenuItem _restartItem;
    private Icon? _ownedIcon;
    private bool _disposed;

    public TrayService(
        Action openSettings,
        Action toggleTrial,
        Action restart,
        Action exit,
        Func<bool> isTrialRunning,
        Func<bool> hasActiveSession)
    {
        _menu = new ContextMenuStrip
        {
            ShowImageMargin = false,
            Font = new Font("Microsoft YaHei UI", 9.5f),
        };

        var openItem = new ToolStripMenuItem("打开设置") { Font = new Font(_menu.Font, FontStyle.Bold) };
        openItem.Click += (_, _) => Dispatch(openSettings);
        _trialItem = new ToolStripMenuItem("开始试运行");
        _trialItem.Click += (_, _) => Dispatch(toggleTrial);
        _restartItem = new ToolStripMenuItem("重新开始本轮");
        _restartItem.Click += (_, _) => Dispatch(restart);
        var exitItem = new ToolStripMenuItem("退出 SlideIsland");
        exitItem.Click += (_, _) => Dispatch(exit);

        _menu.Items.Add(openItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(_trialItem);
        _menu.Items.Add(_restartItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(exitItem);
        _menu.Opening += (_, _) =>
        {
            _trialItem.Text = isTrialRunning() ? "停止试运行" : "开始试运行";
            _restartItem.Enabled = hasActiveSession();
        };

        _notifyIcon = new NotifyIcon
        {
            ContextMenuStrip = _menu,
            Icon = SystemIcons.Application,
            Text = "SlideIsland · 放映倒计时",
            Visible = true,
        };

        // In the portable package the process is dotnet.exe, so its embedded icon
        // would be generic. The launcher passes our real icon as a loose file.
        try
        {
            var iconPath = Environment.GetEnvironmentVariable("SLIDEISLAND_ICON_PATH");
            if (!string.IsNullOrEmpty(iconPath) && File.Exists(iconPath))
            {
                var fileIcon = new Icon(iconPath);
                _ownedIcon = fileIcon;
                _notifyIcon.Icon = fileIcon;
            }
        }
        catch
        {
            // Fall through to the embedded icon.
        }

        if (_ownedIcon is null)
        {
            try
            {
                // When the app runs through the dotnet host (development runs),
                // the process icon would be the purple .NET icon. Load the
                // embedded clock icon explicitly so the tray matches the app.
                var resource = System.Windows.Application.GetResourceStream(
                    new Uri("pack://application:,,,/Assets/app.ico"));
                if (resource is not null)
                {
                    using var stream = resource.Stream;
                    var resourceIcon = new Icon(stream, SystemInformation.SmallIconSize);
                    _ownedIcon = resourceIcon;
                    _notifyIcon.Icon = resourceIcon;
                }
            }
            catch
            {
                // Fall through to the host/process icon.
            }
        }

        if (_ownedIcon is null)
        {
            try
            {
                var path = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(path))
                {
                    var extracted = Icon.ExtractAssociatedIcon(path);
                    if (extracted is not null)
                    {
                        _ownedIcon = extracted;
                        _notifyIcon.Icon = extracted;
                    }
                }
            }
            catch
            {
                // Fall back to the generic icon when running in an unusual host.
            }
        }

        _notifyIcon.DoubleClick += (_, _) => Dispatch(openSettings);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _ownedIcon?.Dispose();
    }

    private static void Dispatch(Action action)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            dispatcher.BeginInvoke(action);
        }
    }
}
