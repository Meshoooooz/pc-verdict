// PC Verdict Setup: installs PCVerdict.exe and the 4K test video (stored inside this file) to Program Files, adds
// Start menu and desktop shortcuts and an entry in Settings > Apps, and removes it all again. Built by
// setup\build-setup.ps1, which builds this file twice: a small uninstall.exe (no files inside), then the setup with
// PCVerdict.exe, uninstall.exe and the video inside.
//
//   PCVerdict-Setup.exe [/S] [/D=<folder>] [/nodesktop] [/norun]   install (/S: no window)
//   uninstall.exe [/S]                                             uninstall (put in the install folder)
//
// With its manifest it always runs as administrator and installs for every user. A copy built without the manifest
// (only for testing) installs just for the current user instead.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

[assembly: AssemblyTitle("PC Verdict Setup")]
[assembly: AssemblyProduct("PC Verdict")]
[assembly: AssemblyCompany(PCVerdict.Setup.Publisher)]
[assembly: AssemblyVersion(PCVerdict.Setup.Version + ".0")]
[assembly: AssemblyFileVersion(PCVerdict.Setup.Version + ".0")]

namespace PCVerdict
{
    static class Setup
    {
        public const string Name = "PC Verdict";
        public const string Version = "1.0.1";
        public const string Publisher = "Glow Digital";
        public const string Url = "https://www.glowdigital.me";
        public const string ExeName = "PCVerdict.exe";
        public const string UninstallerName = "uninstall.exe";
        const string RegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PCVerdict";

        // Other files stored inside the setup (resource name = path in the install folder). Uninstalling deletes only
        // these, so videos the user added to the Videos folder stay.
        static readonly string[] ExtraFiles = { @"Videos\1 Macaw parrot (4K).mp4", @"Videos\Credits.txt" };
        const string VideosFolder = "Videos";

        public static bool Silent;

        [STAThread]
        static int Main(string[] args)
        {
            Silent = args.Any(a => a.Equals("/S", StringComparison.OrdinalIgnoreCase));
            bool uninstall = args.Any(a => a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase)) ||
                             Path.GetFileName(SelfPath).Equals(UninstallerName, StringComparison.OrdinalIgnoreCase);
            try
            {
                if (uninstall)
                {
                    // The uninstaller can't delete itself while it runs from the install folder: run a copy from TEMP.
                    int parent = ArgInt(args, "/parent=");
                    if (parent == 0)
                    {
                        var copy = Path.Combine(Path.GetTempPath(), "pcverdict-uninstall-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");
                        File.Copy(SelfPath, copy, true);
                        var psi = new ProcessStartInfo(copy, "/uninstall /parent=" + Process.GetCurrentProcess().Id +
                                                       " \"/dir=" + Path.GetDirectoryName(SelfPath) + "\"" + (Silent ? " /S" : "")) { UseShellExecute = false };
                        Process.Start(psi).Dispose(); // the copy waits for this one to close, then removes everything
                        return 0;
                    }
                    try { using (var pp = Process.GetProcessById(parent)) pp.WaitForExit(10000); } catch { }
                    string dir = Arg(args, "/dir=") ?? InstalledDir() ?? "";
                    int code;
                    if (Silent) code = Uninstall(dir, null) ? 0 : 1;
                    else code = RunWindow(new SetupWindow(true, dir));
                    DeleteSelfLater();
                    return code;
                }

                string target = Arg(args, "/D=") ?? InstalledDir() ?? DefaultDir;
                if (Silent)
                {
                    bool ok = Install(target, !args.Any(a => a.Equals("/nodesktop", StringComparison.OrdinalIgnoreCase)), null);
                    if (ok && !args.Any(a => a.Equals("/norun", StringComparison.OrdinalIgnoreCase))) Launch(Path.Combine(FixDir(target), ExeName));
                    return ok ? 0 : 1;
                }
                return RunWindow(new SetupWindow(false, target));
            }
            catch (Exception ex)
            {
                if (!Silent) MessageBox.Show(ex.Message, Name + " Setup", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }

        static int RunWindow(SetupWindow w)
        {
            var app = new Application();
            app.Run(w);
            return w.ExitCode;
        }

        static string Arg(string[] args, string prefix)
        {
            var a = args.FirstOrDefault(x => x.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            return a == null ? null : a.Substring(prefix.Length).Trim('"');
        }

        static int ArgInt(string[] args, string prefix)
        {
            int n;
            return int.TryParse(Arg(args, prefix), out n) ? n : 0;
        }

        // ---------------------------------------------------------- where things go

        public static string SelfPath { get { return Assembly.GetExecutingAssembly().Location; } }

        static bool IsAdmin
        {
            get
            {
                try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
                catch { return false; }
            }
        }

        // every user (as administrator, always with the manifest) or just this user (test copy)
        static bool PerMachine { get { return IsAdmin; } }
        static RegistryKey Root { get { return PerMachine ? Registry.LocalMachine : Registry.CurrentUser; } }

        public static string DefaultDir
        {
            get
            {
                return PerMachine ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Name)
                                  : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Name);
            }
        }

