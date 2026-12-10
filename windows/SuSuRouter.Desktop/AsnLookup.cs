using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;

namespace SuSuRouter.Desktop;

public sealed class AsnLookup
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(4) };

    public async Task<object> LookupAsync(string ipText, CancellationToken cancellationToken)
    {
        if (!IPAddress.TryParse(ipText, out var address) ||
            address.AddressFamily != AddressFamily.InterNetwork || !IsGlobalPublic(address))
            throw new ArgumentException("ASN 查询仅接受全球公网 IPv4 地址。");

        using var response = await Client.GetAsync(
            "https://api.bgpview.io/ip/" + address,
            HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return new { ip = address.ToString(), lookup_status = "unavailable", provider = "BGPView" };

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        if (!document.RootElement.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("prefixes", out var prefixes) ||
            prefixes.ValueKind != JsonValueKind.Array || prefixes.GetArrayLength() == 0)
            return new { ip = address.ToString(), lookup_status = "no_data", provider = "BGPView" };

        var first = prefixes[0];
        if (!first.TryGetProperty("asn", out var info))
            return new { ip = address.ToString(), lookup_status = "no_data", provider = "BGPView" };

        int? asn = info.TryGetProperty("asn", out var av) && av.TryGetInt32(out var parsed) ? parsed : null;
        string? name = info.TryGetProperty("name", out var nv) ? nv.GetString() : null;
        string? country = info.TryGetProperty("country_code", out var cv) ? cv.GetString() : null;
        return new { ip = address.ToString(), asn, network_name = name, country_code = country,
            provider = "BGPView", lookup_status = asn.HasValue ? "ok" : "no_data" };
    }

    private static bool IsGlobalPublic(IPAddress address)
    {
        var b = address.GetAddressBytes();
        if (b[0] == 0 || b[0] == 10 || b[0] == 127 || b[0] >= 224) return false;
        if (b[0] == 100 && b[1] >= 64 && b[1] <= 127) return false;
        if (b[0] == 169 && b[1] == 254) return false;
        if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return false;
        if (b[0] == 192 && (b[1] == 0 || b[1] == 168)) return false;
        if (b[0] == 198 && (b[1] == 18 || b[1] == 19 || b[1] == 51)) return false;
        if (b[0] == 203 && b[1] == 0 && b[2] == 113) return false;
        return true;
    }
}