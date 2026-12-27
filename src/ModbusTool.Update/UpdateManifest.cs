// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.Text.Json;

namespace ModbusTool.Update;

public sealed class UpdateManifest
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public int SchemaVersion { get; set; } = 1;
    public string Version { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public Dictionary<string, UpdatePackage> Packages { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static UpdateManifest Parse(string json)
    {
        UpdateManifest manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<UpdateManifest>(json, SerializerOptions)
                ?? throw new InvalidDataException("更新清单为空。");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("更新清单 JSON 格式无效。", exception);
        }

        manifest.Validate();
        return manifest;
    }

    public Version GetVersion()
    {
        if (!System.Version.TryParse(Version, out Version? version))
        {
            throw new InvalidDataException($"更新清单中的版本号无效：{Version}");
        }

        return version;
    }

    public UpdatePackage GetPackage(string runtimeIdentifier)
    {
        ArgumentGuard.ThrowIfNullOrWhiteSpace(runtimeIdentifier);
        if (!Packages.TryGetValue(runtimeIdentifier, out UpdatePackage? package))
        {
            throw new InvalidDataException($"更新清单不包含当前平台 {runtimeIdentifier} 的安装包。");
        }

        package.Validate();
        return package;
    }

    private void Validate()
    {
        if (SchemaVersion != 1)
        {
            throw new InvalidDataException($"不支持的更新清单版本 {SchemaVersion}。");
        }

        if (string.IsNullOrWhiteSpace(Version) || Version.Contains('-', StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                "更新清单暂不支持预发布版本号（例如 1.3.0-beta.1），当前仅支持 x.y.z 数字版本。");
        }

        if (!System.Version.TryParse(Version, out _))
        {
            throw new InvalidDataException("更新清单中的版本号无效，必须使用例如 1.0.1 的数字版本。");
        }

        if (Packages is null || Packages.Count == 0)
        {
            throw new InvalidDataException("更新清单未包含任何安装包。");
        }

        foreach ((string runtimeIdentifier, UpdatePackage package) in Packages)
        {
            if (string.IsNullOrWhiteSpace(runtimeIdentifier) || package is null)
            {
                throw new InvalidDataException("更新清单包含无效的平台或安装包。");
            }

            package.Validate();
        }
    }
}

public sealed class UpdatePackage
{
    public string Url { get; set; } = string.Empty;
    public string Sha256 { get; set; } = string.Empty;
    public long Size { get; set; }

    public void Validate()
    {
        UpdateUri.ValidateHttps(Url, "安装包地址");
        if (Sha256 is null || Sha256.Length != 64 || !Sha256.All(Uri.IsHexDigit))
        {
            throw new InvalidDataException("安装包 SHA256 必须是 64 位十六进制文本。");
        }

        if (Size <= 0)
        {
            throw new InvalidDataException("安装包大小必须大于零。");
        }
    }
}

public static class UpdateUri
{
    public static Uri ValidateHttps(string value, string fieldName)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? uri)
            || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(uri.Host))
        {
            throw new InvalidDataException($"{fieldName}必须是绝对 HTTPS 地址。");
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new InvalidDataException($"{fieldName}不能包含用户名或密码。");
        }

        return uri;
    }
}