        static string StartMenuLink { get { return Path.Combine(Environment.GetFolderPath(PerMachine ? Environment.SpecialFolder.CommonPrograms : Environment.SpecialFolder.Programs), Name + ".lnk"); } }
        static string DesktopLink { get { return Path.Combine(Environment.GetFolderPath(PerMachine ? Environment.SpecialFolder.CommonDesktopDirectory : Environment.SpecialFolder.DesktopDirectory), Name + ".lnk"); } }

        // The app always gets a folder of its own ("...\PC Verdict"), so uninstalling can never touch anything else.
        public static string FixDir(string dir)
        {
            dir = Path.GetFullPath(dir.Trim().Trim('"'));
            return Path.GetFileName(dir.TrimEnd('\\')).Equals(Name, StringComparison.OrdinalIgnoreCase) ? dir.TrimEnd('\\') : Path.Combine(dir, Name);
        }

        public static string InstalledDir()
        {
            try { using (var k = Root.OpenSubKey(RegKey)) return k == null ? null : k.GetValue("InstallLocation") as string; }
            catch { return null; }
        }

        public static string InstalledVersion()
        {
            try { using (var k = Root.OpenSubKey(RegKey)) return k == null ? null : k.GetValue("DisplayVersion") as string; }
            catch { return null; }
        }

        // ---------------------------------------------------------- install

        // progress: (0..1, text), called from this thread
        public static bool Install(string dir, bool desktop, Action<double, string> progress)
        {
            dir = FixDir(dir);
            Report(progress, 0.1, "Closing " + Name + " if it's open…");
            CloseApp(dir);

            Report(progress, 0.25, "Copying files…");
            Directory.CreateDirectory(dir);
            var exe = Path.Combine(dir, ExeName);
            if (!Extract(ExeName, exe)) throw new InvalidOperationException("This setup file is damaged: download it again.");
            var uninstaller = Path.Combine(dir, UninstallerName);
            if (!SelfPath.Equals(uninstaller, StringComparison.OrdinalIgnoreCase) && !Extract(UninstallerName, uninstaller))
                File.Copy(SelfPath, uninstaller, true);
            long bytes = new FileInfo(exe).Length + new FileInfo(uninstaller).Length;

            Report(progress, 0.4, "Copying the 4K test video…");
            foreach (var rel in ExtraFiles)
            {
                var path = Path.Combine(dir, rel);
                if (Extract(rel, path)) bytes += new FileInfo(path).Length;
            }

            Report(progress, 0.6, "Adding shortcuts…");
            Shortcut(StartMenuLink, exe, dir);
            if (desktop) Shortcut(DesktopLink, exe, dir);
            else TryDelete(DesktopLink);

            Report(progress, 0.85, "Adding " + Name + " to Settings › Apps…");
            using (var k = Root.CreateSubKey(RegKey))
            {
                k.SetValue("DisplayName", Name);
                k.SetValue("DisplayVersion", Version);
                k.SetValue("Publisher", Publisher);
                k.SetValue("DisplayIcon", exe + ",0");
                k.SetValue("InstallLocation", dir);
                k.SetValue("UninstallString", "\"" + uninstaller + "\"");
                k.SetValue("QuietUninstallString", "\"" + uninstaller + "\" /S");
                k.SetValue("URLInfoAbout", Url);
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("EstimatedSize", (int)(bytes / 1024), RegistryValueKind.DWord);
            }
            Report(progress, 1, "Done");
            return true;
        }

