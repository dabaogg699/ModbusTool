// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.Text.Json;

namespace ModbusTool.Update;

public sealed class UpdateSettings
{
    /// <summary>GitHub Releases 最新版资产中的更新清单地址（默认值，可在 update-settings.json 覆盖）。</summary>
    public const string DefaultManifestUrl = "https://github.com/dabaogg699/ModbusTool/releases/latest/download/update-manifest.json";

    /// <summary>检查到新版本后跳转的下载页面（仅提醒并跳转，G14 第一步不做静默替换）。</summary>
    public const string ReleasePageUrl = "https://github.com/dabaogg699/ModbusTool/releases/latest";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public int SchemaVersion { get; set; } = 1;
    public string ManifestUrl { get; set; } = DefaultManifestUrl;
    public bool AutoCheck { get; set; }
    public bool Silent { get; set; } = true;
    public long MaximumPackageBytes { get; set; } = 512 * 1024 * 1024;
    public long MaximumExtractedBytes { get; set; } = 1024 * 1024 * 1024;

    public static async Task<UpdateSettings> LoadAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentGuard.ThrowIfNullOrWhiteSpace(filePath);
        if (!File.Exists(filePath))
        {
            return new UpdateSettings();
        }

        string json = await File.ReadAllTextAsync(filePath, cancellationToken).ConfigureAwait(false);
        UpdateSettings settings;
        try
        {
            settings = JsonSerializer.Deserialize<UpdateSettings>(json, SerializerOptions)
                ?? throw new InvalidDataException("更新设置为空。");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("更新设置 JSON 格式无效。", exception);
        }

        settings.Validate();
        return settings;
    }

    public void Validate()
    {
        if (SchemaVersion != 1)
        {
            throw new InvalidDataException(
                $"该更新设置由更新版本创建（schemaVersion={SchemaVersion}，当前仅支持 1）；请升级 ModbusTool 到更新版本。");
        }

        if (!string.IsNullOrWhiteSpace(ManifestUrl))
        {
            UpdateUri.ValidateHttps(ManifestUrl, "更新清单地址");
        }

        if (MaximumPackageBytes <= 0 || MaximumExtractedBytes <= 0
            || MaximumExtractedBytes < MaximumPackageBytes)
        {
            throw new InvalidDataException("更新下载和解压大小限制无效。");
        }
    }
}
