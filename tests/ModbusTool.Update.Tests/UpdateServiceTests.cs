// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ModbusTool.Update.Tests;

public sealed class UpdateServiceTests
{
    [Fact]
    public void ManifestRejectsHttpAndInvalidSha256()
    {
        UpdateManifest manifest = CreateManifest(CreatePackage(), Sha256(CreatePackage()));
        manifest.Packages["win-x64"].Url = "http://updates.example.test/app.zip";
        Assert.Throws<InvalidDataException>(() => UpdateManifest.Parse(JsonSerializer.Serialize(manifest)));

        manifest = CreateManifest(CreatePackage(), "bad-sha256");
        Assert.Throws<InvalidDataException>(() => UpdateManifest.Parse(JsonSerializer.Serialize(manifest)));
    }

    [Fact]
    public void NewerSettingsSchemaGivesActionableUpgradeMessage()
    {
        UpdateSettings settings = new() { SchemaVersion = 2 };
        InvalidDataException exception = Assert.Throws<InvalidDataException>(() => settings.Validate());
        Assert.Contains("更新版本", exception.Message);
        Assert.Contains("升级", exception.Message);
    }

    [Fact]
    public void ManifestRejectsPrereleaseVersionWithClearMessage()
    {
        // Q-05：客户端清单解析仅支持 x.y.z 数字版本，预发布版本须给出明确提示。
        UpdateManifest manifest = CreateManifest(CreatePackage(), Sha256(CreatePackage()));
        manifest.Version = "1.3.0-beta.1";
        InvalidDataException exception = Assert.Throws<InvalidDataException>(
            () => UpdateManifest.Parse(JsonSerializer.Serialize(manifest)));
        Assert.Contains("预发布", exception.Message);
    }

    [Fact]
    public void ManifestAcceptsNumericVersionAndParsesIt()
    {
        UpdateManifest manifest = CreateManifest(CreatePackage(), Sha256(CreatePackage()));
        manifest.Version = "1.2.10";
        UpdateManifest parsed = UpdateManifest.Parse(JsonSerializer.Serialize(manifest));
        Assert.Equal(new Version(1, 2, 10), parsed.GetVersion());
    }

    [Fact]
    public async Task CheckReadsManifestAndSelectsCurrentArchitecture()
    {
        byte[] package = CreatePackage();
        UpdateManifest manifest = CreateManifest(package, Sha256(package));
        using UpdateService service = new(new FakeHandler(_ => JsonResponse(manifest)));

        UpdateCheckResult result = await service.CheckAsync(
            "https://updates.example.test/update.json",
            new Version(1, 0, 0));

        Assert.True(result.UpdateAvailable);
        Assert.Equal(new Version(1, 1, 0), result.LatestVersion);
        Assert.Equal(package.LongLength, result.Package.Size);
        Assert.Equal(CurrentRuntimeIdentifier(), result.RuntimeIdentifier);
    }

    [Fact]
    public async Task CheckSelectsChannelMatchingTargetFramework()
    {
        // Q-05 漏网：net6 客户端必须选 win-*-net6，不能拿到 Setup-net8。
        byte[] package = CreatePackage();
        string sha = Sha256(package);
        string architecture = RuntimeInformation.OSArchitecture == Architecture.X86 ? "win-x86" : "win-x64";
        UpdateManifest manifest = new()
        {
            Version = "1.1.0",
            Packages = new Dictionary<string, UpdatePackage>(StringComparer.OrdinalIgnoreCase)
            {
                [architecture] = new UpdatePackage
                {
                    Url = "https://updates.example.test/net8-setup.exe",
                    Sha256 = sha,
                    Size = package.LongLength
                },
                [architecture + "-net6"] = new UpdatePackage
                {
                    Url = "https://updates.example.test/net6-setup.exe",
                    Sha256 = sha,
                    Size = package.LongLength
                }
            }
        };
        using UpdateService service = new(new FakeHandler(_ => JsonResponse(manifest)));

        UpdateCheckResult result = await service.CheckAsync(
            "https://updates.example.test/update.json",
            new Version(1, 0, 0));

#if NET6_0
        Assert.Equal(architecture + "-net6", result.RuntimeIdentifier);
        Assert.EndsWith("net6-setup.exe", result.Package.Url, StringComparison.Ordinal);
#else
        Assert.Equal(architecture, result.RuntimeIdentifier);
        Assert.EndsWith("net8-setup.exe", result.Package.Url, StringComparison.Ordinal);
#endif
    }

    [Fact]
    public void RuntimeIdentifierMapsArm64ToX64EmulationChannel()
    {
#if NET6_0
        Assert.Equal("win-x64-net6", UpdateService.GetRuntimeIdentifier(Architecture.Arm64));
#else
        Assert.Equal("win-x64", UpdateService.GetRuntimeIdentifier(Architecture.Arm64));
#endif
        Assert.Throws<PlatformNotSupportedException>(() => UpdateService.GetRuntimeIdentifier(Architecture.X86));
        Assert.Throws<PlatformNotSupportedException>(() => UpdateService.GetRuntimeIdentifier(Architecture.Arm));
    }

