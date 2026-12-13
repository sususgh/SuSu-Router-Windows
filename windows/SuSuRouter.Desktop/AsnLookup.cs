using System.IO;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;
using IP2Location;

namespace SuSuRouter.Desktop;

/// <summary>
/// Privacy-first IP enrichment: local IP2Location BIN databases are always queried
/// first. The online provider is contacted only when the caller explicitly opts in.
/// </summary>
public sealed class AsnLookup
{
    private static readonly HttpClient Client = new()
    {
        Timeout = TimeSpan.FromSeconds(5)
    };

    private static readonly TimeSpan CacheLifetime = TimeSpan.FromHours(24);
    private const int MaxCacheEntries = 4096;
    private static readonly ConcurrentDictionary<string, CacheEntry> Cache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly string DatabaseDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SuSuRouter", "geoip");

    // IPv4 and IPv6 are distributed as separate BIN packages.
    private static readonly BinDatabaseReader CityV4Reader = new(
        Path.Combine(DatabaseDirectory, "IP2LOCATION-LITE-DB11.BIN"));
    private static readonly BinDatabaseReader CityV6Reader = new(
        Path.Combine(DatabaseDirectory, "IP2LOCATION-LITE-DB11.IPV6.BIN"));
    private static readonly BinDatabaseReader AsnV4Reader = new(
        Path.Combine(DatabaseDirectory, "IP2LOCATION-LITE-ASN.BIN"));
    private static readonly BinDatabaseReader AsnV6Reader = new(
        Path.Combine(DatabaseDirectory, "IP2LOCATION-LITE-ASN.IPV6.BIN"));

    internal static void ReleaseDatabaseReadersForUpdate()
    {
        CityV4Reader.CloseForReplacement();
        CityV6Reader.CloseForReplacement();
        AsnV4Reader.CloseForReplacement();
        AsnV6Reader.CloseForReplacement();
    }

    public async Task<object> LookupAsync(
        string ipText,
        bool allowOnlineFallback,
        CancellationToken cancellationToken)
    {
        if (!IPAddress.TryParse(ipText, out var address))
            throw new ArgumentException("无效的 IP 地址。");

        address = Normalize(address);
        if (!IsGlobalPublic(address))
            throw new ArgumentException("只允许查询全球公网 IPv4 / IPv6 地址；私有、共享、保留和本地地址不会被发送到外部服务。");

        var ip = address.ToString();
        if (TryGetCache(ip, out var cached))
            return cached;

        var local = LookupLocal(address);
        if (local is not null)
        {
            // Local data remains authoritative for privacy. Online refresh is only
            // attempted when the user explicitly checked the external-lookup consent.
            var databaseIsStale = IsDatabaseStale(address);
            if (!allowOnlineFallback || !databaseIsStale)
            {
                if (!databaseIsStale)
                    CacheResult(ip, local);
                return local;
            }

            var refreshed = await TryLookupOnlineAsync(address, cancellationToken);
            if (refreshed is not null)
            {
                CacheResult(ip, refreshed);
                return refreshed;
            }

            // Do not cache stale local data after a failed online refresh; a later
            // consented request should be able to retry the online provider.
            return local;
        }

        if (!allowOnlineFallback)
        {
            return new
            {
                ip,
                lookup_status = "offline_database_missing",
                provider = "IP2Location LITE",
                source = "offline",
                message = "未找到本地 DB11 数据库；外部查询未获授权，因此没有发送该 IP。"
            };
        }

        var online = await TryLookupOnlineAsync(address, cancellationToken);
        if (online is not null)
        {
            CacheResult(ip, online);
            return online;
        }

        return new
        {
            ip,
            lookup_status = "unavailable",
            provider = "IP2Location.io",
            source = "online",
            message = "本地数据库没有可用记录，在线备用查询也未成功。"
        };
    }

