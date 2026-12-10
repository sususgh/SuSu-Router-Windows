using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace SuSuRouter.Desktop;

/// <summary>
/// Read-only WAN/LAN topology validation. This class never reconfigures adapters.
/// </summary>
public static class NetworkTopologyValidator
{
    public static object Validate(string wanAdapterId, string lanAdapterId)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        var adapters = NetworkInterface.GetAllNetworkInterfaces()
            .Where(item => item.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);

        NetworkInterface? wan = null;
        NetworkInterface? lan = null;
        if (!string.IsNullOrWhiteSpace(wanAdapterId) && adapters.TryGetValue(wanAdapterId, out var foundWan))
            wan = foundWan;
        else
            errors.Add("WAN 网卡不存在或未提供有效 ID。");
        if (!string.IsNullOrWhiteSpace(lanAdapterId) && adapters.TryGetValue(lanAdapterId, out var foundLan))
            lan = foundLan;
        else
            errors.Add("LAN 网卡不存在或未提供有效 ID。");

        if (errors.Count > 0)
            return Result(false, errors, warnings, null, null);

        if (string.Equals(wan!.Id, lan!.Id, StringComparison.OrdinalIgnoreCase))
            errors.Add("WAN 与 LAN 不能选择同一块网卡。");
        if (wan.OperationalStatus != OperationalStatus.Up)
            errors.Add("WAN 网卡当前未连接。");
        if (lan.OperationalStatus != OperationalStatus.Up)
            warnings.Add("LAN 网卡当前未连接；请确认网线或下游设备已连接。");

        var wanProperties = SafeProperties(wan);
        var lanProperties = SafeProperties(lan);
        if (wanProperties is null) errors.Add("无法读取 WAN 网卡 IP 配置。");
        if (lanProperties is null) errors.Add("无法读取 LAN 网卡 IP 配置。");

        var wanGateways = wanProperties?.GatewayAddresses
            .Select(item => item.Address.ToString()).Where(value => value != "0.0.0.0" && value != "::").ToArray()
            ?? Array.Empty<string>();
        if (wanGateways.Length == 0)
            warnings.Add("WAN 网卡未检测到默认网关；请确认上游连接方式。");

        var wanNetworks = GetIpv4Networks(wanProperties);
        var lanNetworks = GetIpv4Networks(lanProperties);
        var overlaps = (from w in wanNetworks
                        from l in lanNetworks
                        where NetworksOverlap(w.Address, w.Prefix, l.Address, l.Prefix)
                        select $"{w.Address}/{w.Prefix} 与 {l.Address}/{l.Prefix}").Distinct().ToArray();
        if (overlaps.Length > 0)
            errors.Add("WAN 与 LAN IPv4 子网重叠：" + string.Join("；", overlaps));

        if (lanNetworks.Length == 0)
            warnings.Add("LAN 网卡尚无 IPv4 地址；后续必须先规划静态 LAN 地址和 DHCP 地址池。");

        var dhcpServers = lanProperties?.DhcpServerAddresses
            .Select(item => item.ToString()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
            ?? Array.Empty<string>();
        if (dhcpServers.Length > 0)
            warnings.Add("LAN 网卡当前记录到 DHCP 服务器：" + string.Join(", ", dhcpServers) +
                         "。这只是现有租约信息，不等于已完成 DHCP 冲突探测；启用 DHCP 服务前必须主动探测并由用户确认。");

        return Result(errors.Count == 0, errors, warnings,
            new { id = wan.Id, name = wan.Name, status = wan.OperationalStatus.ToString(), gateways = wanGateways },
            new { id = lan.Id, name = lan.Name, status = lan.OperationalStatus.ToString() });
    }

    private static object Result(bool valid, List<string> errors, List<string> warnings, object? wan, object? lan) =>
        new
        {
            schema_version = 1,
            read_only = true,
            valid,
            errors,
            warnings,
            wan,
            lan,
            validated_at_utc = DateTimeOffset.UtcNow
        };

    private static IPInterfaceProperties? SafeProperties(NetworkInterface adapter)
    {
        try { return adapter.GetIPProperties(); }
        catch (NetworkInformationException) { return null; }
    }

    private static (uint Address, int Prefix)[] GetIpv4Networks(IPInterfaceProperties? properties) =>
        properties?.UnicastAddresses
            .Where(item => item.Address.AddressFamily == AddressFamily.InterNetwork &&
                           item.PrefixLength is >= 1 and <= 32)
            .Select(item => (ToUInt32(item.Address), (int)item.PrefixLength))
            .ToArray() ?? Array.Empty<(uint, int)>();

    private static uint ToUInt32(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
    }

    private static bool NetworksOverlap(uint first, int firstPrefix, uint second, int secondPrefix)
    {
        var prefix = Math.Min(firstPrefix, secondPrefix);
        var mask = prefix == 32 ? uint.MaxValue : uint.MaxValue << (32 - prefix);
        return (first & mask) == (second & mask);
    }
}
