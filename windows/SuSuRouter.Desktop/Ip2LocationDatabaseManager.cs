using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IP2Location;

namespace SuSuRouter.Desktop;

/// <summary>Stores the IP2Location download token with Windows DPAPI and safely refreshes licensed BIN files.</summary>
public sealed class Ip2LocationDatabaseManager
{
    private const string ProductDirectory = "SuSuRouter";
    private const string GeoDirectory = "geoip";
    private const long MaxArchiveBytes = 512L * 1024 * 1024;
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("SuSuRouter/IP2Location/token/v1");
    private static readonly SemaphoreSlim UpdateGate = new(1, 1);
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = true })
    {
        Timeout = TimeSpan.FromMinutes(10)
    };

    private static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ProductDirectory);
    private static readonly string DatabaseDirectory = Path.Combine(Root, GeoDirectory);
    private static readonly string TokenPath = Path.Combine(Root, "ip2location-token.dpapi");

    private static readonly Package[] Packages =
    [
        new("DB11LITEBIN", "IP2LOCATION-LITE-DB11.BIN", false, false),
        new("DB11LITEBINIPV6", "IP2LOCATION-LITE-DB11.IPV6.BIN", false, true),
        new("DBASNLITEBIN", "IP2LOCATION-LITE-ASN.BIN", true, false),
        new("DBASNLITEBINIPV6", "IP2LOCATION-LITE-ASN.IPV6.BIN", true, true)
    ];

    public bool HasSavedToken => File.Exists(TokenPath);

    public void SaveToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 512 ||
            token.Any(char.IsControl) || token.Any(char.IsWhiteSpace))
            throw new ArgumentException("下载令牌格式无效。");

        Directory.CreateDirectory(Root);
        var encrypted = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(token.Trim()), Entropy, DataProtectionScope.CurrentUser);
        var temp = TokenPath + ".tmp";
        File.WriteAllBytes(temp, encrypted);
        if (File.Exists(TokenPath)) File.Replace(temp, TokenPath, null);
        else File.Move(temp, TokenPath);
    }

    public async Task<object> UpdateIfDueAsync(CancellationToken cancellationToken)
    {
        if (!HasSavedToken)
            return new { status = "skipped_no_token", message = "未保存下载令牌，自动更新未启用。" };

        var refreshAfter = DateTime.UtcNow - TimeSpan.FromDays(20);
        var due = Packages.Any(package =>
        {
            var path = Path.Combine(DatabaseDirectory, package.TargetName);
            return !File.Exists(path) || File.GetLastWriteTimeUtc(path) < refreshAfter;
        });

        if (!due)
            return new { status = "up_to_date", message = "本地数据库仍在自动更新周期内。" };

        return await UpdateAsync(cancellationToken);
    }

    public async Task<object> UpdateAsync(CancellationToken cancellationToken)
    {
        await UpdateGate.WaitAsync(cancellationToken);
        try
        {
            return await UpdateCoreAsync(cancellationToken);
        }
        finally
        {
            UpdateGate.Release();
        }
    }

    private async Task<object> UpdateCoreAsync(CancellationToken cancellationToken)
    {
        var token = ReadToken();
        if (string.IsNullOrWhiteSpace(token))
            throw new InvalidOperationException("尚未保存 IP2Location 下载令牌。请先在控制台设置中保存令牌。");

        Directory.CreateDirectory(DatabaseDirectory);
        var staging = Path.Combine(DatabaseDirectory, ".update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        var backups = new List<(string Target, string Backup)>();
        var installed = new List<string>();

        try
        {
            foreach (var package in Packages)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await DownloadAndExtractAsync(package, token, staging, cancellationToken);
            }

            // Validate every staged BIN before touching the currently working databases.
            foreach (var package in Packages)
                ValidateDatabase(Path.Combine(staging, package.TargetName), package.IsAsn, package.IsIpv6);

            // Close memory-mapped readers before replacing their files on Windows.
            AsnLookup.ReleaseDatabaseReadersForUpdate();

            // Stage and validate all four packages first; keep rollback copies while installing.
            foreach (var package in Packages)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var source = Path.Combine(staging, package.TargetName);
                var target = Path.Combine(DatabaseDirectory, package.TargetName);
                var backup = target + ".previous";
                if (File.Exists(backup)) File.Delete(backup);
                if (File.Exists(target))
                {
                    File.Move(target, backup);
                    backups.Add((target, backup));
                }

                try
                {
                    File.Move(source, target);
                    installed.Add(target);
                }
                catch
                {
                    if (File.Exists(backup)) File.Move(backup, target);
                    throw;
                }
            }

            foreach (var item in backups)
            {
                try { if (File.Exists(item.Backup)) File.Delete(item.Backup); }
                catch (IOException) { /* A stale backup is safer than rolling back a valid update. */ }
                catch (UnauthorizedAccessException) { }
            }

            return new
            {
                status = "updated",
                database_directory = DatabaseDirectory,
                files = Packages.Select(x => x.TargetName).ToArray(),
                updated_at_utc = DateTimeOffset.UtcNow
            };
        }
        catch
        {
            foreach (var target in installed)
                if (File.Exists(target)) File.Delete(target);
            foreach (var item in backups.AsEnumerable().Reverse())
                if (File.Exists(item.Backup)) File.Move(item.Backup, item.Target, true);
            throw;
        }
        finally
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
            foreach (var item in backups)
                try { if (File.Exists(item.Backup)) File.Delete(item.Backup); } catch { }
        }
    }

    private static string? ReadToken()
    {
        try
        {
            if (!File.Exists(TokenPath)) return null;
            var encrypted = File.ReadAllBytes(TokenPath);
            var clear = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
            try { return Encoding.UTF8.GetString(clear); }
            finally { CryptographicOperations.ZeroMemory(clear); }
        }
        catch (CryptographicException)
        {
            throw new InvalidOperationException("本机下载令牌无法解密。请重新保存令牌。");
        }
    }

    private static async Task DownloadAndExtractAsync(
        Package package, string token, string staging, CancellationToken cancellationToken)
    {
        var uri = new Uri("https://www.ip2location.com/download/?token=" +
            Uri.EscapeDataString(token) + "&file=" + Uri.EscapeDataString(package.Code));

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        var finalUri = response.RequestMessage?.RequestUri;
        if (finalUri is null || finalUri.Scheme != Uri.UriSchemeHttps ||
            !(finalUri.Host.Equals("www.ip2location.com", StringComparison.OrdinalIgnoreCase) ||
              finalUri.Host.Equals("ip2location.5d193fbd9b158504f07026ff6808d20f.r2.cloudflarestorage.com", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("下载重定向目标不在 IP2Location 官方 HTTPS 域名范围内。");

        if (response.Content.Headers.ContentLength is long length && (length <= 0 || length > MaxArchiveBytes))
            throw new InvalidDataException("数据库压缩包大小超出允许范围。");

        var zipPath = Path.Combine(staging, package.Code + ".zip");
        await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
        await using (var output = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
        {
            var buffer = new byte[81920];
            long total = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
            {
                total += read;
                if (total > MaxArchiveBytes) throw new InvalidDataException("数据库压缩包超过 512 MiB 限制。");
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
        }

        using var archive = ZipFile.OpenRead(zipPath);
        var candidates = archive.Entries.Where(entry =>
            entry.FullName.EndsWith(".BIN", StringComparison.OrdinalIgnoreCase) &&
            !entry.FullName.EndsWith("/", StringComparison.Ordinal)).ToArray();

        var match = candidates.FirstOrDefault(entry =>
        {
            var name = Path.GetFileName(entry.FullName);
            var isAsn = name.Contains("ASN", StringComparison.OrdinalIgnoreCase);
            var isV6 = name.Contains("IPV6", StringComparison.OrdinalIgnoreCase);
            var isDb11 = name.Contains("DB11", StringComparison.OrdinalIgnoreCase);
            return package.IsAsn ? isAsn && isV6 == package.IsIpv6 : isDb11 && isV6 == package.IsIpv6;
        });

        if (match is null || match.Length <= 0 || match.Length > MaxArchiveBytes)
            throw new InvalidDataException($"压缩包 {package.Code} 中没有找到预期的 BIN 数据文件。");

        var destination = Path.Combine(staging, package.TargetName);
        await using var entryStream = match.Open();
        await using var fileStream = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        await entryStream.CopyToAsync(fileStream, cancellationToken);
        await fileStream.FlushAsync(cancellationToken);
        File.Delete(zipPath);
    }

    private static void ValidateDatabase(string path, bool isAsn, bool isIpv6)
    {
        if (!File.Exists(path) || new FileInfo(path).Length < 64)
            throw new InvalidDataException("下载的数据库文件为空或不完整。");

        var component = new Component();
        try
        {
            component.Open(path, true);
            var testIp = isIpv6 ? "2001:4860:4860::8888" : "1.1.1.1";
            var result = component.IPQuery(testIp);
            if (result is null || result.Status != "OK")
                throw new InvalidDataException($"数据库验证失败：{Path.GetFileName(path)}");
        }
        finally
        {
            try { component.Close(); } catch { }
        }
    }

    private sealed record Package(string Code, string TargetName, bool IsAsn, bool IsIpv6);
}
