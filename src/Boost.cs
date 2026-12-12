using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading.Tasks;

namespace RoTrap
{
    public class PingResult
    {
        public int Sent, Lost;
        public double Average, Jitter;
    }

    public static class Boost
    {
        // Low-detail values, using only flags Roblox still accepts.
        static readonly Dictionary<string, string> Performance = new Dictionary<string, string>
        {
            { "FIntDebugForceMSAASamples", "1" },
            { "DFFlagTextureQualityOverrideEnabled", "True" },
            { "DFIntTextureQualityOverride", "0" },
            { "FIntFRMMaxGrassDistance", "0" },
            { "FIntFRMMinGrassDistance", "0" }
        };

        public static bool PresetOn(Settings s)
        {
            return Performance.All(p => s.Flags.ContainsKey(p.Key) && s.Flags[p.Key] == p.Value);
        }

        public static void SetPreset(Settings s, bool on)
        {
            foreach (var p in Performance)
                if (on) s.Flags[p.Key] = p.Value;
                else s.Flags.Remove(p.Key);
            if (on) s.ApplyFlags = true;
        }

        // Times are round trips in milliseconds; a negative number means no reply.
        public static PingResult Summarise(IList<long> times)
        {
            var good = times.Where(t => t >= 0).ToList();
            var r = new PingResult { Sent = times.Count, Lost = times.Count - good.Count };
            if (good.Count > 0) r.Average = good.Average();
            if (good.Count > 1) r.Jitter = Enumerable.Range(1, good.Count - 1).Average(i => (double)Math.Abs(good[i] - good[i - 1]));
            return r;
        }

        public static string Advice(PingResult router, PingResult internet)
        {
            if (internet.Lost == internet.Sent)
                return "No ping replies from the internet. You may be offline, or your network blocks ping.";
            if (router != null && router.Lost < router.Sent && (router.Average > 15 || router.Jitter > 10 || router.Lost > 0))
                return "The link to your router is unstable. Use a network cable or move closer to the Wi-Fi.";
            if (internet.Lost > 0 || internet.Jitter > 15)
                return "Your internet connection is unsteady. Pause downloads, video streams and cloud sync, then test again.";
            if (internet.Average > 80)
                return "Your internet delay is high even outside Roblox. A VPN, if on, may be the cause.";
            return "Your connection looks fine. High ping in a game is then most likely distance to its server.";
        }

        static string Gateway()
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().GatewayAddresses)
                .Select(g => g.Address)
                .Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && a.ToString() != "0.0.0.0")
                .Select(a => a.ToString()).FirstOrDefault();
        }

        static PingResult Test(string host)
        {
            var times = new List<long>();
            using (var ping = new Ping())
                for (int i = 0; i < 10; i++)
                {
                    try
                    {
                        var reply = ping.Send(host, 1000);
                        times.Add(reply.Status == IPStatus.Success ? reply.RoundtripTime : -1);
                    }
                    catch (PingException) { times.Add(-1); }
                    System.Threading.Thread.Sleep(100);
                }
            return Summarise(times);
        }

        static string Line(string name, PingResult r)
        {
            if (r.Lost == r.Sent) return name + ": no reply";
            return string.Format("{0}: {1:0} ms, jitter {2:0} ms, lost {3}/{4}", name, r.Average, r.Jitter, r.Lost, r.Sent);
        }

        public static Task<string> CheckConnection()
        {
            return Task.Run(() =>
            {
                string gateway = Gateway();
                var router = gateway == null ? null : Test(gateway);
                var internet = Test("1.1.1.1");
                return (router == null ? "" : Line("Router", router) + "\n") + Line("Internet", internet) + "\n\n" + Advice(router, internet);
            });
        }
    }
}
