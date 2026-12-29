using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Linq;

namespace SlideIsland.Core;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public SettingsStore(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("A settings file path is required.", nameof(filePath));
        }

        FilePath = Path.GetFullPath(filePath);
    }

    public string FilePath { get; }

    /// <summary>
    /// Loads settings, returning defaults and a warning if the file is missing or invalid.
    /// An invalid file is copied aside so a hand-edited configuration is never silently lost.
    /// </summary>
    public AppSettings Load(out string? warning)
    {
        warning = null;
        if (!File.Exists(FilePath))
        {
            return AppSettings.CreateDefault();
        }

        try
        {
            var json = File.ReadAllText(FilePath, Encoding.UTF8);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions)
                           ?? throw new InvalidDataException("设置文件内容为空。");
            settings.NormalizeNulls();
            if (!HasProperty(json, "soundMode"))
            {
                // Older files only had soundEnabled. Preserve their mute choice
                // when introducing the new sound-mode setting.
                settings.SoundMode = settings.SoundEnabled
                    ? AlertSoundMode.System
                    : AlertSoundMode.Silent;
            }
            else
            {
                settings.SoundEnabled = settings.SoundMode != AlertSoundMode.Silent;
            }

            var errors = SettingsValidator.Validate(settings);
            if (errors.Count > 0)
            {
                throw new InvalidDataException(string.Join("；", errors));
            }

            return settings;
        }
        catch (Exception ex)
        {
            var backupPath = TryBackupInvalidFile();
            warning = backupPath is null
                ? $"无法读取设置文件，已恢复默认设置：{ex.Message}"
                : $"无法读取设置文件，已恢复默认设置，原文件已备份为 {backupPath}：{ex.Message}";
            return AppSettings.CreateDefault();
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.NormalizeNulls();
        var errors = SettingsValidator.Validate(settings);
        if (errors.Count > 0)
        {
            throw new InvalidOperationException(string.Join(" ", errors));
        }

        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = FilePath + ".tmp";
        try
        {
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(tempPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tempPath, FilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch
                {
                    // A leftover temp file is harmless.
                }
            }
        }
    }

    private string? TryBackupInvalidFile()
    {
        try
        {
            var directory = Path.GetDirectoryName(FilePath) ?? ".";
            var name = Path.GetFileNameWithoutExtension(FilePath);
            var extension = Path.GetExtension(FilePath);
            var backupPath = Path.Combine(directory, $"{name}.invalid-{DateTime.Now:yyyyMMdd-HHmmss}{extension}");
            File.Copy(FilePath, backupPath, overwrite: false);
            return backupPath;
        }
        catch
        {
            return null;
        }
    }

    private static bool HasProperty(string json, string propertyName)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip,
        });
        return document.RootElement.ValueKind == JsonValueKind.Object &&
               document.RootElement.EnumerateObject().Any(
                   property => string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase));
    }
}
