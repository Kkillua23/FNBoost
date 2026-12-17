using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace FNBoost
{
    public sealed class PingResult
    {
        public string Code;
        public string Name;
        public int Sent;
        public int Received;
        public long Min;
        public long Avg;

        public bool Responded => Received > 0;
        public int LossPercent => Sent == 0 ? 100 : (Sent - Received) * 100 / Sent;
    }

    /// <summary>Read-only network diagnostics: connection type and ping to Fortnite regions.</summary>
    public static class NetCheck
    {
        public static readonly (string Code, string Name)[] Regions =
        {
            ("eu", "Европа"),
            ("nae", "США Восток"),
            ("nac", "США Центр"),
            ("naw", "США Запад"),
            ("br", "Бразилия"),
            ("me", "Ближний Восток"),
            ("asia", "Азия"),
            ("oce", "Океания"),
        };

        public static Task<PingResult[]> PingAllAsync(int count = 4)
        {
            return Task.WhenAll(Regions.Select(r => PingRegionAsync(r.Code, r.Name, count)));
        }

        private static async Task<PingResult> PingRegionAsync(string code, string name, int count)
        {
            var result = new PingResult { Code = code.ToUpperInvariant(), Name = name };
            var times = new List<long>();
            string host = "ping-" + code + ".ds.on.epicgames.com";
            using (var ping = new Ping())
            {
                for (int i = 0; i < count; i++)
                {
                    result.Sent++;
                    try
                    {
                        var reply = await ping.SendPingAsync(host, 1500).ConfigureAwait(false);
                        if (reply.Status == IPStatus.Success) times.Add(reply.RoundtripTime);
                    }
                    catch
                    {
                        // DNS or network error counts as a lost packet.
                    }
                    await Task.Delay(120).ConfigureAwait(false);
                }
            }
            result.Received = times.Count;
            if (times.Count > 0)
            {
                result.Min = times.Min();
                result.Avg = (long)Math.Round(times.Average());
            }
            return result;
        }

        /// <summary>Which adapter carries the internet connection: cable, Wi-Fi or unknown.</summary>
        public static (bool wifi, bool cable, string adapter) ConnectionType()
        {
            bool wifi = false, cable = false;
            string adapter = null;
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                bool hasGateway;
                try
                {
                    hasGateway = nic.GetIPProperties().GatewayAddresses.Any(g =>
                        g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                }
                catch
                {
                    continue;
                }
                if (!hasGateway) continue;

                if (nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                {
                    wifi = true;
                    adapter = adapter ?? nic.Name;
                }
                else if (nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                         nic.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet ||
                         nic.NetworkInterfaceType == NetworkInterfaceType.FastEthernetT)
                {
                    cable = true;
                    adapter = nic.Name;
                }
            }
            return (wifi, cable, adapter);
        }
    }
}
