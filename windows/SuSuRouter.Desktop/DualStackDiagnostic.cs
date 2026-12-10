using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace SuSuRouter.Desktop;

public sealed class DualStackDiagnostic
{
    public async Task<object> RunAsync(CancellationToken cancellationToken)
    {
        var active = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                        n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses.Select(u => new
            {
                adapter = n.Name, address = u.Address, prefix_length = u.PrefixLength
            })).ToArray();

        var global6 = active.Where(x => IsGlobalV6(x.address))
            .Select(x => new { adapter = x.adapter, address = x.address.ToString(), prefix_length = x.prefix_length })
            .ToArray();
        var local4 = active.Where(x => x.address.AddressFamily == AddressFamily.InterNetwork &&
                                       !IPAddress.IsLoopback(x.address))
            .Select(x => new { adapter = x.adapter, address = x.address.ToString() })
            .ToArray();
        var hasDefault6 = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up)
            .SelectMany(n => n.GetIPProperties().GatewayAddresses)
            .Any(g => g.Address.AddressFamily == AddressFamily.InterNetworkV6 &&
                      !g.Address.Equals(IPAddress.IPv6None));

        var public4 = await FetchAddressAsync("https://api.ipify.org", AddressFamily.InterNetwork, cancellationToken);
        var public6 = await FetchAddressAsync("https://api6.ipify.org", AddressFamily.InterNetworkV6, cancellationToken);
        var ipv6Ready = global6.Length > 0 && hasDefault6 && public6 != null;

        return new
        {
            host_local_ipv4_addresses = local4,
            router_wan_ipv4 = (string?)null,
            observed_public_ipv4 = public4,
            cgnat_assessment = "inconclusive",
            cgnat_note = "Windows 桌面端无法可靠读取上游路由器 WAN IPv4；请在路由器端运行 WAN 对比，不能仅凭本机私网地址认定 CGNAT。",
            global_ipv6_addresses = global6,
            ipv6_default_route = hasDefault6,
            observed_public_ipv6 = public6,
            ipv4_external_test = public4 == null ? "unavailable" : "reachable",
            ipv6_external_test = public6 == null ? "unavailable" : "reachable",
            ipv6_status = ipv6Ready ? "outbound_ready" : "incomplete",
            ipv6_inbound_reachability = "not_tested",
            note = "公网 IPv6 外连成功仅证明具备 IPv6 出站能力；入站可达性仍需从独立外部 IPv6 网络测试。"
        };
    }

    private static bool IsGlobalV6(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetworkV6 || address.IsIPv6LinkLocal ||
            address.IsIPv6SiteLocal || IPAddress.IsLoopback(address)) return false;
        var b = address.GetAddressBytes();
        return (b[0] & 0xE0) == 0x20;
    }

    private static async Task<string?> FetchAddressAsync(string url, AddressFamily family, CancellationToken cancellationToken)
    {
        try
        {
            using var handler = new SocketsHttpHandler
            {
                ConnectCallback = async (context, token) =>
                {
                    var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, token);
                    var address = addresses.FirstOrDefault(a => a.AddressFamily == family)
                        ?? throw new SocketException((int)SocketError.AddressFamilyNotSupported);
                    var socket = new Socket(family, SocketType.Stream, ProtocolType.Tcp);
                    try
                    {
                        await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), token);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch { socket.Dispose(); throw; }
                }
            };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(4) };
            var value = (await client.GetStringAsync(url, cancellationToken)).Trim();
            if (!IPAddress.TryParse(value, out var parsed) || parsed.AddressFamily != family) return null;
            return value;
        }
        catch { return null; }
    }
}