        // ---------------------------------------------------------- uninstall

        public static bool Uninstall(string dir, Action<double, string> progress)
        {
            Report(progress, 0.1, "Closing " + Name + " if it's open…");
            if (dir != "") CloseApp(dir);
            Report(progress, 0.4, "Removing shortcuts…");
            TryDelete(StartMenuLink);
            TryDelete(DesktopLink);
            Report(progress, 0.6, "Removing files…");
            bool ok = true;
            if (dir != "" && Directory.Exists(dir))
            {
                // only the files the setup put there; each folder goes too if nothing else is left in it
                foreach (var f in new[] { ExeName, UninstallerName }.Concat(ExtraFiles))
                {
                    if (!TryDelete(Path.Combine(dir, f))) ok = false;
                    TryDelete(Path.Combine(dir, f) + ".new");
                }
                DeleteIfEmpty(Path.Combine(dir, VideosFolder));
                DeleteIfEmpty(dir);
            }
            Report(progress, 0.9, "Removing it from Settings › Apps…");
            try { Root.DeleteSubKeyTree(RegKey, false); } catch { ok = false; }
            Report(progress, 1, "Done");
            return ok;
        }

        // ---------------------------------------------------------- helpers

        static void Report(Action<double, string> progress, double v, string text)
        {
            if (progress != null) progress(v, text);
        }

