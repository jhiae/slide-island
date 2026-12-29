using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SlideIsland.App.Services;

/// <summary>
/// Small dependency-free microphone recorder using the Windows MCI waveaudio
/// device. It records into a temporary WAV and copies the result on save. If a
/// machine has no usable microphone/device, Start returns a friendly error and
/// the caller can still pick an existing WAV file.
/// </summary>
internal sealed class AudioRecorder : IDisposable
{
    private readonly string _alias = "slideislandrec" + Environment.ProcessId;
    private readonly string _tempPath;
    private bool _open;
    private bool _disposed;

    public AudioRecorder()
    {
        _tempPath = Path.Combine(
            Path.GetTempPath(),
            $"SlideIsland-record-{Environment.ProcessId}-{Guid.NewGuid():N}.wav");
    }

    public bool IsRecording => _open;

    public bool Start(out string error)
    {
        error = string.Empty;
        CloseDevice();
        DeleteTemp();
        if (!Send($"open new type waveaudio alias {_alias}", out error))
        {
            return false;
        }

        _open = true;
        if (!Send($"record {_alias}", out error))
        {
            CloseDevice();
            return false;
        }

        return true;
    }

    public bool StopAndSave(string destinationPath, out string error)
    {
        error = string.Empty;
        if (!_open)
        {
            error = "当前没有正在进行的录音。";
            return false;
        }

        if (!Send($"stop {_alias}", out error))
        {
            CloseDevice();
            DeleteTemp();
            return false;
        }

        DeleteTemp();
        if (!Send($"save {_alias} \"{_tempPath}\"", out error))
        {
            CloseDevice();
            DeleteTemp();
            return false;
        }

        CloseDevice();
        try
        {
            if (!File.Exists(_tempPath) || new FileInfo(_tempPath).Length <= 44)
            {
                error = "录音文件为空或无法读取，请确认已正确连接麦克风。";
                return false;
            }

            var directory = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.Copy(_tempPath, destinationPath, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
        finally
        {
            DeleteTemp();
        }
    }

    public void Cancel()
    {
        if (_open)
        {
            Send($"stop {_alias}", out _);
            Send($"close {_alias}", out _);
            _open = false;
        }

        DeleteTemp();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Cancel();
    }

    private void CloseDevice()
    {
        if (_open)
        {
            Send($"close {_alias}", out _);
            _open = false;
        }
    }

    private void DeleteTemp()
    {
        try
        {
            if (File.Exists(_tempPath))
            {
                File.Delete(_tempPath);
            }
        }
        catch
        {
            // A leftover recording temp file is harmless.
        }
    }

    private static bool Send(string command, out string error)
    {
        error = string.Empty;
        var result = new StringBuilder(512);
        var code = MciSendString(command, result, result.Capacity, IntPtr.Zero);
        if (code == 0)
        {
            return true;
        }

        var message = new StringBuilder(512);
        try
        {
            MciGetErrorString(code, message, message.Capacity);
        }
        catch
        {
            // Use the numeric code below.
        }

        error = message.Length > 0
            ? $"{message}（MCI {code}）"
            : $"录音设备错误（MCI {code}）";
        return false;
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "mciSendStringW")]
    private static extern int MciSendString(
        string command,
        StringBuilder? returnString,
        int returnLength,
        IntPtr hwndCallback);

    [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "mciGetErrorStringW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MciGetErrorString(int errorCode, StringBuilder buffer, int bufferSize);
}
