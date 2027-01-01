// © 2026 工控菜鸡刘 · ModbusTool · MIT License
namespace ModbusCore.Common;

/// <summary>
/// 文件 schemaVersion 高于当前程序支持的版本：由更新版本的 ModbusTool 创建。
/// 提示文案给出可执行建议；主站工作区/从站配置在可解析时以只读模式打开，绝不覆盖原文件。
/// </summary>
public sealed class UnsupportedSchemaVersionException : ConfigValidationException
{
    public UnsupportedSchemaVersionException(string objectKind, int actualVersion, int supportedVersion)
        : base($"该{objectKind}由更新版本的 ModbusTool 创建（schemaVersion={actualVersion}，当前仅支持 {supportedVersion}）；请升级 ModbusTool 到更新版本后打开。原文件未改动。")
    {
        ObjectKind = objectKind;
        ActualVersion = actualVersion;
        SupportedVersion = supportedVersion;
    }

    public string ObjectKind { get; }

    public int ActualVersion { get; }

    public int SupportedVersion { get; }
}

/// <summary>schemaVersion 兼容判断的公共入口。</summary>
public static class SchemaVersionSupport
{
    public const int CurrentVersion = 1;

    public static bool IsNewer(int actualVersion, int supportedVersion = CurrentVersion) =>
        actualVersion > supportedVersion;

    /// <summary>
    /// 校验 schemaVersion：等于当前版本直接通过；更高版本抛 <see cref="UnsupportedSchemaVersionException"/>；
    /// 更低或非法版本按语义校验失败处理。allowNewer 用于只读兼容打开路径。
    /// </summary>
    public static void EnsureSupported(
        int actualVersion,
        string objectKind,
        int supportedVersion = CurrentVersion,
        bool allowNewer = false)
    {
        if (actualVersion == supportedVersion)
        {
            return;
        }

        if (actualVersion > supportedVersion)
        {
            if (allowNewer)
            {
                return;
            }

            throw new UnsupportedSchemaVersionException(objectKind, actualVersion, supportedVersion);
        }

        throw new ConfigValidationException($"不支持的{objectKind}版本 {actualVersion}（当前仅支持 {supportedVersion}）。");
    }
}