        // The copies of PC Verdict running from this folder (they keep its file locked). Copies running from anywhere
        // else (a portable copy on a USB stick, say) are left alone.
        static List<Process> AppsIn(string dir)
        {
            var list = new List<Process>();
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ExeName)))
            {
                string path = ImagePath(p.Id);
                if (path != "" && string.Equals(Path.GetDirectoryName(path), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) list.Add(p);
                else p.Dispose();
            }
            return list;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool QueryFullProcessImageName(IntPtr process, int flags, System.Text.StringBuilder name, ref int size);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        // The .exe a process runs ("" if Windows won't say). Needs only limited access, so it also works for a copy
        // running with other rights than the setup.
        static string ImagePath(int pid)
        {
            IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
            if (h == IntPtr.Zero) return "";
            try
            {
                var sb = new System.Text.StringBuilder(1024);
                int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString(0, size) : "";
            }
            finally { CloseHandle(h); }
        }

        public static bool AppRunning(string dir)
        {
            var list = AppsIn(FixDir(dir));
            foreach (var p in list) p.Dispose();
            return list.Count > 0;
        }

        static void CloseApp(string dir)
        {
            foreach (var p in AppsIn(dir))
            {
                try
                {
                    p.CloseMainWindow();
                    if (!p.WaitForExit(5000)) { p.Kill(); p.WaitForExit(5000); }
                }
                catch { }
                finally { p.Dispose(); }
            }
        }

        // Writes a file stored inside this setup to path (through a ".new" file, so a failed copy never leaves half a file).
        // False if this setup doesn't have that file.
        static bool Extract(string resource, string path)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                if (s == null) return false;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var tmp = path + ".new";
                using (var f = File.Create(tmp)) s.CopyTo(f);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                return true;
            }
        }

        static void DeleteIfEmpty(string folder)
        {
            try { if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder); } catch { }
        }

        static bool TryDelete(string path)
        {
            for (int i = 0; i < 10; i++)
            {
                try { if (File.Exists(path)) File.Delete(path); return true; }
                catch { Thread.Sleep(300); }
            }
            return false;
        }

        // a .lnk through Windows' own scripting object
        static void Shortcut(string lnk, string target, string dir)
        {
            var t = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(t);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(lnk));
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                var st = sc.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { dir });
                st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { target + ",0" });
                st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "Check a used PC before you buy it" });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
                Marshal.FinalReleaseComObject(sc);
            }
            finally { Marshal.FinalReleaseComObject(shell); }
        }

        public static void Launch(string exe)
        {
            try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) }); }
            catch { }
        }

        // the uninstaller's copy in TEMP removes itself a few seconds after it closes
        static void DeleteSelfLater()
        {
            try
            {
                Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 4 > nul & del /f /q \"" + SelfPath + "\"")
                { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
            }
            catch { }
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public static void DarkTitleBar(Window w)
        {
            try
            {
                var h = new WindowInteropHelper(w).Handle;
                int on = 1;
                if (DwmSetWindowAttribute(h, 20, ref on, 4) != 0) DwmSetWindowAttribute(h, 19, ref on, 4);
                int caption = 0x0B | (0x10 << 8) | (0x20 << 16);
                DwmSetWindowAttribute(h, 35, ref caption, 4);
            }
            catch { }
        }
    }

    // The setup / uninstall window, in the app's dark style.
    class SetupWindow : Window
    {
        static readonly Brush Bg = B("#0B1020"), Card = B("#131B2F"), Line = B("#2C3858"), Text = B("#E6E9F2"), Muted = B("#8D97B5"),
                              Good = B("#34D399"), Bad = B("#F87171");

        readonly bool uninstall;
        readonly StackPanel body = new StackPanel();
        readonly StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
        readonly ProgressBar bar = new ProgressBar { Height = 6, Maximum = 1, Margin = new Thickness(0, 18, 0, 0), Visibility = Visibility.Collapsed, Foreground = new SolidColorBrush(Logo.Violet), Background = B("#1A2440"), BorderThickness = new Thickness(0) };
        readonly TextBlock status = new TextBlock { FontSize = 12.5, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        TextBox folder;
        CheckBox desktop, run;
        string dir;
        bool busy;
        public int ExitCode = 1;

        static SolidColorBrush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }

        public SetupWindow(bool uninstall, string dir)
        {
            this.uninstall = uninstall;
            this.dir = dir;
            Title = Setup.Name + (uninstall ? " Uninstall" : " Setup");
            Width = 560;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Bg;
            Foreground = Text;
            FontFamily = new FontFamily("Segoe UI");
            UseLayoutRounding = true;
            Resources.MergedDictionaries.Add(Styles());
            SourceInitialized += (s, e) => Setup.DarkTitleBar(this);
            Closing += (s, e) => { if (busy) e.Cancel = true; };

            var root = new StackPanel { Margin = new Thickness(30, 26, 30, 24) };
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.Children.Add(Logo.Element(56));
            var ht = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            ht.Children.Add(new TextBlock { Text = Setup.Name, FontSize = 24, FontWeight = FontWeights.SemiBold });
            string installed = Setup.InstalledVersion();
            ht.Children.Add(new TextBlock
            {
                Text = "Version " + Setup.Version + (installed != null && !uninstall ? "  ·  installed now: " + installed : "") + "  ·  Check a used PC before you buy it",
                FontSize = 12.5, Foreground = Muted, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap
            });
            Grid.SetColumn(ht, 1);
            head.Children.Add(ht);
            root.Children.Add(head);
            body.Margin = new Thickness(0, 24, 0, 0);
            root.Children.Add(body);
            root.Children.Add(bar);
            root.Children.Add(status);
            root.Children.Add(buttons);
            Content = root;

            if (uninstall) ShowUninstall(); else ShowInstall(installed);
        }

        void ShowInstall(string installed)
        {
            body.Children.Add(new TextBlock { Text = "Install folder", FontSize = 12, Foreground = Muted, Margin = new Thickness(0, 0, 0, 6) });
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            folder = new TextBox { Text = Setup.FixDir(dir) };
            row.Children.Add(folder);
            var change = Btn("Change…", false);
            change.Margin = new Thickness(8, 0, 0, 0);
            change.Click += (s, e) => PickFolder();
            Grid.SetColumn(change, 1);
            row.Children.Add(change);
            body.Children.Add(row);
            desktop = new CheckBox { Content = "Add a shortcut to the desktop", IsChecked = true, Margin = new Thickness(0, 16, 0, 0) };
            run = new CheckBox { Content = "Open " + Setup.Name + " when setup finishes", IsChecked = true, Margin = new Thickness(0, 8, 0, 0) };
            body.Children.Add(desktop);
            body.Children.Add(run);
            body.Children.Add(Note(Setup.Name + " asks for administrator rights each time it opens: it needs them to read the disk's health and to scan the disk."));

            var cancel = Btn("Cancel", false);
            cancel.IsCancel = true;
            cancel.Click += (s, e) => Close();
            string verb = installed == null ? "Install" : installed == Setup.Version ? "Reinstall" : "Update";
            var go = Btn(verb, true);
            go.IsDefault = true;
            go.Click += async (s, e) => await DoInstall();
            buttons.Children.Add(cancel);
            buttons.Children.Add(go);
            Loaded += (s, e) => go.Focus();
        }

        void ShowUninstall()
        {
            body.Children.Add(new TextBlock { Text = "Remove " + Setup.Name + " from this PC?", FontSize = 16, FontWeight = FontWeights.SemiBold });
            body.Children.Add(new TextBlock
            {
                Text = "This removes the app" + (dir != "" ? " from " + dir : "") + ", its shortcuts and its entry in Settings › Apps. Reports you saved stay where you saved them.",
                FontSize = 13, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0)
            });
            var cancel = Btn("Cancel", false);
            cancel.IsCancel = true;
            cancel.Click += (s, e) => { ExitCode = 1; Close(); };
            var go = Btn("Uninstall", true);
            go.Click += async (s, e) => await DoUninstall();
            buttons.Children.Add(cancel);
            buttons.Children.Add(go);
            Loaded += (s, e) => cancel.Focus();
        }

        void PickFolder()
        {
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = "Choose where to install " + Setup.Name + ". A \"" + Setup.Name + "\" folder is made inside it.", ShowNewFolderButton = true })
            {
                try { var cur = Path.GetDirectoryName(Setup.FixDir(folder.Text)); if (Directory.Exists(cur)) dlg.SelectedPath = cur; } catch { }
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK) folder.Text = Setup.FixDir(dlg.SelectedPath);
            }
        }

        async Task DoInstall()
        {
            string target;
            try { target = Setup.FixDir(folder.Text); }
            catch { ShowError("That folder name isn't valid."); return; }
            bool addDesktop = desktop.IsChecked == true, open = run.IsChecked == true;
            if (!CloseFirst(target)) return;
            bool ok = await Work(p => Setup.Install(target, addDesktop, p));
            if (!ok) return;
            ExitCode = 0;
            Done("✓  " + Setup.Name + " is installed", "You'll find it in the Start menu" + (addDesktop ? " and on the desktop" : "") + ".", "Finish", () =>
            {
                if (open) Setup.Launch(Path.Combine(target, Setup.ExeName));
                Close();
            });
        }

        // PC Verdict is open: closing it loses the results of the test in progress, so ask first
        bool CloseFirst(string folder)
        {
            if (folder == "" || !Setup.AppRunning(folder)) return true;
            return MessageBox.Show(this, Setup.Name + " is open. It will be closed first: results you haven't saved in a report are lost.\n\nContinue?",
                                   Title, MessageBoxButton.OKCancel, MessageBoxImage.Warning) == MessageBoxResult.OK;
        }

        async Task DoUninstall()
        {
            if (!CloseFirst(dir)) return;
            bool ok = await Work(p => Setup.Uninstall(dir, p));
            ExitCode = ok ? 0 : 1;
            if (ok) Done("✓  " + Setup.Name + " was removed", "Thanks for using it.", "Close", Close);
            else Done("Almost done", "Some files couldn't be deleted (they may be in use). Restart the PC and delete the folder " + dir + " if it's still there.", "Close", Close);
        }

        // runs a step off the UI thread with the progress bar; false (and the error shown) if it failed
        async Task<bool> Work(Func<Action<double, string>, bool> step)
        {
            busy = true;
            foreach (UIElement b in buttons.Children) b.IsEnabled = false;
            body.IsEnabled = false;
            bar.Visibility = Visibility.Visible;
            status.Visibility = Visibility.Visible;
            status.Foreground = Muted;
            var ui = Dispatcher;
            Action<double, string> progress = (v, t) => ui.BeginInvoke(new Action(() => { bar.Value = v; status.Text = t; }));
            try
            {
                bool ok = await Task.Run(() =>
                {
                    bool r = step(progress);
                    Thread.Sleep(400); // long enough to see the bar fill
                    return r;
                });
                return ok;
            }
            catch (UnauthorizedAccessException) { ShowError("Windows didn't allow the change. Run the setup again and choose Yes when Windows asks for permission."); return false; }
            catch (Exception ex) { ShowError(ex.Message); return false; }
            finally
            {
                busy = false;
                foreach (UIElement b in buttons.Children) b.IsEnabled = true;
                body.IsEnabled = true;
            }
        }

        void ShowError(string text)
        {
            bar.Visibility = Visibility.Collapsed;
            status.Visibility = Visibility.Visible;
            status.Foreground = Bad;
            status.Text = text;
        }

        void Done(string title, string text, string button, Action click)
        {
            body.Children.Clear();
            bar.Visibility = Visibility.Collapsed;
            status.Visibility = Visibility.Collapsed;
            body.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = title.StartsWith("✓") ? Good : Text });
            body.Children.Add(new TextBlock { Text = text, FontSize = 13, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
            buttons.Children.Clear();
            var b = Btn(button, true);
            b.IsDefault = true;
            b.Click += (s, e) => click();
            buttons.Children.Add(b);
            b.Focus();
        }

        Border Note(string text)
        {
            return new Border
            {
                Background = Card, BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 11, 14, 11), Margin = new Thickness(0, 18, 0, 0),
                Child = new TextBlock { Text = text, FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap }
            };
        }

        Button Btn(string text, bool primary)
        {
            var b = new Button { Content = text, Style = (Style)FindResource(primary ? "Primary" : "Btn"), MinWidth = 96 };
            if (buttons.Children.Count > 0 || primary) b.Margin = new Thickness(8, 0, 0, 0);
            return b;
        }

        static ResourceDictionary Styles()
        {
            const string xaml =
@"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style x:Key='Btn' TargetType='Button'>
    <Setter Property='Foreground' Value='#E6E9F2'/>
    <Setter Property='Background' Value='#1A2440'/>
    <Setter Property='BorderBrush' Value='#2C3858'/>
    <Setter Property='Padding' Value='18,8'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Grid x:Name='g'>
            <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1.5' CornerRadius='9'/>
            <Border x:Name='h' Background='White' Opacity='0' CornerRadius='9'/>
            <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='h' Property='Opacity' Value='0.07'/></Trigger>
            <Trigger Property='IsPressed' Value='True'><Setter TargetName='h' Property='Opacity' Value='0.14'/></Trigger>
            <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#C4B5FD'/></Trigger>
            <Trigger Property='IsEnabled' Value='False'><Setter TargetName='g' Property='Opacity' Value='0.45'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key='Primary' TargetType='Button' BasedOn='{StaticResource Btn}'>
    <Setter Property='Background' Value='#7C3AED'/>
    <Setter Property='BorderBrush' Value='#7C3AED'/>
    <Setter Property='Foreground' Value='White'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
  </Style>
  <Style TargetType='CheckBox'>
    <Setter Property='Foreground' Value='#E6E9F2'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='Cursor' Value='Hand'/>
  </Style>
  <Style TargetType='TextBox'>
    <Setter Property='Foreground' Value='#E6E9F2'/>
    <Setter Property='Background' Value='#131B2F'/>
    <Setter Property='BorderBrush' Value='#2C3858'/>
    <Setter Property='CaretBrush' Value='White'/>
    <Setter Property='Padding' Value='8,7'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='VerticalContentAlignment' Value='Center'/>
  </Style>
</ResourceDictionary>";
            return (ResourceDictionary)XamlReader.Parse(xaml);
        }
    }
}