    private static object? LookupLocal(IPAddress address)
    {
        var isV6 = address.AddressFamily == AddressFamily.InterNetworkV6;
        var cityReader = isV6 ? CityV6Reader : CityV4Reader;
        var asnReader = isV6 ? AsnV6Reader : AsnV4Reader;
        IPResult? city = cityReader.Query(address.ToString());
        IPResult? asn = asnReader.Query(address.ToString());

        var selected = city ?? asn;
        if (selected is null)
            return null;

        var asnValue = HasValue(asn?.ASN) ? asn!.ASN : selected.ASN;
        var networkName = HasValue(asn?.AS) ? asn!.AS : selected.AS;
        var countryCode = city?.CountryShort ?? selected.CountryShort;
        var countryName = city?.CountryLong ?? selected.CountryLong;
        var region = city?.Region;
        var cityName = city?.City;
        var isp = city?.InternetServiceProvider;

        return new
        {
            ip = address.ToString(),
            asn = NormalizeAsn(asnValue),
            network_name = Clean(networkName),
            country_code = Clean(countryCode),
            country_name = Clean(countryName),
            region = Clean(region),
            city = Clean(cityName),
            isp = Clean(isp),
            latitude = Clean(city?.Latitude),
            longitude = Clean(city?.Longitude),
            provider = "IP2Location LITE",
            source = "offline",
            lookup_status = "ok",
            database_last_updated_utc = GetDatabaseTimestamps(address)
        };
    }

