using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using SlideIsland.App.Services;
using SlideIsland.Core;

namespace SlideIsland.App;

public partial class App : Application
{
    private const string MutexName = @"Local\SlideIsland.SingleInstance.1_0";
    private const string ShowEventName = @"Local\SlideIsland.ShowSettings.1_0";

    private Mutex? _mutex;
    private bool _ownsMutex;
    private EventWaitHandle? _showEvent;
    private Thread? _listener;
    private volatile bool _stopListening;
    private AppController? _controller;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        if (!createdNew)
        {
            try
            {
                using var existingEvent = EventWaitHandle.OpenExisting(ShowEventName);
                existingEvent.Set();
            }
            catch
            {
                // The first instance may still be starting.
            }

            _mutex.Dispose();
            _mutex = null;
            Shutdown(0);
            return;
        }

        _ownsMutex = true;
        try
        {
            // Separate our taskbar window from the "dotnet" host process that
            // starts the managed app in the portable package.
            NativeMethods.SetCurrentProcessExplicitAppUserModelID("SlideIsland.PresentationTimer.1");
        }
        catch
        {
            // The window icon still works on systems without an AppUserModelID.
        }

        DispatcherUnhandledException += Dispatcher_UnhandledException;

        try
        {
            _showEvent = new EventWaitHandle(
                initialState: false,
                EventResetMode.AutoReset,
                ShowEventName);
        }
        catch (Exception ex)
        {
            Log.Info($"Single-instance event unavailable: {ex.Message}");
        }

        try
        {
            var args = AppArgs.Parse(e.Args);
            var dataDirectory = DataDirectoryResolver.Resolve(args);
            Log.Initialize(Path.Combine(dataDirectory.Path, "logs", "app.log"));
            Log.Info($"SlideIsland 1.0.0 starting. silent={args.Silent}");
            Log.Info($"Data directory: {dataDirectory.Path}" +
                     (dataDirectory.Warning is null ? string.Empty : " (fallback)"));
            foreach (var failedAttempt in dataDirectory.FailedAttempts)
            {
                Log.Warn("Data directory unavailable: " + failedAttempt);
            }

            var startupWarnings = new List<string>();
            if (!string.IsNullOrEmpty(dataDirectory.Warning))
            {
                startupWarnings.Add(dataDirectory.Warning);
            }

            var store = new SettingsStore(Path.Combine(dataDirectory.Path, "settings.json"));
            var settings = store.Load(out var warning);
            if (!string.IsNullOrEmpty(warning))
            {
                Log.Warn(warning);
                startupWarnings.Add(warning);
            }

            _controller = new AppController(
                args,
                store,
                settings,
                startupWarnings.Count > 0 ? string.Join("\n", startupWarnings) : null);
            _controller.Initialize();

            if (_showEvent is not null)
            {
                _listener = new Thread(ListenForShowRequest)
                {
                    IsBackground = true,
                    Name = "SlideIsland.SingleInstance",
                };
                _listener.Start();
            }

            if (!args.Silent)
            {
                _controller.ShowSettings();
            }
        }
        catch (Exception ex)
        {
            Log.Error("Fatal startup error", ex);
            var logHint = Log.IsInitialized
                ? $"\n\n详细信息已写入日志：{Log.FilePath}"
                : "\n\n（尚未能初始化日志文件。）";
            MessageBox.Show(
                $"SlideIsland 启动失败：\n{ex.Message}{logHint}",
                "SlideIsland",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private void ListenForShowRequest()
    {
        while (!_stopListening && _showEvent is not null)
        {
            try
            {
                if (!_showEvent.WaitOne(500))
                {
                    continue;
                }
            }
            catch
            {
                break;
            }

            if (_stopListening)
            {
                break;
            }

            try
            {
                Dispatcher.BeginInvoke(
                    new Action(() =>
                    {
                        if (!_stopListening)
                        {
                            _controller?.ShowSettings();
                        }
                    }),
                    DispatcherPriority.Normal);
            }
            catch
            {
                break;
            }
        }
    }

    private void Dispatcher_UnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Unhandled UI exception", e.Exception);
        e.Handled = true;
        try
        {
            if (_controller is not null && !_controller.IsExiting)
            {
                _controller.RequestExit();
            }
            else
            {
                Shutdown(1);
            }
        }
        catch
        {
            Shutdown(1);
        }
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _controller?.PrepareForExit();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _stopListening = true;
        try
        {
            _showEvent?.Set();
        }
        catch
        {
            // Ignore shutdown races.
        }

        try
        {
            _listener?.Join(300);
        }
        catch
        {
            // Ignore shutdown races.
        }

        try
        {
            _controller?.Dispose();
        }
        catch
        {
            // Best effort during shutdown.
        }

        _controller = null;
        _showEvent?.Dispose();
        _showEvent = null;
        if (_mutex is not null)
        {
            if (_ownsMutex)
            {
                try
                {
                    _mutex.ReleaseMutex();
                }
                catch
                {
                    // Ignore shutdown races.
                }
            }

            _mutex.Dispose();
            _mutex = null;
        }

        Log.Info("SlideIsland exited.");
        base.OnExit(e);
    }
}