    [Fact]
    public async Task CheckMissingRuntimeChannelHasReadableMessage()
    {
        byte[] package = CreatePackage();
        string sha = Sha256(package);
        string otherChannel = RuntimeInformation.OSArchitecture == Architecture.X86 ? "win-x64" : "win-x86";
        UpdateManifest manifest = new()
        {
            Version = "1.1.0",
            Packages = new Dictionary<string, UpdatePackage>(StringComparer.OrdinalIgnoreCase)
            {
                [otherChannel] = new UpdatePackage
                {
                    Url = "https://updates.example.test/app.zip",
                    Sha256 = sha,
                    Size = package.LongLength
                }
            }
        };
        using UpdateService service = new(new FakeHandler(_ => JsonResponse(manifest)));

        InvalidDataException exception = await Assert.ThrowsAsync<InvalidDataException>(() => service.CheckAsync(
            "https://updates.example.test/update.json",
            new Version(1, 0, 0)));
        Assert.Contains("不包含当前平台", exception.Message);
        Assert.Contains(CurrentRuntimeIdentifier(), exception.Message);
    }

    [Fact]
    public async Task CheckTreatsThreePartAndFourPartVersionsAsEqual()
    {
        byte[] package = CreatePackage();
        UpdateManifest manifest = CreateManifest(package, Sha256(package));
        manifest.Version = "1.0.0";
        using UpdateService service = new(new FakeHandler(_ => JsonResponse(manifest)));

        UpdateCheckResult result = await service.CheckAsync(
            "https://updates.example.test/update.json",
            new Version(1, 0, 0, 0));

        Assert.False(result.UpdateAvailable);
    }

    [Fact]
    public async Task PrepareVerifiesSha256AndExtractsMainProgramAndUpdater()
    {
        byte[] package = CreatePackage();
        using UpdateService service = new(new FakeHandler(_ => ByteResponse(package)));

        PreparedUpdate prepared = await service.PrepareAsync(
            CreateCheckResult(package, Sha256(package)),
            new UpdateSettings());

        Assert.Equal(package.LongLength, new FileInfo(prepared.PackagePath).Length);
        Assert.True(File.Exists(Path.Combine(prepared.SourceDirectory, "ModbusTool.exe")));
        Assert.True(File.Exists(prepared.UpdaterPath));
        Assert.Equal("new-main", File.ReadAllText(Path.Combine(prepared.SourceDirectory, "ModbusTool.exe")));
    }

    [Fact]
    public async Task PrepareRejectsSha256Mismatch()
    {
        byte[] package = CreatePackage();
        using UpdateService service = new(new FakeHandler(_ => ByteResponse(package)));

        InvalidDataException exception = await Assert.ThrowsAsync<InvalidDataException>(() => service.PrepareAsync(
            CreateCheckResult(package, new string('0', 64)),
            new UpdateSettings()));

        Assert.Contains("SHA256", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CheckRejectsHttpsToHttpRedirect()
    {
        using UpdateService service = new(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.Redirect)
        {
            Headers = { Location = new Uri("http://updates.example.test/update.json") }
        }));

        await Assert.ThrowsAsync<InvalidDataException>(() => service.CheckAsync(
            "https://updates.example.test/update.json",
            new Version(1, 0, 0)));
    }

    [Fact]
    public async Task PrepareRejectsZipTraversal()
    {
        byte[] package = CreatePackage(includeTraversal: true);
        using UpdateService service = new(new FakeHandler(_ => ByteResponse(package)));

        InvalidDataException exception = await Assert.ThrowsAsync<InvalidDataException>(() => service.PrepareAsync(
            CreateCheckResult(package, Sha256(package)),
            new UpdateSettings()));

        Assert.Contains("非法路径", exception.Message);
    }