    private static async Task<object?> TryLookupOnlineAsync(IPAddress address, CancellationToken cancellationToken)
    {
        try
        {
            var url = "https://api.ip2location.io/?ip=" + Uri.EscapeDataString(address.ToString());
            using var response = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var root = document.RootElement;

            var asn = ReadStringOrNumber(root, "asn");
            var networkName = ReadString(root, "as");
            var countryCode = ReadString(root, "country_code");
            var countryName = ReadString(root, "country_name");
            var region = ReadString(root, "region_name");
            var city = ReadString(root, "city_name");
            var latitude = ReadStringOrNumber(root, "latitude");
            var longitude = ReadStringOrNumber(root, "longitude");

            if (string.IsNullOrWhiteSpace(asn) &&
                string.IsNullOrWhiteSpace(countryCode) &&
                string.IsNullOrWhiteSpace(countryName))
                return null;

            return new
            {
                ip = address.ToString(),
                asn = NormalizeAsn(asn),
                network_name = Clean(networkName),
                country_code = Clean(countryCode),
                country_name = Clean(countryName),
                region = Clean(region),
                city = Clean(city),
                isp = (string?)null,
                latitude = Clean(latitude),
                longitude = Clean(longitude),
                provider = "IP2Location.io",
                source = "online",
                lookup_status = "ok",
                queried_at_utc = DateTimeOffset.UtcNow
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsDatabaseStale(IPAddress address)
    {
        // A missing IPv6 package must not force IPv4 lookups online, or vice versa.
        var isV6 = address.AddressFamily == AddressFamily.InterNetworkV6;
        var cityTimestamp = (isV6 ? CityV6Reader : CityV4Reader).LastWriteTimeUtc;
        var asnTimestamp = (isV6 ? AsnV6Reader : AsnV4Reader).LastWriteTimeUtc;
        var cutoff = DateTimeOffset.UtcNow - TimeSpan.FromDays(45);
        return !cityTimestamp.HasValue || !asnTimestamp.HasValue ||
               cityTimestamp.Value < cutoff || asnTimestamp.Value < cutoff;
    }

    private static object GetDatabaseTimestamps(IPAddress address)
    {
        var isV6 = address.AddressFamily == AddressFamily.InterNetworkV6;
        return new
        {
            address_family = isV6 ? "IPv6" : "IPv4",
            db11 = (isV6 ? CityV6Reader : CityV4Reader).LastWriteTimeUtc,
            asn = (isV6 ? AsnV6Reader : AsnV4Reader).LastWriteTimeUtc
        };
    }

    private static string GetDatabaseVersion(string ip)
    {
        var isV6 = IPAddress.Parse(ip).AddressFamily == AddressFamily.InterNetworkV6;
        var cityPath = Path.Combine(DatabaseDirectory, isV6
            ? "IP2LOCATION-LITE-DB11.IPV6.BIN" : "IP2LOCATION-LITE-DB11.BIN");
        var asnPath = Path.Combine(DatabaseDirectory, isV6
            ? "IP2LOCATION-LITE-ASN.IPV6.BIN" : "IP2LOCATION-LITE-ASN.BIN");
        return $"{GetFileVersion(cityPath)}|{GetFileVersion(asnPath)}";
    }

    private static string GetFileVersion(string path)
    {
        try
        {
            if (!File.Exists(path)) return "missing";
            var info = new FileInfo(path);
            return $"{info.LastWriteTimeUtc.Ticks}:{info.Length}";
        }
        catch (IOException) { return "unavailable"; }
        catch (UnauthorizedAccessException) { return "unavailable"; }
    }

    private static bool TryGetCache(string ip, out object result)
    {
        result = null!;
        if (!Cache.TryGetValue(ip, out var entry))
            return false;

        if (DateTimeOffset.UtcNow - entry.StoredAtUtc <= CacheLifetime &&
            string.Equals(entry.DatabaseVersion, GetDatabaseVersion(ip), StringComparison.Ordinal))
        {
            result = entry.Value;
            return true;
        }

        Cache.TryRemove(ip, out _);
        return false;
    }

    private static void CacheResult(string ip, object result)
    {
        if (Cache.Count >= MaxCacheEntries)
        {
            var now = DateTimeOffset.UtcNow;
            foreach (var item in Cache)
            {
                if (now - item.Value.StoredAtUtc > CacheLifetime)
                    Cache.TryRemove(item.Key, out _);
            }

            if (Cache.Count >= MaxCacheEntries)
            {
                foreach (var key in Cache.Keys.Take(MaxCacheEntries / 8))
                    Cache.TryRemove(key, out _);
            }
        }

        Cache[ip] = new CacheEntry(result, DateTimeOffset.UtcNow, GetDatabaseVersion(ip));
    }

    private static IPAddress Normalize(IPAddress address)
    {
        return address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
    }

    private static bool IsGlobalPublic(IPAddress address)
    {
        var bytes = address.GetAddressBytes();

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return !IsInV4Range(bytes, 0, 0, 0, 0, 8) &&
                   !IsInV4Range(bytes, 10, 0, 0, 0, 8) &&
                   !IsInV4Range(bytes, 100, 64, 0, 0, 10) &&
                   !IsInV4Range(bytes, 127, 0, 0, 0, 8) &&
                   !IsInV4Range(bytes, 169, 254, 0, 0, 16) &&
                   !IsInV4Range(bytes, 172, 16, 0, 0, 12) &&
                   !IsInV4Range(bytes, 192, 0, 0, 0, 24) &&
                   !IsInV4Range(bytes, 192, 0, 2, 0, 24) &&
                   !IsInV4Range(bytes, 192, 88, 99, 0, 24) &&
                   !IsInV4Range(bytes, 192, 168, 0, 0, 16) &&
                   !IsInV4Range(bytes, 198, 18, 0, 0, 15) &&
                   !IsInV4Range(bytes, 198, 51, 100, 0, 24) &&
                   !IsInV4Range(bytes, 203, 0, 113, 0, 24) &&
                   bytes[0] < 224;
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
            return false;

        // Global-unicast IPv6 allocation is 2000::/3. Exclude documentation,
        // benchmarking, ORCHID and other special-purpose blocks.
        return IsInV6Prefix(bytes, 3, 0x20, 0x00) &&
               !IsInV6Prefix(bytes, 32, 0x20, 0x01, 0x0d, 0xb8) &&
               !IsInV6Prefix(bytes, 48, 0x20, 0x01, 0x00, 0x02) &&
               !IsInV6Prefix(bytes, 23, 0x20, 0x01, 0x00, 0x00) &&
               !IsInV6Prefix(bytes, 28, 0x20, 0x01, 0x00, 0x10) &&
               !IsInV6Prefix(bytes, 28, 0x20, 0x01, 0x00, 0x20);
    }

    private static bool IsInV4Range(byte[] b, int a, int c, int d, int e, int prefix)
    {
        var candidate = new IPAddress(b);
        var network = new IPAddress(new byte[] { (byte)a, (byte)c, (byte)d, (byte)e });
        return IsInPrefix(candidate.GetAddressBytes(), network.GetAddressBytes(), prefix);
    }

    private static bool IsInV6Prefix(byte[] bytes, int prefix, params byte[] networkBytes)
    {
        var network = new byte[16];
        Array.Copy(networkBytes, network, Math.Min(networkBytes.Length, network.Length));
        return IsInPrefix(bytes, network, prefix);
    }

    private static bool IsInPrefix(byte[] address, byte[] network, int prefixLength)
    {
        var wholeBytes = prefixLength / 8;
        var remainingBits = prefixLength % 8;
        for (var i = 0; i < wholeBytes; i++)
        {
            if (address[i] != network[i]) return false;
        }

        if (remainingBits == 0) return true;
        var mask = (byte)(0xff << (8 - remainingBits));
        return (address[wholeBytes] & mask) == (network[wholeBytes] & mask);
    }

    private static string? ReadString(JsonElement root, string property)
    {
        return root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static string? ReadStringOrNumber(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var value)) return null;
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.ToString(),
            _ => null
        };
    }

    private static string? NormalizeAsn(object? value)
    {
        var text = Convert.ToString(value, CultureInfo.InvariantCulture);
        return string.IsNullOrWhiteSpace(text) || text == "0" ? null : text;
    }

    private static string? Clean(object? value)
    {
        var text = Convert.ToString(value, CultureInfo.InvariantCulture);
        return string.IsNullOrWhiteSpace(text) || text.Equals("NOT SUPPORTED", StringComparison.OrdinalIgnoreCase)
            ? null
            : text;
    }

    private static bool HasValue(object? value) => !string.IsNullOrWhiteSpace(Convert.ToString(value, CultureInfo.InvariantCulture));

    private sealed record CacheEntry(object Value, DateTimeOffset StoredAtUtc, string DatabaseVersion);

    private sealed class BinDatabaseReader
    {
        private readonly string _path;
        private readonly object _gate = new();
        private Component? _component;
        private DateTime _loadedWriteTimeUtc;

        public BinDatabaseReader(string path) => _path = path;

        public DateTimeOffset? LastWriteTimeUtc
        {
            get
            {
                try
                {
                    return File.Exists(_path)
                        ? new DateTimeOffset(File.GetLastWriteTimeUtc(_path), TimeSpan.Zero)
                        : null;
                }
                catch (IOException) { return null; }
                catch (UnauthorizedAccessException) { return null; }
            }
        }

        public IPResult? Query(string ip)
        {
            lock (_gate)
            {
                try
                {
                    if (!File.Exists(_path)) return null;
                    var currentWriteTime = File.GetLastWriteTimeUtc(_path);
                    if (_component is null || currentWriteTime != _loadedWriteTimeUtc)
                    {
                        Close();
                        var next = new Component();
                        next.Open(_path, true);
                        _component = next;
                        _loadedWriteTimeUtc = currentWriteTime;
                    }

                    var result = _component.IPQuery(ip);
                    return result?.Status == "OK" ? result : null;
                }
                catch (Exception)
                {
                    Close();
                    return null;
                }
            }
        }

        public void CloseForReplacement()
        {
            lock (_gate) Close();
        }

        private void Close()
        {
            try { _component?.Close(); }
            catch { /* Database cleanup must not bring down diagnostics. */ }
            _component = null;
            _loadedWriteTimeUtc = default;
        }
    }
}
