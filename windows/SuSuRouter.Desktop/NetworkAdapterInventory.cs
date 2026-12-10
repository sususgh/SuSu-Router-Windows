using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace SuSuRouter.Desktop;

/// <summary>
/// Read-only inventory of Windows network adapters. This class never changes
/// addresses, routes, DNS, DHCP, bridges, ICS, firewall rules, or adapter state.
/// </summary>
public static class NetworkAdapterInventory
{
    public static object[] Read()
    {
        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(adapter => adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .Select(ReadOne)
            .Cast<object>()
            .ToArray();
    }

    private static object ReadOne(NetworkInterface adapter)
    {
        IPInterfaceProperties? properties = null;
        try { properties = adapter.GetIPProperties(); }
        catch { /* A transient/driver error is reported as unavailable fields. */ }

        object[] ipv4 = properties is null
            ? Array.Empty<object>()
            : properties.UnicastAddresses
                .Where(item => item.Address.AddressFamily == AddressFamily.InterNetwork)
                .Select(item => (object)new { address = item.Address.ToString(), prefix_length = item.PrefixLength })
                .ToArray();

        object[] ipv6 = properties is null
            ? Array.Empty<object>()
            : properties.UnicastAddresses
                .Where(item => item.Address.AddressFamily == AddressFamily.InterNetworkV6)
                .Select(item => (object)new
                {
                    address = item.Address.ToString(),
                    prefix_length = item.PrefixLength,
                    is_link_local = item.Address.IsIPv6LinkLocal
                })
                .ToArray();

        var gateways = properties?.GatewayAddresses
            .Select(item => item.Address.ToString())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray() ?? Array.Empty<string>();

        var dhcpServers = properties?.DhcpServerAddresses
            .Select(address => address.ToString())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray() ?? Array.Empty<string>();

        bool? dhcpEnabled = null;
        int? interfaceIndex = null;
        int? mtu = null;
        try
        {
            var v4 = properties?.GetIPv4Properties();
            if (v4 is not null)
            {
                dhcpEnabled = v4.IsDhcpEnabled;
                interfaceIndex = v4.Index;
                mtu = v4.Mtu;
            }
        }
        catch { /* IPv4 properties may be unsupported by this adapter. */ }

        var isUp = adapter.OperationalStatus == OperationalStatus.Up;
        return new
        {
            name = adapter.Name,
            description = adapter.Description,
            id = adapter.Id,
            type = adapter.NetworkInterfaceType.ToString(),
            status = adapter.OperationalStatus.ToString(),
            up = isUp,
            device = adapter.Name,
            l3_device = adapter.Name,
            @interface = adapter.Name,
            mac_address = adapter.GetPhysicalAddress().ToString(),
            speed_bps = adapter.Speed >= 0 ? adapter.Speed : (long?)null,
            interface_index = interfaceIndex,
            mtu,
            dhcp_enabled = dhcpEnabled,
            ipv4_addresses = ipv4,
            ipv6_addresses = ipv6,
            gateways,
            dhcp_servers = dhcpServers
        };
    }
}
