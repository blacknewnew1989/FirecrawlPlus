using System.Net;
using System.Net.Sockets;

namespace CrawlerConsole.Api.Safety;

public static class IpAddressRules
{
    private static readonly (byte[] Network, int PrefixLength)[] AlwaysBlockedIpv4Ranges =
    [
        ([0, 0, 0, 0], 8),
        ([100, 64, 0, 0], 10),
        ([127, 0, 0, 0], 8),
        ([169, 254, 0, 0], 16),
        ([192, 0, 0, 0], 24),
        ([192, 0, 2, 0], 24),
        ([192, 88, 99, 0], 24),
        ([198, 18, 0, 0], 15),
        ([198, 51, 100, 0], 24),
        ([203, 0, 113, 0], 24),
        ([224, 0, 0, 0], 4),
        ([240, 0, 0, 0], 4),
    ];

    private static readonly (byte[] Network, int PrefixLength)[] PrivateIpv4Ranges =
    [
        ([10, 0, 0, 0], 8),
        ([172, 16, 0, 0], 12),
        ([192, 168, 0, 0], 16),
    ];

    private static readonly byte[] GlobalUnicastIpv6Network = [0x20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
    private static readonly byte[] UniqueLocalIpv6Network = [0xfc, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    private static readonly (byte[] Network, int PrefixLength)[] ReservedIpv6Ranges =
    [
        // IETF protocol assignments, including Teredo and benchmarking ranges.
        ([0x20, 0x01, 0x00, 0x00, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], 23),
        // Documentation prefix.
        ([0x20, 0x01, 0x0d, 0xb8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], 32),
        // 6to4 can embed an otherwise blocked IPv4 destination.
        ([0x20, 0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], 16),
        // RFC 9637 documentation prefix.
        ([0x3f, 0xff, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], 20),
    ];

    public static bool IsDisallowed(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        return address.AddressFamily switch
        {
            AddressFamily.InterNetwork => IsDisallowedIpv4(address.GetAddressBytes()),
            AddressFamily.InterNetworkV6 => IsDisallowedIpv6(address.GetAddressBytes()),
            _ => true,
        };
    }

    public static bool IsSyntheticDnsAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return address.AddressFamily == AddressFamily.InterNetwork &&
               IsInRange(address.GetAddressBytes(), [198, 18, 0, 0], 15);
    }

    private static bool IsDisallowedIpv4(byte[] bytes)
    {
        if (AlwaysBlockedIpv4Ranges.Any(range => IsInRange(bytes, range.Network, range.PrefixLength)))
        {
            return true;
        }

        return PrivateIpv4Ranges.Any(range => IsInRange(bytes, range.Network, range.PrefixLength));
    }

    private static bool IsDisallowedIpv6(byte[] bytes)
    {
        if (IsInRange(bytes, UniqueLocalIpv6Network, 7))
        {
            return true;
        }

        if (ReservedIpv6Ranges.Any(range => IsInRange(bytes, range.Network, range.PrefixLength)))
        {
            return true;
        }

        // Reject non-global space after the explicit global-space exclusions above.
        return !IsInRange(bytes, GlobalUnicastIpv6Network, 3);
    }

    private static bool IsInRange(byte[] address, byte[] network, int prefixLength)
    {
        if (address.Length != network.Length)
        {
            return false;
        }

        var fullBytes = prefixLength / 8;
        var remainingBits = prefixLength % 8;

        for (var index = 0; index < fullBytes; index++)
        {
            if (address[index] != network[index])
            {
                return false;
            }
        }

        if (remainingBits == 0)
        {
            return true;
        }

        var mask = (byte)(0xff << (8 - remainingBits));
        return (address[fullBytes] & mask) == (network[fullBytes] & mask);
    }
}