    [Fact]
    public async Task CheckFailure404HasReadableCauseAndSuggestion()
    {
        using UpdateService service = new(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
        HttpRequestException exception = await Assert.ThrowsAsync<HttpRequestException>(() => service.CheckAsync(
            UpdateSettings.DefaultManifestUrl,
            new Version(1, 0, 0)));

        Assert.Contains("HTTP 404", exception.Message);
        Assert.Contains("可能原因", exception.Message);
        Assert.Contains("建议", exception.Message);
    }

    [Fact]
    public async Task CheckFailureNetworkDownHasReadableCauseAndSuggestion()
    {
        using UpdateService service = new(new FakeHandler(_ =>
            throw new HttpRequestException("No such host is known", new SocketException((int)SocketError.HostNotFound))));
        HttpRequestException exception = await Assert.ThrowsAsync<HttpRequestException>(() => service.CheckAsync(
            UpdateSettings.DefaultManifestUrl,
            new Version(1, 0, 0)));

        Assert.Contains("断网", exception.Message);
        Assert.Contains("可能原因", exception.Message);
        Assert.Contains("建议", exception.Message);
    }

    [Fact]
    public async Task CheckFailureCertificateErrorHasReadableCauseAndSuggestion()
    {
        using UpdateService service = new(new FakeHandler(_ =>
            throw new HttpRequestException("SSL connection could not be established", new AuthenticationException("invalid certificate"))));
        HttpRequestException exception = await Assert.ThrowsAsync<HttpRequestException>(() => service.CheckAsync(
            UpdateSettings.DefaultManifestUrl,
            new Version(1, 0, 0)));

        Assert.Contains("证书", exception.Message);
        Assert.Contains("可能原因", exception.Message);
        Assert.Contains("建议", exception.Message);
    }

    [Fact]
    public void UpdateSettingsDefaultManifestIsHttpsGitHubReleaseAsset()
    {
        UpdateSettings settings = new();
        Assert.StartsWith("https://github.com/dabaogg699/ModbusTool/releases/", settings.ManifestUrl);
        Assert.EndsWith("/update-manifest.json", settings.ManifestUrl);
        Assert.False(settings.AutoCheck);
        settings.Validate();
    }

    [Fact]
    public async Task PrepareFailureCleansTemporaryDirectory()
    {
        byte[] package = CreatePackage();
        // 使用独立临时根目录，避免与并行运行的测试/TFM 共享 %TEMP%\ModbusTool\updates 互相误判残留。
        string updatesRoot = Path.Combine(Path.GetTempPath(), "ModbusTool", "updates-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            using UpdateService service = new(new FakeHandler(_ => ByteResponse(package)), updatesRoot);

            await Assert.ThrowsAsync<InvalidDataException>(() => service.PrepareAsync(
                CreateCheckResult(package, new string('0', 64)),
                new UpdateSettings()));

            string[] remaining = Directory.Exists(updatesRoot)
                ? Directory.GetDirectories(updatesRoot)
                : [];
            Assert.Empty(remaining);
        }
        finally
        {
            if (Directory.Exists(updatesRoot))
            {
                Directory.Delete(updatesRoot, recursive: true);
            }
        }
    }

    [Fact]
    public async Task PrepareSha256MismatchIsReadable()
    {
        byte[] package = CreatePackage();
        using UpdateService service = new(new FakeHandler(_ => ByteResponse(package)));

        InvalidDataException exception = await Assert.ThrowsAsync<InvalidDataException>(() => service.PrepareAsync(
            CreateCheckResult(package, new string('0', 64)),
            new UpdateSettings()));

        Assert.Contains("SHA256", exception.Message);
        Assert.Contains("可能原因", exception.Message);
        Assert.Contains("建议", exception.Message);
    }

    private static UpdateCheckResult CreateCheckResult(byte[] package, string sha256)
    {
        UpdateManifest manifest = CreateManifest(package, sha256);
        string rid = CurrentRuntimeIdentifier();
        return new UpdateCheckResult(true, new Version(1, 0, 0), new Version(1, 1, 0), manifest, manifest.Packages[rid], rid);
    }

    private static string CurrentRuntimeIdentifier()
    {
        string architecture = RuntimeInformation.OSArchitecture == Architecture.X86 ? "win-x86" : "win-x64";
#if NET6_0
        return architecture + "-net6";
#else
        return architecture;
#endif
    }

    private static UpdateManifest CreateManifest(byte[] package, string sha256)
    {
        UpdatePackage updatePackage = new()
        {
            Url = "https://updates.example.test/app.zip",
            Sha256 = sha256,
            Size = package.LongLength
        };
        return new UpdateManifest
        {
            Version = "1.1.0",
            Packages = new Dictionary<string, UpdatePackage>(StringComparer.OrdinalIgnoreCase)
            {
                ["win-x64"] = updatePackage,
                ["win-x86"] = updatePackage,
                ["win-x64-net6"] = updatePackage,
                ["win-x86-net6"] = updatePackage
            }
        };
    }

    private static byte[] CreatePackage(bool includeTraversal = false)
    {
        using MemoryStream stream = new();
        using (ZipArchive archive = new(stream, ZipArchiveMode.Create, true))
        {
            WriteEntry(archive, "ModbusTool.exe", "new-main");
            WriteEntry(archive, "ModbusTool.Updater.exe", "new-updater");
            WriteEntry(archive, "update-settings.json", "{\"SchemaVersion\":1}");
            if (includeTraversal)
            {
                WriteEntry(archive, "../outside.txt", "invalid");
            }
        }

        return stream.ToArray();
    }

    private static void WriteEntry(ZipArchive archive, string name, string content)
    {
        ZipArchiveEntry entry = archive.CreateEntry(name);
        using StreamWriter writer = new(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private static HttpResponseMessage JsonResponse(UpdateManifest manifest) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(manifest), Encoding.UTF8, "application/json")
    };

    private static HttpResponseMessage ByteResponse(byte[] bytes) => new(HttpStatusCode.OK)
    {
        Content = new ByteArrayContent(bytes)
    };

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responseFactory(request));
    }
}
