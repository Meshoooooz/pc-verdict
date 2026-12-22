// Windows & security page: activation, company lock (Autopilot / MDM / domain), driver problems,
// and security status (Secure Boot, TPM, BitLocker, antivirus, BIOS and install dates).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace PCVerdict
{
    class SecurityPage : Page
    {
        class CheckCard
        {
            public Badge Badge;
            public TextBlock Summary;
            public StackPanel Lines;
            public Border View;
        }

        readonly CheckCard activation, ownership, drivers;
        readonly Grid infoGrid;
        bool loaded;

        [StructLayout(LayoutKind.Sequential)]
        struct TBS_DEVICE_INFO { public uint structVersion, tpmVersion, tpmInterfaceType, tpmImpRevision; }
        [DllImport("tbs.dll")] static extern uint Tbsi_GetDeviceInfo(uint size, out TBS_DEVICE_INFO info);

        public SecurityPage() : base("security", "Windows & security", "Is Windows genuine, is the PC free of company locks, are all drivers working, and is it secure?")
        {
            var all = Action("Run all checks", "BtnPrimary");
            all.Click += async (s, e) => { await RunActivation(); await RunOwnership(); await RunDrivers(); LoadInfo(); };

            var grid = new CardGrid { MinColumnWidth = 360, MaxColumns = 3 };
            Body.Children.Add(grid);
            activation = MakeCard(grid, "Windows activation", Icons.Windows, T.Accent2, "windows", () => RunActivation());
            ownership = MakeCard(grid, "Company lock & management", Icons.Lock, T.Warn, "ownership", () => RunOwnership());
            drivers = MakeCard(grid, "Drivers & devices", Icons.Checklist, T.Good, "drivers", () => RunDrivers());

            Body.Children.Add(Ui.Label("Security and system"));
            infoGrid = new Grid();
            var info = Ui.Card(null, infoGrid);
            Body.Children.Add(info);

            var tips = new StackPanel();
            tips.Children.Add(Ui.Muted("•  Restart and open the BIOS setup (F2 on Dell, F2/Del/F10 on others): it must not ask for a password you don't have.\n" +
                                       "•  The seller should sign out of their Microsoft account and turn off \"Find my device\" before handing it over.\n" +
                                       "•  Best: reset Windows (Settings › System › Recovery › Reset this PC) in front of you. A PC locked to a company " +
                                       "will ask for a work account after the reset."));
            Body.Children.Add(Ui.Card("Before you buy", tips, double.NaN, Icons.Shield, T.Accent));
        }

        CheckCard MakeCard(CardGrid grid, string title, string icon, System.Windows.Media.SolidColorBrush color, string id, Func<Task> run)
        {
            var c = new CheckCard();
            var sp = new StackPanel();
            c.Badge = new Badge(Results.Get(id).Status) { Margin = new Thickness(0, 0, 0, 10) };
            sp.Children.Add(c.Badge);
            c.Summary = Ui.Text("Not checked yet.", 13.5, T.Text, FontWeights.SemiBold);
            sp.Children.Add(c.Summary);
            c.Lines = new StackPanel();
            sp.Children.Add(c.Lines);
            var b = Ui.Btn("Check");
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.Margin = new Thickness(0, 8, 0, 0);
            b.Click += async (s, e) => { b.IsEnabled = false; try { await run(); } finally { b.IsEnabled = true; } };
            sp.Children.Add(b);
            c.View = Ui.Card(title, sp, double.NaN, icon, color);
            grid.Children.Add(c.View);
            Results.Changed += t => { if (t.Id == id) c.Badge.Set(t.Status); };
            return c;
        }

        static void Show(CheckCard c, string summary, List<string> lines)
        {
            c.Summary.Text = summary;
            c.Lines.Children.Clear();
            foreach (var l in lines) c.Lines.Children.Add(new TextBlock { Text = "•  " + l, FontSize = 12.5, Foreground = T.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
        }

        public override void OnShown()
        {
            if (loaded) return;
            loaded = true;
            LoadInfo();
            var t = AutoChecks();
        }

        async Task AutoChecks()
        {
            if (Results.Get("windows").Status == TestStatus.NotRun) await RunActivation();
            if (Results.Get("ownership").Status == TestStatus.NotRun) await RunOwnership();
            if (Results.Get("drivers").Status == TestStatus.NotRun) await RunDrivers();
        }

        // ---------------------------------------------------------- activation

        public async Task RunActivation()
        {
            Results.Set("windows", TestStatus.Running, "");
            activation.Summary.Text = "Checking…";
            var lines = new List<string>();
            TestStatus st;
            string summary, detail;
            var products = await Task.Run(() => SysInfo.Query(
                "SoftwareLicensingProduct WHERE ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL"));
            var p = products.OrderByDescending(x => SysInfo.N(x, "LicenseStatus") == 1).FirstOrDefault();
            bool firmwareKey = await Task.Run(() =>
            {
                var svc = SysInfo.Query("SoftwareLicensingService").FirstOrDefault();
                return svc != null && SysInfo.S(svc, "OA3xOriginalProductKey") != "";
            });
            if (p == null)
            {
                st = TestStatus.Fail;
                summary = "Windows is not activated";
                detail = "No Windows license found";
                lines.Add("No product key is installed.");
            }
            else
            {
                int status = (int)SysInfo.N(p, "LicenseStatus");
                var channel = SysInfo.S(p, "ProductKeyChannel");
                var name = SysInfo.S(p, "Name").Replace("Windows(R), ", "Windows ").Replace(" edition", "");
                string chan = channel.StartsWith("OEM") ? "OEM (came with the PC)" : channel == "Retail" ? "Retail (bought separately)" :
                              channel.Contains("GVLK") ? "Volume / KMS" : channel.Contains("MAK") ? "Volume (MAK)" : channel;
                lines.Add("Edition: " + name);
                if (chan != "") lines.Add("License type: " + chan);
                lines.Add("Windows key stored in the PC's firmware: " + (firmwareKey ? "yes" : "no"));
                string[] states = { "Not activated", "Activated", "Grace period", "Grace period (hardware changed)", "Not genuine", "Not activated (notification mode)", "Extended grace period" };
                var stateText = status >= 0 && status < states.Length ? states[status] : "Unknown (" + status + ")";
                if (status == 1 && channel.Contains("GVLK"))
                {
                    st = TestStatus.Warn;
                    summary = "Activated with a volume (KMS) license";
                    lines.Add("Normal for company PCs. On a private PC this often means an unofficial activation that can stop working.");
                }
                else if (status == 1)
                {
                    st = TestStatus.Pass;
                    summary = "Windows is activated";
                }
                else
                {
                    st = TestStatus.Fail;
                    summary = stateText;
                    double grace = SysInfo.N(p, "GracePeriodRemaining");
                    if (grace > 0) lines.Add("Time left: " + (grace / 60 / 24).ToString("0") + " days");
                }
                detail = name + ": " + (status == 1 ? "activated" : stateText.ToLowerInvariant()) + (chan != "" ? " (" + chan + " license)" : "");
            }
            Show(activation, summary, lines);
            Results.Set("windows", st, detail);
        }

        // ---------------------------------------------------------- company lock

        public async Task RunOwnership()
        {
            Results.Set("ownership", TestStatus.Running, "");
            ownership.Summary.Text = "Checking…";
            var fails = new List<string>();
            var warns = new List<string>();
            var lines = new List<string>();
            await Task.Run(() =>
            {
                // Autopilot: registered to a company → after a reset Windows asks for that company's account
                try
                {
                    using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Provisioning\Diagnostics\Autopilot"))
                    {
                        var dom = k == null ? "" : (k.GetValue("CloudAssignedTenantDomain") as string ?? "");
                        var tenant = k == null ? "" : (k.GetValue("CloudAssignedTenantId") as string ?? "");
                        if (dom != "" || tenant != "") fails.Add("Registered in Windows Autopilot to " + (dom != "" ? dom : "an organization") + " (it will ask for a work account after a reset)");
                        else lines.Add("Windows Autopilot: not registered");
                    }
                }
                catch { }

                // MDM enrollment (Intune and similar)
                var mdm = new List<string>();
                try
                {
                    using (var en = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Enrollments"))
                        if (en != null)
                            foreach (var name in en.GetSubKeyNames())
                                using (var k = en.OpenSubKey(name))
                                {
                                    var provider = k == null ? "" : (k.GetValue("ProviderID") as string ?? "");
                                    if (provider == "") continue;
                                    var upn = k.GetValue("UPN") as string ?? "";
                                    var at = upn.IndexOf('@');
                                    mdm.Add(provider + (at > 0 ? " (" + upn.Substring(at + 1) + ")" : ""));
                                }
                }
                catch { }
                if (mdm.Count > 0) fails.Add("Managed by an organization (device management: " + string.Join(", ", mdm.Distinct()) + ")");
                else lines.Add("Device management (MDM / Intune): none");

                // domain and Entra ID (Azure AD)
                var cs = SysInfo.Query("Win32_ComputerSystem").FirstOrDefault();
                if (cs != null && SysInfo.S(cs, "PartOfDomain") == "True") warns.Add("Joined to the company domain \"" + SysInfo.S(cs, "Domain") + "\"");
                else lines.Add("Company domain: not joined");
                var ds = App.Capture("dsregcmd.exe", "/status", 10000);
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var line in ds.Split('\n'))
                {
                    var m = Regex.Match(line, @"^\s*(\w+)\s*:\s*(.*?)\s*$");
                    if (m.Success && !map.ContainsKey(m.Groups[1].Value)) map[m.Groups[1].Value] = m.Groups[2].Value;
                }
                string v;
                string tenantName = map.TryGetValue("TenantName", out v) ? v : "";
                if (map.TryGetValue("AzureAdJoined", out v) && v.Equals("YES", StringComparison.OrdinalIgnoreCase))
                    warns.Add("Joined to a work/school organization (Microsoft Entra ID" + (tenantName != "" ? ": " + tenantName : "") + ")");
                else if (ds != "") lines.Add("Work/school join (Entra ID): no");
                if (map.TryGetValue("WorkplaceJoined", out v) && v.Equals("YES", StringComparison.OrdinalIgnoreCase))
                    warns.Add("A work or school account is added (remove it in Settings › Accounts › Access work or school)");
            });
            TestStatus st;
            string summary;
            var all = new List<string>();
            all.AddRange(fails);
            all.AddRange(warns);
            if (fails.Count > 0) { st = TestStatus.Fail; summary = "This PC is locked to an organization"; }
            else if (warns.Count > 0) { st = TestStatus.Warn; summary = "Linked to a company or school"; }
            else { st = TestStatus.Pass; summary = "No company lock or management found"; }
            all.AddRange(lines);
            Show(ownership, summary, all);
            Results.Set("ownership", st, st == TestStatus.Pass ? "Not registered to a company (no Autopilot, MDM, domain or work account)" : string.Join("; ", fails.Concat(warns)));
        }

        // ---------------------------------------------------------- drivers

        static string Problem(int code)
        {
            switch (code)
            {
                case 1: return "not configured correctly";
                case 3: return "driver may be corrupted";
                case 10: return "can't start";
                case 12: return "not enough resources";
                case 14: return "needs a restart";
                case 18: return "drivers need reinstalling";
                case 19: return "registry problem";
                case 21: return "being removed";
                case 22: return "disabled";
                case 24: return "not present or not working";
                case 28: return "no driver installed";
                case 29: return "disabled in the firmware/BIOS";
                case 31: return "not working properly";
                case 32: return "driver disabled";
                case 37: return "driver failed to start";
                case 39: return "driver missing or corrupted";
                case 43: return "stopped: the device reported a problem";
                case 48: return "driver blocked";
                case 52: return "driver not signed";
                default: return "problem code " + code;
            }
        }

        public async Task RunDrivers()
        {
            Results.Set("drivers", TestStatus.Running, "");
            drivers.Summary.Text = "Checking…";
            var bad = await Task.Run(() => SysInfo.Query("Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0")
                .Select(o => new { Name = SysInfo.S(o, "Name"), Code = (int)SysInfo.N(o, "ConfigManagerErrorCode"), Id = SysInfo.S(o, "DeviceID") })
                .Where(o => o.Code != 45)
                .ToList());
            var total = await Task.Run(() => SysInfo.Query("Win32_PnPEntity").Count);
            var lines = bad.Select(b => (b.Name != "" ? b.Name : b.Id) + ": " + Problem(b.Code)).ToList();
            TestStatus st;
            string summary;
            if (bad.Any(b => b.Code == 43 || b.Code == 10 || b.Code == 31)) { st = TestStatus.Fail; summary = bad.Count + " device(s) not working"; }
            else if (bad.Count > 0) { st = TestStatus.Warn; summary = bad.Count + " device(s) need attention"; }
            else { st = TestStatus.Pass; summary = "All " + total + " devices work"; }
            if (bad.Count > 0) lines.Add("Open Device Manager (right-click Start) to see these devices.");
            Show(drivers, summary, lines);
            Results.Set("drivers", st, bad.Count == 0 ? "No device problems in Device Manager (" + total + " devices)" : string.Join("; ", lines.Take(Math.Min(6, bad.Count))));
        }

        // ---------------------------------------------------------- security info

        async void LoadInfo()
        {
            var items = await Task.Run(() => ReadInfo());
            infoGrid.Children.Clear();
            infoGrid.RowDefinitions.Clear();
            infoGrid.ColumnDefinitions.Clear();
            infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            int half = (items.Count + 1) / 2;
            var left = Ui.KV(items.Take(half), 150);
            var right = Ui.KV(items.Skip(half), 150);
            Grid.SetColumn(right, 2);
            infoGrid.Children.Add(left);
            infoGrid.Children.Add(right);
        }

        List<KeyValuePair<string, string>> ReadInfo()
        {
            var r = new List<KeyValuePair<string, string>>();
            // Secure Boot
            string sb = "Unknown";
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State"))
                    if (k != null) { var v = k.GetValue("UEFISecureBootEnabled"); sb = v != null && Convert.ToInt32(v) == 1 ? "On" : "Off (can be turned on in the BIOS)"; }
                    else sb = "Not supported (legacy BIOS mode)";
            }
            catch { }
            r.Add(new KeyValuePair<string, string>("Secure Boot", sb));
            // TPM
            string tpm;
            try
            {
                TBS_DEVICE_INFO info;
                uint res = Tbsi_GetDeviceInfo((uint)Marshal.SizeOf(typeof(TBS_DEVICE_INFO)), out info);
                tpm = res == 0 ? (info.tpmVersion == 2 ? "TPM 2.0 (ready for Windows 11)" : "TPM 1.2 (Windows 11 needs 2.0)") : "Not found or turned off in the BIOS";
            }
            catch { tpm = "Unknown"; }
            r.Add(new KeyValuePair<string, string>("Security chip (TPM)", tpm));
            // BitLocker on C:
            r.Add(new KeyValuePair<string, string>("BitLocker (drive C:)", BitLocker()));
            // antivirus
            var av = SysInfo.Query("AntiVirusProduct", @"root\SecurityCenter2")
                .Select(o => SysInfo.S(o, "displayName") + (((int)SysInfo.N(o, "productState") >> 12 & 0xF) == 1 ? "" : " (off)")).Distinct().ToList();
            r.Add(new KeyValuePair<string, string>("Antivirus", av.Count == 0 ? "None reported" : string.Join(", ", av)));
            // Windows
            var os = SysInfo.Query("Win32_OperatingSystem").FirstOrDefault();
            DateTime installed = DateTime.MinValue;
            if (os != null)
            {
                string ver = "";
                try
                {
                    using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                        if (k != null) ver = (k.GetValue("DisplayVersion") as string ?? "") + " (build " + SysInfo.S(os, "BuildNumber") + "." + Convert.ToString(k.GetValue("UBR")) + ")";
                }
                catch { }
                var caption = SysInfo.S(os, "Caption").Replace("Microsoft ", "");
                r.Add(new KeyValuePair<string, string>("Windows version", (caption + " " + ver).Trim()));
                int build;
                if (int.TryParse(SysInfo.S(os, "BuildNumber"), out build))
                {
                    var support = SupportStatus(build, caption);
                    if (support != "") r.Add(new KeyValuePair<string, string>("Windows support", support));
                }
                try { installed = System.Management.ManagementDateTimeConverter.ToDateTime(SysInfo.S(os, "InstallDate")); } catch { }
                if (installed > DateTime.MinValue) r.Add(new KeyValuePair<string, string>("Windows installed", installed.ToString("d MMM yyyy")));
            }
            var hot = SysInfo.Query("Win32_QuickFixEngineering").Select(o => SysInfo.S(o, "InstalledOn")).Select(s =>
            {
                DateTime d;
                return DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out d) ? d : DateTime.MinValue;
            }).Where(d => d > DateTime.MinValue).ToList();
            if (hot.Count > 0)
            {
                var last = hot.Max();
                int days = (int)(DateTime.Now - last).TotalDays;
                if (installed > DateTime.MinValue && last < installed.Date)
                    r.Add(new KeyValuePair<string, string>("Last Windows update", "None installed since Windows was set up: run Windows Update"));
                else
                    r.Add(new KeyValuePair<string, string>("Last Windows update", last.ToString("d MMM yyyy") + (days > 60 ? "  (" + days + " days ago: update Windows)" : "")));
            }
            var bios = SysInfo.Query("Win32_BIOS").FirstOrDefault();
            if (bios != null)
            {
                var date = SysInfo.CimDate(SysInfo.S(bios, "ReleaseDate"));
                r.Add(new KeyValuePair<string, string>("BIOS", SysInfo.S(bios, "SMBIOSBIOSVersion") + (date != "" ? "  (" + date + ")" : "")));
            }
            r.Add(new KeyValuePair<string, string>("This app runs as", App.IsAdmin ? "Administrator (all checks available)" : "Standard user (some checks need admin)"));
            return r;
        }

        // End of security updates for each Windows version (Home / Pro; Enterprise and Education get longer).
        static string SupportStatus(int build, string caption)
        {
            bool ent = caption.IndexOf("Enterprise", StringComparison.OrdinalIgnoreCase) >= 0 || caption.IndexOf("Education", StringComparison.OrdinalIgnoreCase) >= 0;
            string name;
            DateTime end;
            switch (build)
            {
                case 19045: name = "Windows 10 22H2"; end = new DateTime(2025, 10, 14); break;
                case 22000: name = "21H2"; end = ent ? new DateTime(2024, 10, 8) : new DateTime(2023, 10, 10); break;
                case 22621: name = "22H2"; end = ent ? new DateTime(2025, 10, 14) : new DateTime(2024, 10, 8); break;
                case 22631: name = "23H2"; end = ent ? new DateTime(2026, 11, 10) : new DateTime(2025, 11, 11); break;
                case 26100: name = "24H2"; end = ent ? new DateTime(2027, 10, 12) : new DateTime(2026, 10, 13); break;
                case 26200: name = "25H2"; end = ent ? new DateTime(2028, 10, 10) : new DateTime(2027, 10, 12); break;
                default: return "";
            }
            if (DateTime.Today > end)
                return build == 19045
                    ? "Ended " + end.ToString("d MMM yyyy") + ": no more security updates (upgrade to Windows 11 if the PC supports it)"
                    : "Version " + name + " stopped getting security updates on " + end.ToString("d MMM yyyy") + ": install the latest version from Windows Update (free)";
            return "Gets security updates until " + end.ToString("d MMM yyyy");
        }

        static string BitLocker()
        {
            try
            {
                if (App.IsAdmin)
                {
                    foreach (var v in SysInfo.Query("Win32_EncryptableVolume WHERE DriveLetter='C:'", @"root\cimv2\Security\MicrosoftVolumeEncryption"))
                    {
                        int p = (int)SysInfo.N(v, "ProtectionStatus");
                        return p == 1 ? "On (encrypted). Make sure you get the recovery key." : p == 0 ? "Off" : "Unknown";
                    }
                }
                var shellType = Type.GetTypeFromProgID("Shell.Application");
                var shell = Activator.CreateInstance(shellType);
                var ns = shellType.InvokeMember("NameSpace", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { @"C:\" });
                var self = ns.GetType().InvokeMember("Self", System.Reflection.BindingFlags.GetProperty, null, ns, null);
                var val = self.GetType().InvokeMember("ExtendedProperty", System.Reflection.BindingFlags.InvokeMethod, null, self, new object[] { "System.Volume.BitLockerProtection" });
                int s = val == null ? -1 : Convert.ToInt32(val);
                switch (s)
                {
                    case 1: return "On (encrypted). Make sure you get the recovery key.";
                    case 2: return "Off";
                    case 3: return "Encrypting…";
                    case 4: return "Decrypting…";
                    case 5: return "On, protection suspended";
                    case 6: return "On (locked)";
                    default: return "Not available";
                }
            }
            catch { return "Unknown"; }
        }
    }
}
