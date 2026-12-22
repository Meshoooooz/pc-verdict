// Wi-Fi & ports page: Wi-Fi details and nearby networks, Bluetooth, internet check,
// a USB port tester (lists each port you plug a device into) and a live monitor for the other ports.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace PCVerdict
{
    static class Net
    {
        static readonly string[] VirtualWords =
        {
            "virtual", "wi-fi direct", "hosted network", "hyper-v", "vmware", "virtualbox", "tap-", "wan miniport", "loopback",
            "bluetooth device", "kernel debug", "teredo", "6to4", "isatap", "npcap", "wireguard", "vpn", "tunnel", "pseudo", "zerotier", "tailscale"
        };

        public static bool IsVirtual(string description)
        {
            var d = (description ?? "").ToLowerInvariant();
            return VirtualWords.Any(w => d.Contains(w));
        }

        // The Bluetooth radio itself (not the services and paired devices Windows also lists as "Bluetooth").
        public static string BluetoothAdapter()
        {
            try
            {
                var bt = SysInfo.Query("Win32_PnPEntity WHERE PNPClass='Bluetooth'");
                var radio = bt.FirstOrDefault(o => { var id = SysInfo.S(o, "DeviceID"); return id.StartsWith("USB\\") || id.StartsWith("PCI\\"); });
                if (radio == null) return "";
                int err = (int)SysInfo.N(radio, "ConfigManagerErrorCode");
                return SysInfo.S(radio, "Name") + (err == 22 ? " (disabled)" : err != 0 ? " (device problem, code " + err + ")" : "");
            }
            catch { return ""; }
        }

        public static bool BtProblem(string adapter)
        {
            return adapter.EndsWith(" (disabled)") || adapter.Contains(" (device problem");
        }

        [DllImport("wlanapi.dll")] static extern uint WlanOpenHandle(uint version, IntPtr reserved, out uint negotiated, out IntPtr handle);
        [DllImport("wlanapi.dll")] static extern uint WlanCloseHandle(IntPtr handle, IntPtr reserved);
        [DllImport("wlanapi.dll")] static extern uint WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr list);
        [DllImport("wlanapi.dll")] static extern uint WlanScan(IntPtr handle, ref Guid iface, IntPtr ssid, IntPtr ie, IntPtr reserved);
        [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr memory);

        // Asks every Wi-Fi adapter to look for networks now (Windows otherwise lists only what it saw last time).
        public static bool Scan()
        {
            IntPtr h = IntPtr.Zero, list = IntPtr.Zero;
            try
            {
                uint ver;
                if (WlanOpenHandle(2, IntPtr.Zero, out ver, out h) != 0) return false;
                if (WlanEnumInterfaces(h, IntPtr.Zero, out list) != 0) return false;
                int n = Marshal.ReadInt32(list);
                bool any = false;
                for (int i = 0; i < n; i++)
                {
                    var bytes = new byte[16];
                    Marshal.Copy(list + 8 + i * 532, bytes, 0, 16); // WLAN_INTERFACE_INFO: GUID + 256 WCHAR description + state
                    var g = new Guid(bytes);
                    if (WlanScan(h, ref g, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) == 0) any = true;
                }
                return any;
            }
            catch { return false; }
            finally
            {
                if (list != IntPtr.Zero) WlanFreeMemory(list);
                if (h != IntPtr.Zero) WlanCloseHandle(h, IntPtr.Zero);
            }
        }

        public static List<string> PairedBluetooth()
        {
            try
            {
                return SysInfo.Query("Win32_PnPEntity WHERE PNPClass='Bluetooth'")
                    .Where(o => SysInfo.S(o, "DeviceID").StartsWith("BTHENUM\\DEV_") || SysInfo.S(o, "DeviceID").StartsWith("BTHLE\\DEV_"))
                    .Select(o => SysInfo.S(o, "Name")).Where(n => n != "").Distinct().ToList();
            }
            catch { return new List<string>(); }
        }

        public static NetworkInterface WifiAdapter()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 && !IsVirtual(n.Description))
                    .OrderByDescending(n => n.OperationalStatus == OperationalStatus.Up).FirstOrDefault();
            }
            catch { return null; }
        }

        public static List<NetworkInterface> Wired()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet) && !IsVirtual(n.Description))
                    .ToList();
            }
            catch { return new List<NetworkInterface>(); }
        }

        public static Dictionary<string, string> WlanInterface()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var text = App.Capture("netsh.exe", "wlan show interfaces", 8000);
            foreach (var line in text.Split('\n'))
            {
                var m = Regex.Match(line, @"^\s*([^:]+?)\s*:\s*(.*?)\s*$");
                if (!m.Success) continue;
                string k = m.Groups[1].Value, v = m.Groups[2].Value;
                if (!d.ContainsKey(k)) d[k] = v;
                // Windows in another language translates the labels, so these are also recognized by their values
                if (IsPercent(v)) { if (!d.ContainsKey("Signal")) d["Signal"] = v.Replace(" ", ""); }
                else if (IsRadio(v)) { if (!d.ContainsKey("Radio type")) d["Radio type"] = v; }
                else if (IsBand(v)) { if (!d.ContainsKey("Band")) d["Band"] = v; }
            }
            return d;
        }

        static bool IsPercent(string v) { return Regex.IsMatch(v, @"^\d{1,3}\s?%$"); }
        static bool IsRadio(string v) { return Regex.IsMatch(v, @"^802\.11\w+$"); }
        static bool IsBand(string v) { return Regex.IsMatch(v, @"^\d+(\.\d+)?\s?GHz$", RegexOptions.IgnoreCase); }

        // Windows 11 24H2 and later only lets programs list Wi-Fi networks (and read the network name and
        // signal) when Location is on, for the PC and for desktop apps.
        public static bool LocationOff()
        {
            try
            {
                int build;
                using (var nt = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                    if (nt == null || !int.TryParse(nt.GetValue("CurrentBuildNumber") as string, out build) || build < 26100) return false;
                const string key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location";
                foreach (var path in new[] { "HKLM:" + key, "HKCU:" + key, "HKCU:" + key + @"\NonPackaged" })
                {
                    var hive = path.StartsWith("HKLM:") ? Registry.LocalMachine : Registry.CurrentUser;
                    using (var k = hive.OpenSubKey(path.Substring(5)))
                        if (k != null && string.Equals(k.GetValue("Value") as string, "Deny", StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            catch { }
            return false;
        }

        public class WifiNet { public string Ssid; public int Signal; public string Band = "", Radio = ""; }

        // true when the last scan listed nothing because Windows' Location setting is off
        public static volatile bool ScanBlocked;

        public static List<WifiNet> Networks()
        {
            var list = new List<WifiNet>();
            var text = App.Capture("netsh.exe", "wlan show networks mode=bssid", 10000);
            WifiNet cur = null;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd();
                var ms = Regex.Match(line, @"^SSID\s+\d+\s*:\s*(.*)$");
                if (ms.Success)
                {
                    cur = new WifiNet { Ssid = ms.Groups[1].Value.Trim() };
                    if (cur.Ssid == "") cur.Ssid = "(hidden network)";
                    list.Add(cur);
                    continue;
                }
                if (cur == null) continue;
                var m = Regex.Match(line, @"^\s*([^:]+?)\s*:\s*(.*?)\s*$");
                if (!m.Success) continue;
                // recognized by the value, so it also works when Windows shows the labels in another language
                var v = m.Groups[2].Value;
                int s;
                if (IsPercent(v)) { if (int.TryParse(v.TrimEnd('%', ' '), out s)) cur.Signal = Math.Max(cur.Signal, s); }
                else if (IsBand(v)) { if (!cur.Band.Contains(v)) cur.Band = cur.Band == "" ? v : cur.Band + ", " + v; }
                else if (IsRadio(v) && cur.Radio == "") cur.Radio = v;
            }
            ScanBlocked = list.Count == 0 && (LocationOff() || text.IndexOf("location", StringComparison.OrdinalIgnoreCase) >= 0);
            return list.OrderByDescending(n => n.Signal).ToList();
        }

        // The newest Wi-Fi generation the card itself supports, from its name ("Intel(R) Wi-Fi 6 AX201",
        // "Wireless-AC 9560"), or 0 when the name doesn't say.
        public static int CardGeneration(string desc)
        {
            desc = desc ?? "";
            var m = Regex.Match(desc, @"Wi-?Fi\s?(\d)", RegexOptions.IgnoreCase);
            if (m.Success) return int.Parse(m.Groups[1].Value);
            if (Regex.IsMatch(desc, @"\bBE\d{3,4}|802\.11be", RegexOptions.IgnoreCase)) return 7;
            if (Regex.IsMatch(desc, @"\bAX\d{3,4}|802\.11ax", RegexOptions.IgnoreCase)) return 6;
            if (Regex.IsMatch(desc, @"Wireless-AC|\bAC\s?\d{4}|802\.11ac", RegexOptions.IgnoreCase)) return 5;
            return 0;
        }

        // "Wi-Fi 6E" -> 6
        public static int GenNumber(string gen)
        {
            var m = Regex.Match(gen ?? "", @"\d");
            return m.Success ? int.Parse(m.Value) : 0;
        }

        public static string Generation(string radio, string band)
        {
            radio = (radio ?? "").ToLowerInvariant();
            band = band ?? "";
            if (radio.Contains("be")) return "Wi-Fi 7";
            if (radio.Contains("ax")) return band.StartsWith("6") ? "Wi-Fi 6E" : "Wi-Fi 6";
            if (radio.Contains("ac")) return "Wi-Fi 5";
            if (radio.EndsWith("n")) return "Wi-Fi 4";
            return "";
        }

        // Round-trip time in ms, or -1 when there is no internet.
        public static long Internet()
        {
            foreach (var host in new[] { "8.8.8.8", "1.1.1.1" })
            {
                try
                {
                    using (var p = new Ping())
                    {
                        long best = long.MaxValue;
                        for (int i = 0; i < 3; i++)
                        {
                            var r = p.Send(host, 2000);
                            if (r.Status == IPStatus.Success) best = Math.Min(best, r.RoundtripTime);
                        }
                        if (best != long.MaxValue) return best;
                    }
                }
                catch { }
            }
            try
            {
                var sw = Stopwatch.StartNew();
                var req = (HttpWebRequest)WebRequest.Create("http://www.msftconnecttest.com/connecttest.txt");
                req.Timeout = 6000;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var rd = new StreamReader(resp.GetResponseStream()))
                    if (rd.ReadToEnd().Contains("Microsoft Connect Test")) return sw.ElapsedMilliseconds;
            }
            catch { }
            return -1;
        }

        public static string Speed(long bps)
        {
            if (bps <= 0) return "";
            return bps >= 1000000000 ? (bps / 1e9).ToString("0.#") + " Gbps" : (bps / 1e6).ToString("0") + " Mbps";
        }
    }

    class ConnectivityPage : Page
    {
        readonly StackPanel wifiBox, netsList, btBox, internetBox, usbLog, monitor;
        readonly TextBlock usbCount;
        bool loaded, loading;

        // usb tester
        HwndSource source;
        Dictionary<string, string> devices;
        readonly HashSet<string> ports = new HashSet<string>();
        readonly List<string> seen = new List<string>();
        readonly DispatcherTimer debounce, monitorTimer;
        bool scanning, rescan;

        public ConnectivityPage() : base("connectivity", "Wi-Fi & ports", "Wi-Fi, Bluetooth and internet, a USB port tester and a live check of the other ports.")
        {
            var refresh = Action("Refresh");
            refresh.Click += async (s, e) => await Load();
            var ws = Action("Wi-Fi settings");
            ws.Click += (s, e) => App.Open("ms-settings:network-wifi");

            var grid = new CardGrid { MinColumnWidth = 440, MaxColumns = 2 };
            Body.Children.Add(grid);

            wifiBox = new StackPanel();
            wifiBox.Children.Add(Ui.Muted("Reading…"));
            grid.Children.Add(Ui.Card("Wi-Fi", wifiBox, double.NaN, Icons.Wifi, T.Accent2));

            var nl = new StackPanel();
            nl.Children.Add(Ui.Muted("A healthy Wi-Fi card sees several networks with good signal. Seeing very few, or only weak ones where other devices " +
                                     "see more, points to a loose or damaged antenna cable."));
            netsList = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            nl.Children.Add(netsList);
            grid.Children.Add(Ui.Card("Networks in range", nl, double.NaN, Icons.Wifi, T.Accent));

            btBox = new StackPanel();
            btBox.Children.Add(Ui.Muted("Reading…"));
            grid.Children.Add(Ui.Card("Bluetooth", btBox, double.NaN, Icons.Bolt, Ui.B("#60A5FA")));

            internetBox = new StackPanel();
            internetBox.Children.Add(Ui.Muted("Checking…"));
            grid.Children.Add(Ui.Card("Internet", internetBox, double.NaN, Icons.Speed, T.Good));

            var u = new StackPanel();
            u.Children.Add(Ui.Muted("Plug a USB device (flash drive, mouse, phone cable…) into each USB port, one by one. Each time Windows detects it, " +
                                    "it's listed here with the port position it used. A port that shows nothing is dead. Test USB-C ports too."));
            var cr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 8) };
            usbCount = Ui.Big("0", 30);
            cr.Children.Add(usbCount);
            cr.Children.Add(new TextBlock { Text = "  port positions detected", Foreground = T.Muted, FontSize = 13, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 7) });
            u.Children.Add(cr);
            usbLog = new StackPanel();
            usbLog.Children.Add(Ui.Muted("Waiting for a USB device…"));
            u.Children.Add(usbLog);
            u.Children.Add(new VerdictBar("usb", "Did every USB port work?", () => ports.Count == 0 ? "" : ports.Count + " port position(s) detected: " + string.Join("; ", seen.Take(6))));
            grid.Children.Add(Ui.Card("USB port test", u, double.NaN, Icons.Usb, Ui.B("#F472B6")));

            var o = new StackPanel();
            o.Children.Add(Ui.Muted("Plug things into the other ports and watch this list change: a network cable, an HDMI screen, a memory card, the charger."));
            monitor = new StackPanel { Margin = new Thickness(0, 6, 0, 4) };
            o.Children.Add(monitor);
            o.Children.Add(Ui.Muted("Headphone jack: plug in headphones and play Left / Right on the Speakers & mic page."));
            o.Children.Add(new VerdictBar("ports", "Did the other ports work?", null));
            grid.Children.Add(Ui.Card("Other ports", o, double.NaN, Icons.Plug, T.Warn));

            debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            debounce.Tick += (s, e) => { debounce.Stop(); Snapshot(true); };
            monitorTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            monitorTimer.Tick += (s, e) => UpdateMonitor();
        }

        public override void OnShown()
        {
            if (!loaded) { loaded = true; var t = Load(); }
            if (source == null && App.Main != null)
            {
                source = HwndSource.FromHwnd(new WindowInteropHelper(App.Main).Handle);
                if (source != null) source.AddHook(WndProc);
            }
            if (devices == null) Snapshot(false);
            UpdateMonitor();
            monitorTimer.Start();
        }

        public override void OnHidden()
        {
            if (source != null) { source.RemoveHook(WndProc); source = null; }
            monitorTimer.Stop();
        }

        async Task Load()
        {
            if (loading) return;
            loading = true;
            try
            {
                var wifi = await Task.Run(() => Net.WlanInterface());
                var adapter = await Task.Run(() => Net.WifiAdapter());
                ShowWifi(wifi, adapter);
                var bt = await Task.Run(() => Net.BluetoothAdapter());
                var paired = await Task.Run(() => Net.PairedBluetooth());
                btBox.Children.Clear();
                bool btBad = Net.BtProblem(bt);
                var b = new Badge(bt == "" ? TestStatus.Fail : btBad ? TestStatus.Warn : TestStatus.Pass);
                b.SetText(bt == "" ? "NOT FOUND" : btBad ? "PROBLEM" : "WORKING", bt == "" ? T.Bad : btBad ? T.Warn : T.Good);
                b.Margin = new Thickness(0, 0, 0, 10);
                btBox.Children.Add(b);
                btBox.Children.Add(Ui.KV(new[]
                {
                    new KeyValuePair<string, string>("Adapter", bt == "" ? "Not found (no Bluetooth, or it's turned off in the BIOS)" : bt),
                    new KeyValuePair<string, string>("Paired devices", paired.Count == 0 ? "None" : string.Join(", ", paired.Take(6)) + (paired.Count > 6 ? " and " + (paired.Count - 6) + " more" : ""))
                }, 120));
                var btBtn = Ui.Btn("Bluetooth settings");
                btBtn.HorizontalAlignment = HorizontalAlignment.Left;
                btBtn.Margin = new Thickness(0, 8, 0, 0);
                btBtn.Click += (s, e) => App.Open("ms-settings:bluetooth");
                btBox.Children.Add(btBtn);
                btBox.Children.Add(Ui.Muted("To test it fully, pair a phone or headphones and play some sound."));

                await CheckInternet();
                await ScanNetworks();
            }
            finally { loading = false; }
        }

        async Task ScanNetworks()
        {
            netsList.Children.Clear();
            netsList.Children.Add(Ui.Muted("Scanning for networks…"));
            if (await Task.Run(() => Net.Scan())) await Task.Delay(4500);
            var nets = await Task.Run(() => Net.Networks());
            ShowNetworks(nets);
        }

        static string V(Dictionary<string, string> d, string key)
        {
            string v;
            return d.TryGetValue(key, out v) ? v : "";
        }

        void ShowWifi(Dictionary<string, string> d, NetworkInterface adapter)
        {
            wifiBox.Children.Clear();
            if (adapter == null && V(d, "Description") == "")
            {
                wifiBox.Children.Add(Ui.Text("No Wi-Fi adapter found", 14, T.Bad, FontWeights.SemiBold));
                wifiBox.Children.Add(Ui.Muted("The Wi-Fi card may be missing, disabled in Device Manager or the BIOS, or its driver isn't installed. Flight mode can also hide it."));
                return;
            }
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            // the adapter's own status works in every Windows language; netsh's "State" text is translated
            bool connected = (adapter != null && adapter.OperationalStatus == OperationalStatus.Up) ||
                             V(d, "State").StartsWith("connected", StringComparison.OrdinalIgnoreCase);
            int signal;
            int.TryParse(V(d, "Signal").TrimEnd('%'), out signal);
            var ring = Ui.Ring(connected ? signal / 100.0 : 0, signal == 0 || signal >= 60 ? T.Good : signal >= 35 ? T.Warn : T.Bad, 104,
                               connected ? (signal > 0 ? signal + "%" : "✓") : "—", connected ? (signal > 0 ? "signal" : "connected") : "offline");
            ring.Margin = new Thickness(0, 0, 20, 0);
            ring.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(ring);
            var kv = new List<KeyValuePair<string, string>>();
            var desc = V(d, "Description");
            if (desc == "" && adapter != null) desc = adapter.Description;
            kv.Add(new KeyValuePair<string, string>("Adapter", desc));
            kv.Add(new KeyValuePair<string, string>("Status", connected ? "Connected" : V(d, "State") != "" ? char.ToUpper(V(d, "State")[0]) + V(d, "State").Substring(1) : "Not connected"));
            if (connected)
            {
                var radio = V(d, "Radio type");
                var band = V(d, "Band");
                var gen = Net.Generation(radio, band);
                kv.Add(new KeyValuePair<string, string>("Network", V(d, "SSID")));
                // the link's standard is set by the card and the router together: say when the card can do more
                var link = gen != "" ? gen + "  (" + radio + ")" : radio;
                int cardGen = Net.CardGeneration(desc), linkGen = Net.GenNumber(gen);
                if (link != "" && linkGen > 0 && cardGen > linkGen) link += "  ·  the card can do Wi-Fi " + cardGen + " with a newer router";
                kv.Add(new KeyValuePair<string, string>("Connected over", link));
                if (band != "" || V(d, "Channel") != "") kv.Add(new KeyValuePair<string, string>("Band / channel", (band + (V(d, "Channel") != "" ? "  ·  channel " + V(d, "Channel") : "")).Trim(' ', '·')));
                var rx = V(d, "Receive rate (Mbps)");
                var tx = V(d, "Transmit rate (Mbps)");
                if (rx != "" || tx != "") kv.Add(new KeyValuePair<string, string>("Link speed", (rx != "" ? rx + " Mbps down" : "") + (tx != "" ? "  ·  " + tx + " Mbps up" : "")));
            }
            var k = Ui.KV(kv.Where(x => !string.IsNullOrWhiteSpace(x.Value)), 110);
            Grid.SetColumn(k, 1);
            g.Children.Add(k);
            wifiBox.Children.Add(g);
            if (!connected) wifiBox.Children.Add(Ui.Muted("Connect to a Wi-Fi network to see signal and speed."));
            else if (signal == 0 && Net.LocationOff()) wifiBox.Children.Add(Ui.Muted("Turn on Location in Windows settings to see the network name and signal."));
        }

        void ShowNetworks(List<Net.WifiNet> nets)
        {
            netsList.Children.Clear();
            if (nets.Count == 0 && Net.ScanBlocked)
            {
                // Windows 11 24H2 and later: no Wi-Fi list for programs while Location is off
                netsList.Children.Add(Ui.Muted("Windows only lists nearby networks when Location is on. Turn on Location services and \"Let desktop apps access your location\", then press Refresh."));
                var loc = Ui.Btn("Location settings");
                loc.HorizontalAlignment = HorizontalAlignment.Left;
                loc.Margin = new Thickness(0, 8, 0, 0);
                loc.Click += (s, e) => App.Open("ms-settings:privacy-location");
                netsList.Children.Add(loc);
                return;
            }
            if (nets.Count == 0)
            {
                netsList.Children.Add(Ui.Muted("No networks listed. Wi-Fi may be off, or Windows hasn't scanned yet: press Refresh in a few seconds."));
                return;
            }
            netsList.Children.Add(new TextBlock { Text = nets.Count + " network" + (nets.Count == 1 ? "" : "s") + " in range", FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = T.Text, Margin = new Thickness(0, 4, 0, 8) });
            foreach (var n in nets.Take(8))
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 7) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
                var name = new TextBlock { Text = n.Ssid + (n.Band != "" ? "   " + n.Band : ""), Foreground = T.Text, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 0) };
                row.Children.Add(name);
                var bar = new ProgressBar { Maximum = 100, Value = Math.Max(3, n.Signal), Height = 6, VerticalAlignment = VerticalAlignment.Center };
                if (n.Signal < 35) bar.Foreground = T.Warn;
                Grid.SetColumn(bar, 1);
                row.Children.Add(bar);
                var pct = new TextBlock { Text = n.Signal + "%", Foreground = T.Muted, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Right };
                Grid.SetColumn(pct, 2);
                row.Children.Add(pct);
                netsList.Children.Add(row);
            }
            if (nets.Count > 8) netsList.Children.Add(Ui.Muted("and " + (nets.Count - 8) + " more"));
        }

        async Task<long> CheckInternet()
        {
            internetBox.Children.Clear();
            internetBox.Children.Add(Ui.Muted("Checking…"));
            long ms = await Task.Run(() => Net.Internet());
            internetBox.Children.Clear();
            var b = new Badge(ms >= 0 ? TestStatus.Pass : TestStatus.Warn);
            b.SetText(ms >= 0 ? "CONNECTED" : "NO INTERNET", ms >= 0 ? T.Good : T.Warn);
            b.Margin = new Thickness(0, 0, 0, 10);
            internetBox.Children.Add(b);
            if (ms >= 0)
            {
                internetBox.Children.Add(Ui.Big(ms + " ms", 30));
                internetBox.Children.Add(Ui.Muted("Response time to the internet (" + (ms < 40 ? "very good" : ms < 100 ? "good" : "slow") + ")."));
            }
            else internetBox.Children.Add(Ui.Muted("The internet couldn't be reached. Connect to a Wi-Fi network or a cable and press Refresh."));
            var wired = await Task.Run(() => Net.Wired());
            foreach (var n in wired)
                internetBox.Children.Add(Ui.Muted("Network port: " + n.Description + (n.OperationalStatus == OperationalStatus.Up ? " · cable connected, " + Net.Speed(n.Speed) : " · no cable")));
            return ms;
        }

        // ---------------------------------------------------------- automatic check (Full Test)

        public async Task RunAuto()
        {
            App.Main.ShowPage("connectivity");
            Results.Set("network", TestStatus.Running, "");
            var adapter = await Task.Run(() => Net.WifiAdapter());
            var wifi = await Task.Run(() => Net.WlanInterface());
            ShowWifi(wifi, adapter);
            var bt = await Task.Run(() => Net.BluetoothAdapter());
            long ms = await CheckInternet();
            var wifiProblem = await Task.Run(() => SysInfo.Query("Win32_NetworkAdapter WHERE PhysicalAdapter = TRUE")
                .Where(o => (int)SysInfo.N(o, "ConfigManagerErrorCode") != 0 && (int)SysInfo.N(o, "ConfigManagerErrorCode") != 22)
                .Select(o => SysInfo.S(o, "Name")).FirstOrDefault());

            var parts = new List<string>();
            var status = TestStatus.Pass;
            if (adapter == null) { parts.Add("No Wi-Fi adapter found"); status = TestStatus.Fail; }
            else
            {
                bool up = adapter.OperationalStatus == OperationalStatus.Up;
                int signal;
                int.TryParse(V(wifi, "Signal").TrimEnd('%'), out signal);
                var gen = Net.Generation(V(wifi, "Radio type"), V(wifi, "Band"));
                // "connected over Wi-Fi 5": the link (card and router together), not the card, which may do more
                parts.Add("Wi-Fi: " + adapter.Description + (up ? ", connected" + (gen != "" ? " over " + gen : "") + (signal > 0 ? ", signal " + signal + "%" : "") : ", not connected"));
            }
            if (wifiProblem != null) { parts.Add(wifiProblem + " has a device problem"); status = TestStatus.Fail; }
            if (bt == "") { parts.Add("Bluetooth: not found"); if (status == TestStatus.Pass) status = TestStatus.Warn; }
            else
            {
                parts.Add("Bluetooth: " + bt);
                if (Net.BtProblem(bt) && status == TestStatus.Pass) status = TestStatus.Warn;
            }
            if (ms >= 0) parts.Add("Internet: OK (" + ms + " ms)");
            else { parts.Add("Internet: not reachable"); if (status == TestStatus.Pass) status = TestStatus.Warn; }
            Results.Set("network", status, string.Join(" · ", parts));
            await ScanNetworks();
        }

        // ---------------------------------------------------------- USB port tester

        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == 0x0219) // WM_DEVICECHANGE
            {
                debounce.Stop();
                debounce.Start();
            }
            return IntPtr.Zero;
        }

        static Dictionary<string, string> ReadDevices()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in SysInfo.Query("Win32_PnPEntity"))
            {
                var id = SysInfo.S(o, "DeviceID");
                if (id != "") d[id] = SysInfo.S(o, "Name") + "|" + SysInfo.S(o, "PNPClass");
            }
            return d;
        }

        static string Location(string deviceId)
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + deviceId))
                    return k == null ? "" : (k.GetValue("LocationInformation") as string ?? "");
            }
            catch { return ""; }
        }

        static string Pretty(string location)
        {
            var m = Regex.Match(location ?? "", @"Port_#(\d+)\.Hub_#(\d+)");
            return m.Success ? "port " + int.Parse(m.Groups[1].Value) + " on hub " + int.Parse(m.Groups[2].Value) : location;
        }

        async void Snapshot(bool compare)
        {
            if (scanning) { rescan = true; return; }
            scanning = true;
            try
            {
                var now = await Task.Run(() => ReadDevices());
                if (compare && devices != null)
                {
                    var added = now.Keys.Where(k => !devices.ContainsKey(k)).ToList();
                    var removed = devices.Keys.Where(k => !now.ContainsKey(k)).ToList();
                    var roots = added.Where(k => k.StartsWith("USB\\VID_", StringComparison.OrdinalIgnoreCase) && !k.Contains("&MI_")).ToList();
                    if (roots.Count > 0)
                    {
                        // the most descriptive name among everything that appeared (e.g. the disk name rather than "USB Mass Storage Device")
                        var names = added.Select(k => now[k].Split('|')).Where(p => p[0] != "").ToList();
                        var best = names.FirstOrDefault(p => p[1] == "DiskDrive" || p[1] == "WPD" || p[1] == "Mouse" || p[1] == "Keyboard" || p[1] == "Image" || p[1] == "Camera" || p[1] == "MEDIA" || p[1] == "Net")
                                   ?? names.FirstOrDefault(p => !p[0].StartsWith("USB ") && !p[0].StartsWith("HID") && !p[0].Contains("Generic volume"))
                                   ?? names.FirstOrDefault();
                        var loc = await Task.Run(() => Location(roots[0]));
                        string name = best != null ? best[0] : "USB device";
                        bool newPort = loc != "" && ports.Add(loc);
                        var line = DateTime.Now.ToString("HH:mm:ss") + "   ✓ " + name + (loc != "" ? "  ·  " + Pretty(loc) : "") + (loc != "" && !newPort ? "  (port already tested)" : "");
                        if (newPort) seen.Add(name + " at " + Pretty(loc));
                        AddLog(line, T.Good);
                        usbCount.Text = ports.Count.ToString();
                    }
                    else if (removed.Any(k => k.StartsWith("USB\\VID_", StringComparison.OrdinalIgnoreCase) && !k.Contains("&MI_")))
                    {
                        var r = removed.Select(k => devices[k].Split('|')).FirstOrDefault(p => p[1] == "DiskDrive" || p[1] == "WPD") ?? removed.Select(k => devices[k].Split('|')).First();
                        AddLog(DateTime.Now.ToString("HH:mm:ss") + "   Removed: " + r[0], T.Muted);
                    }
                }
                devices = now;
            }
            catch { }
            finally
            {
                scanning = false;
                if (rescan) { rescan = false; Snapshot(true); }
            }
        }

        void AddLog(string text, Brush color)
        {
            if (usbLog.Children.Count == 1 && usbLog.Children[0] is TextBlock && ((TextBlock)usbLog.Children[0]).Text.StartsWith("Waiting")) usbLog.Children.Clear();
            usbLog.Children.Insert(0, new TextBlock { Text = text, Foreground = color, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
            while (usbLog.Children.Count > 10) usbLog.Children.RemoveAt(usbLog.Children.Count - 1);
        }

        // ---------------------------------------------------------- live port monitor

        void UpdateMonitor()
        {
            monitor.Children.Clear();
            // network cable
            foreach (var n in Net.Wired())
            {
                bool up = n.OperationalStatus == OperationalStatus.Up;
                monitor.Children.Add(Line(Icons.Wifi, "Network port", up ? "Cable connected · " + Net.Speed(n.Speed) : "No cable", up));
            }
            // screens
            int screens = 0;
            for (uint i = 0; ; i++)
            {
                var dd = new Native.DISPLAY_DEVICE();
                dd.cb = Marshal.SizeOf(typeof(Native.DISPLAY_DEVICE));
                if (!Native.EnumDisplayDevices(null, i, ref dd, 0)) break;
                if ((dd.StateFlags & 1) != 0) screens++;
            }
            monitor.Children.Add(Line(Icons.Display, "HDMI / display ports", screens > 1 ? (screens - 1) + " external screen" + (screens > 2 ? "s" : "") + " connected" : "No external screen", screens > 1));
            // memory cards and USB drives
            var removable = new List<string>();
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType == DriveType.Removable && d.IsReady)
                        removable.Add(d.Name.TrimEnd('\\') + " " + SysInfo.Size(d.TotalSize));
                }
                catch { }
            }
            monitor.Children.Add(Line(Icons.Storage, "Card reader / USB drive", removable.Count > 0 ? string.Join(", ", removable) : "Nothing inserted", removable.Count > 0));
            // charger
            Native.SYSTEM_POWER_STATUS ps;
            if (Native.GetSystemPowerStatus(out ps) && ps.BatteryFlag != 128)
                monitor.Children.Add(Line(Icons.Bolt, "Charging port", ps.ACLineStatus == 1 ? "Charger connected" : "Charger not connected", ps.ACLineStatus == 1));
        }

        static UIElement Line(string icon, string name, string state, bool active)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var ic = Ui.IconTile(icon, active ? T.Good : T.Faint, 28);
            g.Children.Add(ic);
            var n = new TextBlock { Text = name, Foreground = T.Text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            Grid.SetColumn(n, 1);
            g.Children.Add(n);
            var s = new TextBlock { Text = state, Foreground = active ? T.Good : T.Muted, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(s, 2);
            g.Children.Add(s);
            return g;
        }
    }
}
