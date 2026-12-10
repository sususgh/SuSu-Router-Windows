using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace SuSuRouter.Desktop;

public sealed class NetworkPathDiagnostic
{
    private sealed record HopResult(int hop, string? address, string? hostname, string status, long? rtt_ms, string classification);

    public async Task<object> RunAsync(string targetText, int maxHops, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(targetText) || targetText.Length > 253)
            throw new ArgumentException("请输入有效的目标域名或 IPv4 地址。");

        maxHops = Math.Clamp(maxHops, 1, 20);
        IPAddress? parsed = IPAddress.TryParse(targetText, out var literal) ? literal : null;
        var target = parsed ?? (await Dns.GetHostAddressesAsync(targetText, cancellationToken))
            .FirstOrDefault(x => x.AddressFamily == AddressFamily.InterNetwork)
            ?? throw new InvalidOperationException("目标域名没有可用的 IPv4 地址。");
        if (target.AddressFamily != AddressFamily.InterNetwork)
            throw new ArgumentException("当前版本的逐跳 TTL 路径探测支持 IPv4 目标；IPv6 可用性会单独检查。");

        var hops = new List<HopResult>();
        var reached = false;
        for (byte ttl = 1; ttl <= maxHops; ttl++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var ping = new Ping();
            var options = new PingOptions(ttl, true);
            var buffer = new byte[32];
            try
            {
                var reply = await ping.SendPingAsync(target, 1400, buffer, options);
                var address = reply.Address;
                string? reverseName = null;
                if (address != null)
                {
                    try
                    {
                        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                        timeout.CancelAfter(700);
                        var entry = await Dns.GetHostEntryAsync(address).WaitAsync(timeout.Token);
                        reverseName = entry.HostName;
                    }
                    catch { }
                }

                var status = reply.Status.ToString();
                hops.Add(new HopResult(ttl, address?.ToString(), reverseName, status,
                    reply.RoundtripTime, address == null ? "无响应" : Classify(address)));

                if (reply.Status == IPStatus.Success && address != null && address.Equals(target))
                {
                    reached = true;
                    break;
                }
                if (reply.Status == IPStatus.DestinationHostUnreachable ||
                    reply.Status == IPStatus.DestinationNetworkUnreachable ||
                    reply.Status == IPStatus.DestinationPortUnreachable)
                    break;
            }
            catch (PingException ex)
            {
                hops.Add(new HopResult(ttl, null, null,
                    "探测失败：" + (ex.InnerException?.Message ?? ex.Message), null, "无响应"));
            }
        }

        var gatewayInfo = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up)
            .SelectMany(n => n.GetIPProperties().GatewayAddresses
                .Where(g => g.Address.AddressFamily == AddressFamily.InterNetwork)
                .Select(g => new { adapter = n.Name, gateway = g.Address.ToString() }))
            .ToArray();

        var cgnatHops = hops.Count(h => h.classification == "运营商共享地址段（100.64/10）");
        var hopCount = hops.Count(h => h.address != null);
        var attemptedHops = hops.Count;
        var complexity = hopCount == 0 ? "未收到有效跳点响应" : hopCount <= 4 ? "路径较短" : hopCount == 5 ? "达到第5跳观察阈值" : hopCount <= 7 ? "高复杂度（第6–7跳）" : "极高复杂度（8跳以上）";
        var ipv6Addresses = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses
                .Where(u => u.Address.AddressFamily == AddressFamily.InterNetworkV6 &&
                    !u.Address.IsIPv6LinkLocal && !u.Address.IsIPv6SiteLocal &&
                    (u.Address.GetAddressBytes()[0] & 0xE0) == 0x20)
                .Select(u => new { adapter = n.Name, address = u.Address.ToString() }))
            .ToArray();
        var note = cgnatHops > 0
            ? "路径中出现 100.64.0.0/10 运营商级 NAT 共享地址段，这是 CGNAT 的线索；仍需核对路由器 WAN IPv4 与公网出口 IPv4。"
            : "仅凭路径跳数不能确认 CGNAT。请将路由器 WAN IPv4 与公网出口 IPv4 对比，并进行外网入站探测。";
        return new
        {
            target = target.ToString(),
            max_hops = maxHops,
            reached,
            hop_count = hopCount,
            attempted_hops = attemptedHops,
            complexity,
            ipv6_available = ipv6Addresses.Length > 0,
            ipv6_global_addresses = ipv6Addresses,
            cgnat_hint = cgnatHops > 0,
            note,
            gateways = gatewayInfo,
            hops
        };
    }

    private static string Classify(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork) return "IPv6 地址";
        var b = address.GetAddressBytes();
        if (b[0] == 100 && b[1] >= 64 && b[1] <= 127) return "运营商共享地址段（100.64/10）";
        if (b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
            (b[0] == 192 && b[1] == 168)) return "私有地址（RFC1918）";
        if (b[0] == 169 && b[1] == 254) return "链路本地地址";
        if (IPAddress.IsLoopback(address)) return "回环地址";
        return "公网地址或其他";
    }
}
