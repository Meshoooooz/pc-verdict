// Reads hardware and Windows information (WMI, registry, .NET APIs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PCVerdict
{
    class Section
    {
        public string Title;
        public List<KeyValuePair<string, string>> Items = new List<KeyValuePair<string, string>>();
        public Section(string title) { Title = title; }
        public void Add(string key, string value)
        {
            if (!string.IsNullOrWhiteSpace(value)) Items.Add(new KeyValuePair<string, string>(key, value.Trim()));
        }
        public string Get(string key)
        {
            foreach (var kv in Items) if (kv.Key == key) return kv.Value;
            return "";
        }
    }

    static class SysInfo
    {
        public static List<Section> Last;

        public static List<ManagementObject> Query(string cls, string scope = null)
        {
            try
            {
                var s = scope == null
                    ? new ManagementObjectSearcher("SELECT * FROM " + cls)
                    : new ManagementObjectSearcher(scope, "SELECT * FROM " + cls);
                using (s) return s.Get().Cast<ManagementObject>().ToList();
            }
            catch { return new List<ManagementObject>(); }
        }

        public static string S(ManagementBaseObject o, string prop)
        {
            try { var v = o[prop]; return v == null ? "" : v.ToString().Trim(); }
            catch { return ""; }
        }

        public static double N(ManagementBaseObject o, string prop)
        {
            double d;
            return double.TryParse(S(o, prop), out d) ? d : 0;
        }

        public static string Size(double bytes)
        {
            string[] u = { "B", "KB", "MB", "GB", "TB" };
            int i = 0;
            while (bytes >= 1024 && i < u.Length - 1) { bytes /= 1024; i++; }
            return bytes.ToString(i >= 3 ? "0.#" : "0") + " " + u[i];
        }

        // Disk makers count in powers of 1000 (512 GB, 1 TB).
        public static string DiskSize(double bytes)
        {
            if (bytes >= 1e12) return (bytes / 1e12).ToString(bytes >= 1e13 ? "0" : "0.#") + " TB";
            return (bytes / 1e9).ToString("0") + " GB";
        }

        public static string CimDate(string cim)
        {
            if (string.IsNullOrEmpty(cim)) return "";
            try { return ManagementDateTimeConverter.ToDateTime(cim).ToString("yyyy-MM-dd"); }
            catch { return ""; }
        }

        // Win32_VideoController.AdapterRAM is capped at 4 GB, so read the real size from the driver's registry key.
        public static Dictionary<string, ulong> GpuMemoryFromRegistry()
        {
            var d = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var cls = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (cls == null) return d;
                    foreach (var name in cls.GetSubKeyNames())
                    {
                        if (name.Length != 4) continue;
                        try
                        {
                            using (var k = cls.OpenSubKey(name))
                            {
                                if (k == null) continue;
                                var desc = k.GetValue("DriverDesc") as string;
                                if (desc == null) continue;
                                ulong size = 0;
                                object q = k.GetValue("HardwareInformation.qwMemorySize");
                                if (q is long) size = (ulong)(long)q;
                                else if (q is byte[] && ((byte[])q).Length >= 8) size = BitConverter.ToUInt64((byte[])q, 0);
                                if (size == 0)
                                {
                                    object m = k.GetValue("HardwareInformation.MemorySize");
                                    if (m is int) size = (uint)(int)m;
                                    else if (m is byte[] && ((byte[])m).Length >= 4) size = BitConverter.ToUInt32((byte[])m, 0);
                                }
                                if (size > 0 && !d.ContainsKey(desc)) d[desc] = size;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return d;
        }

        public static string MemType(int t)
        {
            switch (t)
            {
                case 20: return "DDR";
                case 21: return "DDR2";
                case 24: return "DDR3";
                case 26: return "DDR4";
                case 27: return "LPDDR";
                case 28: return "LPDDR2";
                case 29: return "LPDDR3";
                case 30: return "LPDDR4";
                case 34: return "DDR5";
                case 35: return "LPDDR5";
                default: return "";
            }
        }

        // RAM makers are often reported as a JEDEC code (80AD000080AD = SK hynix); turn it into a name,
        // or guess from the part number when Windows gives nothing useful.
        public static string RamMaker(string raw, string part)
        {
            raw = (raw ?? "").Trim();
            part = (part ?? "").Trim().ToUpperInvariant();
            if (raw != "" && !Regex.IsMatch(raw, "^[0-9A-Fa-f ]+$") && !raw.StartsWith("Unknown", StringComparison.OrdinalIgnoreCase) && !raw.StartsWith("Undefined", StringComparison.OrdinalIgnoreCase))
                return raw;
            var hex = raw.ToUpperInvariant().Replace(" ", "");
            string[][] codes =
            {
                new[] { "SK hynix", "80AD", "00AD", "AD00" }, new[] { "Samsung", "80CE", "00CE", "CE00" }, new[] { "Micron", "802C", "002C", "2C00" },
                new[] { "Crucial", "859B", "059B", "9B05" }, new[] { "Kingston", "0198", "8198", "9801" }, new[] { "G.Skill", "04CD", "CD04" },
                new[] { "Corsair", "029E", "9E02" }, new[] { "Ramaxel", "0443", "4304" }, new[] { "Nanya", "830B", "030B", "0B03" },
                new[] { "Team Group", "04EF", "EF04" }, new[] { "ADATA", "04CB", "CB04" }
            };
            if (hex != "")
                foreach (var c in codes)
                    for (int i = 1; i < c.Length; i++)
                        if (hex.Contains(c[i])) return c[0];
            string[][] prefixes =
            {
                new[] { "SK hynix", "HM", "H5" }, new[] { "Samsung", "M471", "M378", "M425", "M474", "M391", "M393", "M321", "M323" },
                new[] { "Micron", "MT" }, new[] { "Crucial", "CT", "BL" }, new[] { "Kingston", "KF", "KVR", "KHX", "ACR", "9905" },
                new[] { "G.Skill", "F3-", "F4-", "F5-" }, new[] { "Corsair", "CM" }, new[] { "Ramaxel", "RMSA", "RMUA", "RMT" },
                new[] { "Nanya", "NT" }, new[] { "ADATA", "AD4", "AD5", "AX4", "AX5" }
            };
            foreach (var p in prefixes)
                for (int i = 1; i < p.Length; i++)
                    if (part.StartsWith(p[i])) return p[0];
            return "";
        }

        public static string DiskKind(int mediaType, int busType)
        {
            string kind = mediaType == 4 ? "SSD" : mediaType == 3 ? "Hard disk" : mediaType == 5 ? "SCM" : "";
            if (busType == 17) return kind == "Hard disk" ? "NVMe" : "NVMe SSD";
            if (busType == 11 && kind != "") return "SATA " + kind;
            if (busType == 7) return kind == "" ? "USB drive" : kind == "Hard disk" ? "USB hard disk" : "USB " + kind;
            return kind;
        }

        // Names of the graphics cards that drive a screen right now.
        public static HashSet<string> GpusWithScreen()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                for (uint i = 0; i < 64; i++)
                {
                    var dd = new Native.DISPLAY_DEVICE();
                    dd.cb = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.DISPLAY_DEVICE));
                    if (!Native.EnumDisplayDevices(null, i, ref dd, 0)) break;
                    if ((dd.StateFlags & 1) != 0 && !string.IsNullOrEmpty(dd.DeviceString)) set.Add(dd.DeviceString.Trim()); // attached to the desktop
                }
            }
            catch { }
            return set;
        }

        public static List<Section> Collect()
        {
            var list = new List<Section>();

            // System
            var sys = new Section("System");
            sys.Add("Computer name", Environment.MachineName);
            double totalRam = 0;
            foreach (var cs in Query("Win32_ComputerSystem"))
            {
                sys.Add("Manufacturer", S(cs, "Manufacturer"));
                sys.Add("Model", S(cs, "Model"));
                sys.Add("System type", S(cs, "SystemType"));
                totalRam = N(cs, "TotalPhysicalMemory");
            }
            foreach (var bb in Query("Win32_BaseBoard"))
                sys.Add("Motherboard", S(bb, "Manufacturer") + " " + S(bb, "Product"));
            foreach (var bios in Query("Win32_BIOS"))
            {
                var date = CimDate(S(bios, "ReleaseDate"));
                sys.Add("BIOS", S(bios, "Manufacturer") + " " + S(bios, "SMBIOSBIOSVersion") + (date == "" ? "" : "  (" + date + ")"));
                var serial = S(bios, "SerialNumber");
                if (serial != "" && !serial.StartsWith("To be filled", StringComparison.OrdinalIgnoreCase) && serial != "Default string" && serial != "System Serial Number")
                    sys.Add("Serial number", serial);
            }
            list.Add(sys);

            // Operating system
            var osSec = new Section("Operating System");
            foreach (var os in Query("Win32_OperatingSystem"))
            {
                string displayVer = "";
                try
                {
                    using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                        if (k != null) displayVer = (k.GetValue("DisplayVersion") as string) ?? "";
                }
                catch { }
                osSec.Add("Name", S(os, "Caption").Replace("Microsoft ", "") + (displayVer == "" ? "" : " " + displayVer));
                osSec.Add("Version", S(os, "Version") + "  (build " + S(os, "BuildNumber") + ")");
                osSec.Add("Architecture", S(os, "OSArchitecture"));
                osSec.Add("Installed", CimDate(S(os, "InstallDate")));
                try
                {
                    var boot = ManagementDateTimeConverter.ToDateTime(S(os, "LastBootUpTime"));
                    var up = DateTime.Now - boot;
                    osSec.Add("Uptime", string.Format("{0} d {1} h {2} min", up.Days, up.Hours, up.Minutes));
                }
                catch { }
            }
            list.Add(osSec);

            // CPU
            int cpuIdx = 0;
            var cpus = Query("Win32_Processor");
            foreach (var p in cpus)
            {
                cpuIdx++;
                var c = new Section(cpus.Count > 1 ? "Processor " + cpuIdx : "Processor (CPU)");
                c.Add("Name", S(p, "Name"));
                c.Add("Manufacturer", S(p, "Manufacturer"));
                c.Add("Cores / Threads", S(p, "NumberOfCores") + " cores / " + S(p, "NumberOfLogicalProcessors") + " threads");
                double mhz = N(p, "MaxClockSpeed");
                if (mhz > 0) c.Add("Base clock", (mhz / 1000).ToString("0.00") + " GHz");
                double l2 = N(p, "L2CacheSize"), l3 = N(p, "L3CacheSize");
                if (l2 > 0) c.Add("L2 cache", Size(l2 * 1024));
                if (l3 > 0) c.Add("L3 cache", Size(l3 * 1024));
                c.Add("Socket", S(p, "SocketDesignation"));
                var virt = S(p, "VirtualizationFirmwareEnabled");
                if (virt != "") c.Add("Virtualization", virt == "True" ? "Enabled" : "Disabled");
                list.Add(c);
            }

            // Memory
            var mem = new Section("Memory (RAM)");
            double installed = 0;
            int slot = 0;
            var modules = new List<KeyValuePair<string, string>>();
            string firstType = "", firstSpeed = "";
            foreach (var m in Query("Win32_PhysicalMemory"))
            {
                slot++;
                var parts = new List<string>();
                double cap = N(m, "Capacity");
                installed += cap;
                parts.Add(Size(cap));
                var type = MemType((int)N(m, "SMBIOSMemoryType"));
                if (type != "") { parts.Add(type); if (firstType == "") firstType = type; }
                double speed = N(m, "ConfiguredClockSpeed");
                if (speed <= 0) speed = N(m, "Speed");
                if (speed > 0) { parts.Add(speed + " MT/s"); if (firstSpeed == "") firstSpeed = speed + " MT/s"; }
                var maker = RamMaker(S(m, "Manufacturer"), S(m, "PartNumber"));
                if (maker != "") parts.Add(maker);
                var part = S(m, "PartNumber");
                if (part != "") parts.Add(part);
                var loc = S(m, "DeviceLocator");
                modules.Add(new KeyValuePair<string, string>(loc != "" ? loc : "Module " + slot, string.Join("  ·  ", parts)));
            }
            if (installed > 0) mem.Add("Installed", Size(installed) + (firstType != "" ? " " + firstType : "") + (firstSpeed != "" ? " · " + firstSpeed : ""));
            if (totalRam > 0) mem.Add("Usable", Size(totalRam));
            int slots = 0;
            foreach (var a in Query("Win32_PhysicalMemoryArray")) slots += (int)N(a, "MemoryDevices");
            if (slot > 0) mem.Add("Slots used", slot + (slots >= slot ? " of " + slots : ""));
            foreach (var kv in modules) mem.Add(kv.Key, kv.Value);
            list.Add(mem);

            // GPUs
            var vram = GpuMemoryFromRegistry();
            var gpus = Query("Win32_VideoController");
            // Windows makes up a 1024 x 768 mode for a card with no screen on it (a laptop's gaming graphics hands
            // its picture to the main graphics), so the mode is only shown for the cards that drive a screen.
            var onScreen = GpusWithScreen();
            bool screensKnown = gpus.Any(g => onScreen.Contains(S(g, "Name")));
            int gi = 0;
            foreach (var g in gpus)
            {
                gi++;
                var name = S(g, "Name");
                var sec = new Section(gpus.Count > 1 ? "Graphics Card " + gi : "Graphics Card (GPU)");
                sec.Add("Name", name);
                ulong v;
                if (vram.TryGetValue(name, out v)) sec.Add("Video memory", Size(v));
                else if (N(g, "AdapterRAM") > 0) sec.Add("Video memory", Size(N(g, "AdapterRAM")));
                sec.Add("Driver version", S(g, "DriverVersion"));
                sec.Add("Driver date", CimDate(S(g, "DriverDate")));
                double w = N(g, "CurrentHorizontalResolution"), h = N(g, "CurrentVerticalResolution"), hz = N(g, "CurrentRefreshRate");
                if (screensKnown && !onScreen.Contains(name)) sec.Add("Screen", "None connected (normal for a laptop's gaming graphics)");
                else if (w > 0) sec.Add("Current mode", w + " x " + h + (hz > 0 ? " @ " + hz + " Hz" : ""));
                int err = (int)N(g, "ConfigManagerErrorCode");
                sec.Add("Status", err == 0 ? "Working" : "Device problem (code " + err + ")");
                list.Add(sec);
            }

            // Displays
            try
            {
                var outs = DisplayInfo.Read();
                int di = 0;
                foreach (var o in outs)
                {
                    di++;
                    var d = new Section(outs.Count > 1 ? "Display " + di + (o.Internal ? " (built-in)" : "") : "Display");
                    d.Add("Screen", o.Title);
                    if (o.Maker != "") d.Add("Panel maker", o.Maker);
                    if (o.PanelModel != "") d.Add("Panel model", o.PanelModel);
                    if (o.Year > 0) d.Add("Manufactured", o.Year + (o.Week > 0 && o.Week <= 53 ? " (week " + o.Week + ")" : ""));
                    if (o.DiagonalInch > 0) d.Add("Size", o.DiagonalInch.ToString("0.0") + "″  (" + o.SizeText + ")");
                    if (o.NativeW > 0) d.Add("Native resolution", o.NativeW + " × " + o.NativeH);
                    if (o.CurW > 0) d.Add("Current mode", o.CurW + " × " + o.CurH + " @ " + o.CurHz + " Hz");
                    if (o.RefreshRates.Count > 0) d.Add("Refresh rates", string.Join(", ", o.RefreshRates) + " Hz");
                    if (o.Ppi > 0) d.Add("Pixel density", o.Ppi.ToString("0") + " pixels per inch");
                    if (o.Scaling > 0) d.Add("Windows scaling", o.Scaling + "%");
                    if (o.Internal) d.Add("Touch screen", DisplayInfo.TouchText());
                    list.Add(d);
                }
            }
            catch { }

            // Storage
            var st = new Section("Storage");
            var kinds = new Dictionary<string, string>();
            foreach (var pd in Query("MSFT_PhysicalDisk", @"root\Microsoft\Windows\Storage"))
            {
                var kind = DiskKind((int)N(pd, "MediaType"), (int)N(pd, "BusType"));
                if (kind != "") kinds[S(pd, "DeviceId")] = kind;
            }
            // the PC's own disks first; drives plugged in by USB (a flash drive with this app on it, say) come last
            var usbDisks = new List<KeyValuePair<string, string>>();
            foreach (var d in Query("Win32_DiskDrive").OrderBy(o => N(o, "Index")))
            {
                string kind;
                kinds.TryGetValue(S(d, "Index"), out kind);
                bool usb = (kind ?? "").StartsWith("USB") || S(d, "InterfaceType") == "USB";
                if (usb && string.IsNullOrEmpty(kind)) kind = "USB drive";
                var detail = DiskSize(N(d, "Size"));
                if (!string.IsNullOrEmpty(kind)) detail += "  ·  " + kind;
                else if (S(d, "InterfaceType") != "") detail += "  ·  " + S(d, "InterfaceType");
                var model = Regex.Replace(S(d, "Model"), @"\s+", " ");
                if (usb) usbDisks.Add(new KeyValuePair<string, string>(model, detail));
                else st.Add(model, detail);
            }
            foreach (var u in usbDisks) st.Add(u.Key, u.Value);
            foreach (var di in DriveInfo.GetDrives())
            {
                try
                {
                    if (!di.IsReady || di.DriveType != DriveType.Fixed) continue;
                    double used = 1 - (double)di.TotalFreeSpace / di.TotalSize;
                    st.Add("Drive " + di.Name.TrimEnd('\\') + (di.VolumeLabel != "" ? " (" + di.VolumeLabel + ")" : ""),
                        Size(di.TotalFreeSpace) + " free of " + Size(di.TotalSize) + "  ·  " + (used * 100).ToString("0") + "% used  ·  " + di.DriveFormat);
                }
                catch { }
            }
            list.Add(st);

            // Battery (summary; details are on the Battery page)
            var bi = BatteryData.Read();
            if (bi.Present)
            {
                var bat = new Section("Battery");
                bat.Add("Name", (bi.Maker + " " + bi.Name).Trim());
                if (bi.Health >= 0) bat.Add("Health", Math.Min(100, bi.Health).ToString("0") + "% of original capacity");
                if (bi.DesignMWh > 0) bat.Add("Design capacity", (bi.DesignMWh / 1000).ToString("0.0") + " Wh");
                if (bi.FullMWh > 0) bat.Add("Full charge capacity", (bi.FullMWh / 1000).ToString("0.0") + " Wh");
                bat.Add("Charge cycles", bi.Cycles > 0 ? bi.Cycles.ToString() : "Not reported by this battery");
                bat.Add("Type", bi.Chemistry);
                list.Add(bat);
            }

            // Network
            var net = new Section("Network");
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    if (Net.IsVirtual(ni.Description)) continue;
                    bool up = ni.OperationalStatus == OperationalStatus.Up;
                    var ip = up ? ni.GetIPProperties().UnicastAddresses
                        .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                        .Select(a => a.Address.ToString()).FirstOrDefault() : null;
                    var detail = ni.Description + (up ? "" : "  ·  not connected");
                    if (up && ni.Speed > 0) detail += "  ·  " + (ni.Speed >= 1000000000 ? (ni.Speed / 1e9).ToString("0.#") + " Gbps" : (ni.Speed / 1e6).ToString("0") + " Mbps");
                    if (ip != null) detail += "  ·  " + ip;
                    net.Add(ni.Name, detail);
                }
            }
            catch { }
            var bt = Net.BluetoothAdapter();
            net.Add("Bluetooth", bt == "" ? "Not found" : bt);
            list.Add(net);

            Last = list;
            return list;
        }

        public static Section Find(string titleStart)
        {
            if (Last == null) return null;
            return Last.FirstOrDefault(s => s.Title.StartsWith(titleStart));
        }

        public static string Report(List<Section> sections)
        {
            var sb = new StringBuilder();
            sb.AppendLine(App.Name + " report - " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            sb.AppendLine(new string('=', 50));
            foreach (var s in sections)
            {
                sb.AppendLine();
                sb.AppendLine("[" + s.Title + "]");
                foreach (var kv in s.Items) sb.AppendLine("  " + kv.Key + ": " + kv.Value);
            }
            return sb.ToString();
        }
    }

    // Short, readable facts for the overview tiles and the report.
    static class Facts
    {
        static Section F(List<Section> s, string start)
        {
            return s == null ? null : s.FirstOrDefault(x => x.Title.StartsWith(start));
        }

        static string G(List<Section> s, string section, string key)
        {
            var x = F(s, section);
            return x == null ? "" : x.Get(key);
        }

        public static string Model(List<Section> s)
        {
            var maker = G(s, "System", "Manufacturer").Replace("Dell Inc.", "Dell").Replace("LENOVO", "Lenovo").Replace("HP Inc.", "HP")
                .Replace("Hewlett-Packard", "HP").Replace("ASUSTeK COMPUTER INC.", "ASUS").Trim();
            var model = G(s, "System", "Model").Trim();
            // the model name often already starts with the maker ("Dell G15 5511")
            var m = model.StartsWith(maker.Split(' ')[0], StringComparison.OrdinalIgnoreCase) ? model : (maker + " " + model).Trim();
            return m == "" ? "This PC" : m;
        }

        public static string Serial(List<Section> s) { return G(s, "System", "Serial number"); }

        public static string Short(string cpu)
        {
            cpu = cpu.Replace("(R)", "").Replace("(TM)", "").Replace("(tm)", "").Replace(" CPU", "");
            int at = cpu.IndexOf(" @");
            if (at > 0) cpu = cpu.Substring(0, at);
            return Regex.Replace(cpu, @"\s+", " ").Trim();
        }

        public static string CpuName(List<Section> s) { return Short(G(s, "Processor", "Name")); }

        public static string CpuSub(List<Section> s)
        {
            var ct = G(s, "Processor", "Cores / Threads").Replace(" / ", " · ");
            var clock = G(s, "Processor", "Base clock");
            return ct + (clock != "" ? " · " + clock + " base" : "");
        }

        public static string Ram(List<Section> s)
        {
            var inst = G(s, "Memory", "Installed");
            if (inst == "") return G(s, "Memory", "Usable");
            int dot = inst.IndexOf(" · ");
            return dot > 0 ? inst.Substring(0, dot) : inst;
        }

        public static string RamSub(List<Section> s)
        {
            var inst = G(s, "Memory", "Installed");
            int dot = inst.IndexOf(" · ");
            var speed = dot > 0 ? inst.Substring(dot + 3) : "";
            var slots = G(s, "Memory", "Slots used");
            return (speed + (slots != "" ? (speed != "" ? " · " : "") + slots + " slots used" : "")).Trim();
        }

        static List<Section> Gpus(List<Section> s)
        {
            return s == null ? new List<Section>() : s.Where(x => x.Title.StartsWith("Graphics")).ToList();
        }

        static bool Dedicated(string n)
        {
            n = n.ToUpperInvariant();
            return n.Contains("NVIDIA") || n.Contains("GEFORCE") || n.Contains("RTX") || n.Contains("RADEON RX") || n.Contains("ARC ") || n.Contains("QUADRO");
        }

        public static string GpuName(List<Section> s)
        {
            var g = Gpus(s);
            if (g.Count == 0) return "";
            var main = g.FirstOrDefault(x => Dedicated(x.Get("Name"))) ?? g[0];
            return main.Get("Name").Replace("NVIDIA ", "").Replace("(R)", "");
        }

        public static string GpuSub(List<Section> s)
        {
            var g = Gpus(s);
            if (g.Count == 0) return "";
            var main = g.FirstOrDefault(x => Dedicated(x.Get("Name"))) ?? g[0];
            var parts = new List<string>();
            if (main.Get("Video memory") != "") parts.Add(main.Get("Video memory"));
            foreach (var o in g) if (o != main) parts.Add("+ " + o.Get("Name").Replace("(R)", ""));
            return string.Join(" · ", parts);
        }

        // The PC's own disks: drives plugged in by USB don't count (unless there's nothing else).
        static List<KeyValuePair<string, string>> OwnDisks(Section st)
        {
            var disks = st.Items.Where(i => !i.Key.StartsWith("Drive ")).ToList();
            var own = disks.Where(i => !i.Value.Contains("USB")).ToList();
            return own.Count > 0 ? own : disks;
        }

        public static string Disk(List<Section> s)
        {
            var st = F(s, "Storage");
            if (st == null) return "";
            var d = OwnDisks(st).FirstOrDefault();
            return d.Key ?? "";
        }

        public static string DiskSub(List<Section> s)
        {
            var st = F(s, "Storage");
            if (st == null) return "";
            var disks = OwnDisks(st);
            if (disks.Count == 0) return "";
            var sub = disks[0].Value;
            if (disks.Count > 1) sub += " · +" + (disks.Count - 1) + " more";
            return sub;
        }

        public static string Screen(List<Section> s)
        {
            var d = F(s, "Display");
            if (d == null) return "";
            var size = d.Get("Size");
            int p = size.IndexOf("  (");
            if (p > 0) size = size.Substring(0, p);
            var res = d.Get("Native resolution");
            if (res == "") res = d.Get("Current mode");
            return (size != "" ? size + " · " : "") + res;
        }

        public static string ScreenSub(List<Section> s)
        {
            var d = F(s, "Display");
            if (d == null) return "";
            var cur = d.Get("Current mode");
            int at = cur.IndexOf("@ ");
            var hz = at >= 0 ? cur.Substring(at + 2) : "";
            var maker = d.Get("Panel maker");
            return (hz + (maker != "" ? (hz != "" ? " · " : "") + maker : "")).Trim();
        }

        public static string Battery(List<Section> s)
        {
            var b = F(s, "Battery");
            if (b == null) return "No battery";
            var h = b.Get("Health");
            int p = h.IndexOf('%');
            return p > 0 ? h.Substring(0, p + 1) + " health" : "Battery found";
        }

        public static string BatterySub(List<Section> s)
        {
            var b = F(s, "Battery");
            if (b == null) return "Desktop PC or no battery detected";
            var full = b.Get("Full charge capacity");
            var design = b.Get("Design capacity");
            return full != "" && design != "" ? full + " of " + design + " when new" : "";
        }

        public static string Windows(List<Section> s) { return G(s, "Operating", "Name"); }

        public static string WindowsName(List<Section> s)
        {
            var n = G(s, "Operating", "Name");
            var m = Regex.Match(n, @"^(Windows \d+ \w+)");
            return m.Success ? m.Groups[1].Value : n;
        }

        public static string WindowsSub(List<Section> s)
        {
            var n = G(s, "Operating", "Name");
            var m = Regex.Match(n, @"(\d\dH\d)$");
            var build = Regex.Match(G(s, "Operating", "Version"), @"build (\d+)");
            return ((m.Success ? m.Groups[1].Value : "") + (build.Success ? " · build " + build.Groups[1].Value : "")).Trim(' ', '·');
        }

        public static string Wifi(List<Section> s)
        {
            var n = F(s, "Network");
            if (n == null) return "";
            var w = n.Items.FirstOrDefault(i => i.Key.StartsWith("Wi-Fi") || i.Value.IndexOf("Wireless", StringComparison.OrdinalIgnoreCase) >= 0 || i.Value.IndexOf("Wi-Fi", StringComparison.OrdinalIgnoreCase) >= 0);
            if (w.Value == null) return "No Wi-Fi adapter";
            var v = w.Value;
            int p = v.IndexOf("  ·  ");
            return (p > 0 ? v.Substring(0, p) : v).Replace("(R)", "");
        }

        public static string WifiSub(List<Section> s)
        {
            var bt = G(s, "Network", "Bluetooth");
            return "Bluetooth: " + (bt == "" || bt == "Not found" ? "not found" : "yes");
        }
    }
}
