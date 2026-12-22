// Storage page: drive health with a clear Good / Caution / Bad verdict, a quick surface scan and a speed test.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;

namespace PCVerdict
{
    class DiskReport
    {
        public int Number;
        public string Model = "", Serial = "", Firmware = "", Kind = "", Bus = "";
        public double SizeBytes;
        public int HealthStatus = -1;
        public List<string> OpStatus = new List<string>();
        public bool PredictFailure, SmartKnown, Counters;
        public double Temp = -1, TempMax = -1, Wear = -1, PowerOnHours = -1, ReadErrUnc = -1, WriteErrUnc = -1, ReadErrCorr = -1, StartStop = -1;
        // from the drive's own health record (DiskSmart)
        public string SmartSource = "";
        public int CriticalWarning = -1;
        public double AvailSpare = -1, SpareThreshold = -1, DataReadTB = -1, DataWrittenTB = -1, PowerCycles = -1, UnsafeShutdowns = -1,
                      MediaErrors = -1, ErrorLogEntries = -1, TempWarn = -1, TempCrit = -1, WarnTempMinutes = -1, CritTempMinutes = -1,
                      Reallocated = -1, Pending = -1, Uncorrectable = -1, CrcErrors = -1;
        public List<SmartAttr> Attributes;
        public bool IsNvme { get { return Bus.Contains("NVMe") || Kind.Contains("NVMe"); } }
        public TestStatus Verdict;
        public string VerdictWord = "";
        public List<string> Reasons = new List<string>();
        public bool IsSsd { get { return Kind.Contains("SSD") || Kind.Contains("NVMe"); } }
        // plugged in by USB: not part of the PC, so it doesn't count in the Full Test result
        public bool External { get { return Bus == "USB" || Kind.StartsWith("USB"); } }
        public string Title { get { return "Disk " + Number + " · " + Model; } }
    }

    static class DiskHealth
    {
        const string Ns = @"root\Microsoft\Windows\Storage";

        static double NN(ManagementBaseObject o, string p)
        {
            try
            {
                var v = o[p];
                if (v == null) return -1;
                return Convert.ToDouble(v);
            }
            catch { return -1; }
        }

        static string BusName(int b)
        {
            switch (b)
            {
                case 1: return "SCSI";
                case 3: return "ATA";
                case 7: return "USB";
                case 8: return "RAID";
                case 10: return "SAS";
                case 11: return "SATA";
                case 12: return "SD card";
                case 17: return "NVMe (PCIe)";
                default: return "";
            }
        }

        static string OpName(int v)
        {
            switch (v)
            {
                case 2: return "OK";
                case 3: return "Degraded";
                case 4: return "Stressed";
                case 5: return "Predictive failure";
                case 6: return "Error";
                case 7: return "Non-recoverable error";
                case 10: return "Stopped";
                case 12: return "No contact";
                case 13: return "Lost communication";
                case 0xD00D: return "Transient error";
                case 0xD00E: return "Failed media";
                case 0xD011: return "Not usable";
                default: return "";
            }
        }

        public static List<DiskReport> Read()
        {
            var list = new List<DiskReport>();
            var phys = SysInfo.Query("MSFT_PhysicalDisk", Ns);
            var counters = SysInfo.Query("MSFT_StorageReliabilityCounter", Ns);
            var predict = SysInfo.Query("MSStorageDriver_FailurePredictStatus", @"root\WMI");
            var ataData = SysInfo.Query("MSStorageDriver_ATAPISmartData", @"root\WMI");
            var ataThresholds = SysInfo.Query("MSStorageDriver_FailurePredictThresholds", @"root\WMI");
            foreach (var d in SysInfo.Query("Win32_DiskDrive"))
            {
                var r = new DiskReport();
                r.Number = (int)SysInfo.N(d, "Index");
                r.Model = System.Text.RegularExpressions.Regex.Replace(SysInfo.S(d, "Model"), @"\s+", " ");
                r.SizeBytes = SysInfo.N(d, "Size");
                r.Firmware = SysInfo.S(d, "FirmwareRevision");
                r.Serial = SysInfo.S(d, "SerialNumber").Trim().TrimEnd('.');
                // some drives report a placeholder such as FFFF_FFFF_FFFF_FFFF or 0000_0000
                if (r.Serial.Trim('F', 'f', '0', '_', ' ', '.', '-') == "") r.Serial = "";
                if (SysInfo.S(d, "Status").Equals("Pred Fail", StringComparison.OrdinalIgnoreCase)) { r.PredictFailure = true; r.SmartKnown = true; }
                var pnp = SysInfo.S(d, "PNPDeviceID");
                var num = r.Number.ToString();
                var pd = phys.FirstOrDefault(p => SysInfo.S(p, "DeviceId") == num);
                if (pd != null)
                {
                    r.Kind = SysInfo.DiskKind((int)SysInfo.N(pd, "MediaType"), (int)SysInfo.N(pd, "BusType"));
                    r.Bus = BusName((int)SysInfo.N(pd, "BusType"));
                    r.HealthStatus = (int)SysInfo.N(pd, "HealthStatus");
                    if (SysInfo.N(pd, "Size") > 0) r.SizeBytes = SysInfo.N(pd, "Size");
                    try
                    {
                        var ops = pd["OperationalStatus"] as ushort[];
                        if (ops != null) foreach (var o in ops) { var n = OpName(o); if (n != "" && !r.OpStatus.Contains(n)) r.OpStatus.Add(n); }
                    }
                    catch { }
                    var c = counters.FirstOrDefault(o => SysInfo.S(o, "DeviceId") == num);
                    if (c != null)
                    {
                        r.Counters = true;
                        r.Temp = NN(c, "Temperature");
                        r.TempMax = NN(c, "TemperatureMax");
                        r.Wear = NN(c, "Wear");
                        r.PowerOnHours = NN(c, "PowerOnHours");
                        r.ReadErrUnc = NN(c, "ReadErrorsUncorrected");
                        r.WriteErrUnc = NN(c, "WriteErrorsUncorrected");
                        r.ReadErrCorr = NN(c, "ReadErrorsCorrected");
                        r.StartStop = NN(c, "StartStopCycleCount");
                        if (r.Temp == 0) r.Temp = -1;
                    }
                }
                foreach (var p in predict)
                {
                    if (pnp == "" || !SysInfo.S(p, "InstanceName").StartsWith(pnp, StringComparison.OrdinalIgnoreCase)) continue;
                    r.SmartKnown = true;
                    if (SysInfo.S(p, "PredictFailure") == "True") r.PredictFailure = true;
                }
                if (r.Kind == "") r.Kind = SysInfo.S(d, "InterfaceType") == "USB" ? "USB drive" : "Disk";
                // the drive's own health record has the most detail: temperature, wear, hours, errors
                if (r.IsNvme) DiskSmart.ReadNvme(r);
                else DiskSmart.ReadAta(r, pnp, ataData, ataThresholds);
                Judge(r);
                list.Add(r);
            }
            return list.OrderBy(x => x.Number).ToList();
        }

        public static void Judge(DiskReport r)
        {
            var bad = new List<string>();
            var caution = new List<string>();
            if (r.HealthStatus == 2) bad.Add("Windows reports the drive as UNHEALTHY");
            if (r.HealthStatus == 1) caution.Add("Windows reports a health warning");
            if (r.PredictFailure) bad.Add("The drive's own self-test (SMART) predicts it will fail");
            foreach (var o in r.OpStatus)
                if (o != "OK") (o == "Predictive failure" || o == "Failed media" || o == "Non-recoverable error" ? bad : caution).Add("Drive status: " + o);
            if (r.Wear >= 90) bad.Add("Nearly worn out (" + r.Wear.ToString("0") + "% of its rated life used)");
            else if (r.Wear >= 70) caution.Add("Heavily used (" + r.Wear.ToString("0") + "% of its rated life used)");
            double errs = Math.Max(0, r.ReadErrUnc) + Math.Max(0, r.WriteErrUnc);
            if (errs > 10) bad.Add(errs.ToString("N0") + " uncorrectable read/write errors");
            else if (errs > 0) caution.Add(errs.ToString("N0") + " uncorrectable read/write errors");

            // NVMe health log
            if (r.CriticalWarning > 0)
            {
                int w = r.CriticalWarning;
                if ((w & 1) != 0) bad.Add("The drive's spare space is below the safe level");
                if ((w & 2) != 0) caution.Add("The drive reports its temperature is outside the safe range");
                if ((w & 4) != 0) bad.Add("The drive reports its reliability is degraded");
                if ((w & 8) != 0) bad.Add("The drive has switched itself to read-only mode");
                if ((w & 16) != 0) bad.Add("The drive's backup memory has failed");
            }
            if (r.AvailSpare >= 0 && r.SpareThreshold > 0 && (r.CriticalWarning & 1) == 0)
            {
                if (r.AvailSpare <= r.SpareThreshold) bad.Add("Spare space used up (" + r.AvailSpare.ToString("0") + "%, minimum " + r.SpareThreshold.ToString("0") + "%)");
                else if (r.AvailSpare <= r.SpareThreshold + 10) caution.Add("Spare space getting low (" + r.AvailSpare.ToString("0") + "%)");
            }
            if (r.MediaErrors > 0) (r.MediaErrors >= 10 ? bad : caution).Add(r.MediaErrors.ToString("N0") + " data errors the drive couldn't repair");
            // SATA SMART
            if (r.Reallocated > 0) (r.Reallocated >= 100 ? bad : caution).Add(r.Reallocated.ToString("N0") + " bad sectors already replaced (reallocated)");
            if (r.Pending > 0) (r.Pending >= 10 ? bad : caution).Add(r.Pending.ToString("N0") + " unstable sectors waiting to be replaced");
            if (r.Uncorrectable > 0) bad.Add(r.Uncorrectable.ToString("N0") + " sectors that can't be read");
            if (r.Attributes != null)
                foreach (var a in r.Attributes.Where(a => a.Failing))
                    bad.Add("SMART value \"" + a.Name + "\" is at its failure limit");

            double hot = r.TempWarn > 0 ? r.TempWarn : r.IsSsd ? 75 : 55;
            if (r.Temp >= hot) caution.Add("Running hot (" + r.Temp.ToString("0") + " °C, warning level " + hot.ToString("0") + " °C)");
            if (r.CritTempMinutes > 0) caution.Add("Has overheated before (" + r.CritTempMinutes.ToString("N0") + " min above its critical temperature)");
            if (!r.IsSsd && r.PowerOnHours > 40000) caution.Add("Old hard disk (" + r.PowerOnHours.ToString("N0") + " hours of use)");

            r.Reasons.Clear();
            if (bad.Count > 0) { r.Verdict = TestStatus.Fail; r.VerdictWord = "Bad"; r.Reasons.AddRange(bad); r.Reasons.AddRange(caution); }
            else if (caution.Count > 0) { r.Verdict = TestStatus.Warn; r.VerdictWord = "Caution"; r.Reasons.AddRange(caution); }
            else if (r.HealthStatus == 0 || r.Counters || r.SmartKnown)
            {
                r.Verdict = TestStatus.Pass;
                r.VerdictWord = "Good";
                r.Reasons.Add("No health warnings, errors or wear problems");
                if (r.Wear >= 0) r.Reasons.Add(r.Wear.ToString("0") + "% of rated life used");
                if (r.AvailSpare >= 0) r.Reasons.Add("Spare space " + r.AvailSpare.ToString("0") + "%");
                if (r.MediaErrors == 0 || r.Uncorrectable == 0) r.Reasons.Add("0 unreadable data errors");
            }
            else { r.Verdict = TestStatus.Warn; r.VerdictWord = "Unknown"; r.Reasons.Add("Windows didn't report this drive's health"); }
        }

        public static string Summary(DiskReport r)
        {
            var parts = new List<string>();
            if (r.HealthStatus == 0) parts.Add("Windows: healthy");
            if (r.Wear >= 0) parts.Add(r.Wear.ToString("0") + "% worn");
            if (r.AvailSpare >= 0) parts.Add("spare " + r.AvailSpare.ToString("0") + "%");
            if (r.Temp > 0) parts.Add(r.Temp.ToString("0") + " °C");
            if (r.DataWrittenTB >= 0) parts.Add(r.DataWrittenTB.ToString(r.DataWrittenTB < 10 ? "0.0" : "N0") + " TB written");
            if (r.PowerOnHours >= 0) parts.Add(r.PowerOnHours.ToString("N0") + " h powered on");
            if (r.MediaErrors >= 0) parts.Add(r.MediaErrors.ToString("N0") + " media errors");
            else if (r.Reallocated >= 0 || r.Pending >= 0 || r.Uncorrectable >= 0)
                parts.Add("reallocated " + Math.Max(0, r.Reallocated).ToString("N0") + ", pending " + Math.Max(0, r.Pending).ToString("N0") + ", uncorrectable " + Math.Max(0, r.Uncorrectable).ToString("N0"));
            else if (r.ReadErrUnc >= 0 || r.WriteErrUnc >= 0) parts.Add((Math.Max(0, r.ReadErrUnc) + Math.Max(0, r.WriteErrUnc)).ToString("N0") + " errors");
            var s = r.Model + " (" + SysInfo.DiskSize(r.SizeBytes) + " " + r.Kind + "): " + r.VerdictWord.ToUpperInvariant();
            if (r.Verdict != TestStatus.Pass) s += " - " + string.Join("; ", r.Reasons);
            if (parts.Count > 0) s += " (" + string.Join(", ", parts) + ")";
            return s;
        }

        // Which physical disk holds drive C:.
        public static int SystemDisk()
        {
            try
            {
                var letter = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\');
                using (var s = new ManagementObjectSearcher("ASSOCIATORS OF {Win32_LogicalDisk.DeviceID='" + letter + "'} WHERE AssocClass=Win32_LogicalDiskToPartition"))
                    foreach (ManagementObject p in s.Get()) return (int)SysInfo.N(p, "DiskIndex");
            }
            catch { }
            return 0;
        }
    }

    // Reads 1 MB samples spread over the whole disk (read only, nothing is written).
    static class SurfaceScan
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadFile(SafeFileHandle h, IntPtr buf, int n, out int done, IntPtr ovl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFilePointerEx(SafeFileHandle h, long dist, out long pos, uint method);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, IntPtr inBuf, int inSize, out long outBuf, int outSize, out int returned, IntPtr ovl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr VirtualAlloc(IntPtr addr, UIntPtr size, uint type, uint protect);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool VirtualFree(IntPtr addr, UIntPtr size, uint type);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileSizeEx(SafeFileHandle h, out long size);

        public class Result
        {
            public int Done, Errors, Slow;
            public double AvgMs, MaxMs, Seconds, GB;
            public string Error;
            public bool Cancelled;
        }

        public const int Block = 1 << 20;

        // map[i]: 0 = not read yet, > 0 = time in ms, -1 = read error.
        // path: \\.\PhysicalDriveN (or, for testing, a file)
        public static Result Run(string path, double slowMs, double[] map, Action<int> progress, Func<bool> cancel)
        {
            var res = new Result();
            using (var h = CreateFile(path, 0x80000000, 3, IntPtr.Zero, 3, 0x20000000, IntPtr.Zero))
            {
                if (h.IsInvalid)
                {
                    int e = Marshal.GetLastWin32Error();
                    res.Error = e == 5 ? "Needs administrator rights to read the disk." : "Can't open the disk (error " + e + ").";
                    return res;
                }
                long size;
                int ret;
                if (!DeviceIoControl(h, 0x0007405C, IntPtr.Zero, 0, out size, 8, out ret, IntPtr.Zero) && !GetFileSizeEx(h, out size))
                {
                    res.Error = "Can't read the disk size.";
                    return res;
                }
                if (size < Block * 4L) { res.Error = "The disk is too small to scan."; return res; }
                IntPtr buf = VirtualAlloc(IntPtr.Zero, (UIntPtr)Block, 0x3000, 0x04);
                if (buf == IntPtr.Zero) { res.Error = "Out of memory"; return res; }
                try
                {
                    int n = map.Length;
                    long slot = size / n;
                    var rnd = new Random(7);
                    var total = Stopwatch.StartNew();
                    var sw = new Stopwatch();
                    double sum = 0;
                    int timed = 0;
                    for (int i = 0; i < n; i++)
                    {
                        if (cancel()) { res.Cancelled = true; break; }
                        long off = i * slot + (long)(rnd.NextDouble() * Math.Max(0, slot - Block));
                        off = off / 4096 * 4096;
                        if (off + Block > size) off = (size - Block) / 4096 * 4096;
                        long pos;
                        bool ok = false;
                        int err = 0;
                        double ms = 0;
                        for (int attempt = 0; attempt < 2 && !ok; attempt++)
                        {
                            SetFilePointerEx(h, off, out pos, 0);
                            int got;
                            sw.Restart();
                            ok = ReadFile(h, buf, Block, out got, IntPtr.Zero);
                            ms = sw.Elapsed.TotalMilliseconds;
                            if (!ok) err = Marshal.GetLastWin32Error();
                        }
                        if (!ok && err == 87) { res.Error = "The scan couldn't read this disk (error 87)."; break; }
                        res.Done++;
                        if (!ok) { res.Errors++; map[i] = -1; }
                        else
                        {
                            map[i] = Math.Max(0.01, ms);
                            if (i > 0) // the first read also wakes the disk up: leave it out of the timing
                            {
                                sum += ms;
                                timed++;
                                res.MaxMs = Math.Max(res.MaxMs, ms);
                                if (ms > slowMs) res.Slow++;
                            }
                        }
                        if (i % 16 == 0) progress(i);
                    }
                    res.Seconds = total.Elapsed.TotalSeconds;
                    res.AvgMs = timed > 0 ? sum / timed : 0;
                    res.GB = res.Done * (double)Block / 1e9;
                }
                finally { VirtualFree(buf, UIntPtr.Zero, 0x8000); }
            }
            return res;
        }
    }

    // Deep scan: reads every byte of the disk from start to end (read only, nothing is written), times each
    // 4 MB piece, and re-reads any piece that fails in 64 KB steps to find exactly where the bad spots are.
    static class DeepScan
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadFile(SafeFileHandle h, IntPtr buf, int n, out int done, IntPtr ovl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFilePointerEx(SafeFileHandle h, long dist, out long pos, uint method);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, IntPtr inBuf, int inSize, out long outBuf, int outSize, out int returned, IntPtr ovl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, IntPtr inBuf, int inSize, byte[] outBuf, int outSize, out int returned, IntPtr ovl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileSizeEx(SafeFileHandle h, out long size);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr VirtualAlloc(IntPtr addr, UIntPtr size, uint type, uint protect);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool VirtualFree(IntPtr addr, UIntPtr size, uint type);
        [DllImport("kernel32.dll")]
        static extern uint SetThreadExecutionState(uint flags);

        public const int Chunk = 4 << 20;   // 4 MB per read
        const int Piece = 64 << 10;         // failed chunks are re-read in 64 KB pieces
        const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 0x00000001;

        public class Result
        {
            // Size and Done (bytes) are updated while the scan runs, for the progress display.
            public long Size, Done;
            public int BadSpots, Slow, FailedChunks;
            public double Seconds, MaxMs;
            public string Error;
            public bool Cancelled;
            public readonly List<long> BadOffsets = new List<long>();
        }

        // cells: one per pixel of the map, 0 = not read, 1 = fine, 2 = slow, 3 = unreadable.
        // speed: average MB/s per cell, for the speed graph.
        public static void Run(string path, double slowMs, int[] cells, double[] speed, Result res, Func<bool> cancel)
        {
            using (var h = CreateFile(path, 0x80000000, 3, IntPtr.Zero, 3, 0x20000000 /* no buffering */, IntPtr.Zero))
            {
                if (h.IsInvalid)
                {
                    int e = Marshal.GetLastWin32Error();
                    res.Error = e == 5 ? "Needs administrator rights to read the disk." : "Can't open the disk (error " + e + ").";
                    return;
                }
                long size;
                int ret;
                if (!DeviceIoControl(h, 0x0007405C, IntPtr.Zero, 0, out size, 8, out ret, IntPtr.Zero) && !GetFileSizeEx(h, out size))
                {
                    res.Error = "Can't read the disk size.";
                    return;
                }
                res.Size = size;
                int sector = SectorSize(h);
                IntPtr buf = VirtualAlloc(IntPtr.Zero, (UIntPtr)Chunk, 0x3000, 0x04);
                if (buf == IntPtr.Zero) { res.Error = "Out of memory"; return; }
                int n = cells.Length;
                var cellBytes = new double[n];
                var cellMs = new double[n];
                SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED); // don't let the PC sleep during a long scan
                var total = Stopwatch.StartNew();
                var sw = new Stopwatch();
                try
                {
                    long off = 0;
                    while (off < size)
                    {
                        if (cancel()) { res.Cancelled = true; break; }
                        int len = (int)Math.Min(Chunk, size - off) / sector * sector;
                        if (len <= 0) break;
                        long pos;
                        int got;
                        SetFilePointerEx(h, off, out pos, 0);
                        sw.Restart();
                        bool ok = ReadFile(h, buf, len, out got, IntPtr.Zero);
                        double ms = sw.Elapsed.TotalMilliseconds;
                        int state;
                        if (ok)
                        {
                            if (got <= 0) break; // end of a file (test use)
                            state = ms > slowMs ? 2 : 1;
                            if (state == 2) res.Slow++;
                            if (ms > res.MaxMs) res.MaxMs = ms;
                        }
                        else
                        {
                            int err = Marshal.GetLastWin32Error();
                            if (off == 0 && err == 87) { res.Error = "This disk can't be read this way (error 87)."; break; }
                            if (err == 1167 || err == 6 || err == 2) { res.Error = "The disk stopped responding or was disconnected during the scan (error " + err + ")."; break; }
                            // find the bad spots inside this 4 MB piece (detailed for the first 200 failures only, so a dying disk doesn't take forever)
                            int bad = 0;
                            if (res.FailedChunks < 200)
                            {
                                for (int p = 0; p < len && !cancel(); p += Piece)
                                {
                                    int plen = Math.Min(Piece, len - p);
                                    SetFilePointerEx(h, off + p, out pos, 0);
                                    if (!ReadFile(h, buf, plen, out got, IntPtr.Zero))
                                    {
                                        bad++;
                                        if (res.BadOffsets.Count < 100) res.BadOffsets.Add(off + p);
                                    }
                                }
                            }
                            else bad = len / Piece;
                            res.FailedChunks++;
                            if (bad == 0) { state = 2; res.Slow++; } // it read fine the second time: a weak spot
                            else { state = 3; res.BadSpots += bad; }
                            ms = 0;
                        }
                        int c1 = (int)(off * n / size), c2 = (int)((off + len - 1) * n / size);
                        for (int c = c1; c <= c2 && c < n; c++)
                        {
                            if (state > cells[c]) cells[c] = state;
                            if (ms > 0)
                            {
                                cellBytes[c] += len / (double)(c2 - c1 + 1);
                                cellMs[c] += ms / (c2 - c1 + 1);
                                speed[c] = cellBytes[c] / 1e6 / (cellMs[c] / 1000);
                            }
                        }
                        off += len;
                        res.Done = off;
                    }
                }
                finally
                {
                    res.Seconds = total.Elapsed.TotalSeconds;
                    VirtualFree(buf, UIntPtr.Zero, 0x8000);
                    SetThreadExecutionState(ES_CONTINUOUS);
                }
            }
        }

        // Bytes per sector (512 or 4096); reads must be whole sectors.
        static int SectorSize(SafeFileHandle h)
        {
            var g = new byte[24];
            int ret;
            if (DeviceIoControl(h, 0x00070000 /* IOCTL_DISK_GET_DRIVE_GEOMETRY */, IntPtr.Zero, 0, g, g.Length, out ret, IntPtr.Zero))
            {
                int bps = BitConverter.ToInt32(g, 20);
                if (bps == 512 || bps == 1024 || bps == 2048 || bps == 4096) return bps;
            }
            return 4096;
        }
    }

    static class DiskBench
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool WriteFile(SafeFileHandle h, IntPtr buf, int n, out int done, IntPtr ovl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadFile(SafeFileHandle h, IntPtr buf, int n, out int done, IntPtr ovl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFilePointerEx(SafeFileHandle h, long dist, out long pos, uint method);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool FlushFileBuffers(SafeFileHandle h);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr VirtualAlloc(IntPtr addr, UIntPtr size, uint type, uint protect);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool VirtualFree(IntPtr addr, UIntPtr size, uint type);

        const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000;
        const uint CREATE_ALWAYS = 2, OPEN_EXISTING = 3;
        const uint NO_BUFFERING = 0x20000000, WRITE_THROUGH = 0x80000000;
        const int Block = 4 * 1024 * 1024;

        public class Result { public double WriteMBs, ReadMBs, Iops4K; public string Error; }

        // Uncached (NO_BUFFERING) sequential write/read plus random 4K reads, so RAM caching doesn't inflate the numbers.
        public static Result Run(string folder, int sizeMB, Action<string> progress, Func<bool> cancelled)
        {
            var res = new Result();
            // a test cut short (app closed by force, power cut) leaves its file behind: clear those first
            try { foreach (var old in Directory.GetFiles(folder, "pcinfo-speedtest-*.tmp")) try { File.Delete(old); } catch { } }
            catch { }
            var path = Path.Combine(folder, "pcinfo-speedtest-" + Guid.NewGuid().ToString("N") + ".tmp");
            IntPtr buf = VirtualAlloc(IntPtr.Zero, (UIntPtr)Block, 0x3000, 0x04);
            if (buf == IntPtr.Zero) { res.Error = "Out of memory"; return res; }
            try
            {
                var rnd = new Random();
                var bytes = new byte[Block];
                rnd.NextBytes(bytes);
                Marshal.Copy(bytes, 0, buf, Block);
                int blocks = sizeMB / 4;

                using (var h = CreateFile(path, GENERIC_WRITE, 0, IntPtr.Zero, CREATE_ALWAYS, NO_BUFFERING | WRITE_THROUGH, IntPtr.Zero))
                {
                    if (h.IsInvalid) { res.Error = "Can't create a test file in " + folder + " (error " + Marshal.GetLastWin32Error() + ")"; return res; }
                    var sw = Stopwatch.StartNew();
                    for (int i = 0; i < blocks; i++)
                    {
                        int done;
                        if (!WriteFile(h, buf, Block, out done, IntPtr.Zero)) { res.Error = "Write failed (error " + Marshal.GetLastWin32Error() + ")"; return res; }
                        if (cancelled()) { res.Error = "Cancelled"; return res; }
                        if (i % 8 == 0) progress("Writing… " + (i * 100 / blocks) + "%");
                    }
                    FlushFileBuffers(h);
                    res.WriteMBs = sizeMB / sw.Elapsed.TotalSeconds;
                }

                using (var h = CreateFile(path, GENERIC_READ, 0, IntPtr.Zero, OPEN_EXISTING, NO_BUFFERING, IntPtr.Zero))
                {
                    if (h.IsInvalid) { res.Error = "Can't read the test file"; return res; }
                    var sw = Stopwatch.StartNew();
                    for (int i = 0; i < blocks; i++)
                    {
                        int done;
                        if (!ReadFile(h, buf, Block, out done, IntPtr.Zero)) { res.Error = "Read failed (error " + Marshal.GetLastWin32Error() + ")"; return res; }
                        if (cancelled()) { res.Error = "Cancelled"; return res; }
                        if (i % 8 == 0) progress("Reading… " + (i * 100 / blocks) + "%");
                    }
                    res.ReadMBs = sizeMB / sw.Elapsed.TotalSeconds;

                    progress("Random 4K reads…");
                    long pages = (long)sizeMB * 1024 * 1024 / 4096;
                    int ops = 0;
                    var sw2 = Stopwatch.StartNew();
                    while (sw2.ElapsedMilliseconds < 3000)
                    {
                        long pos;
                        long off = (long)(rnd.NextDouble() * pages) * 4096;
                        SetFilePointerEx(h, off, out pos, 0);
                        int done;
                        if (!ReadFile(h, buf, 4096, out done, IntPtr.Zero)) break;
                        ops++;
                    }
                    res.Iops4K = ops / sw2.Elapsed.TotalSeconds;
                }
            }
            catch (Exception ex) { res.Error = ex.Message; }
            finally
            {
                VirtualFree(buf, UIntPtr.Zero, 0x8000);
                try { if (File.Exists(path)) File.Delete(path); } catch { }
            }
            return res;
        }
    }

    class StoragePage : Page
    {
        readonly StackPanel disksHost;
        readonly CardGrid volumes;
        List<DiskReport> disks;
        Task healthTask;

        // surface scan (quick) and deep scan (whole disk)
        Segmented scanDisk;
        readonly Segmented scanMode;
        readonly Button scanBtn;
        readonly TextBlock scanAbout, scanStatus, scanResult, speedScale;
        readonly Image scanImage, speedImage;
        readonly FrameworkElement speedGraph;
        WriteableBitmap scanBmp, speedBmp;
        double[] map;          // quick scan: ms per area (-1 = unreadable)
        int[] deepCells;       // deep scan: state per map pixel
        double[] deepSpeed;    // deep scan: MB/s per map pixel
        readonly List<int> scanDisks = new List<int>();
        volatile bool scanCancel;
        bool scanning;
        DispatcherTimer scanTimer;

        // speed test
        readonly Segmented speedDrive, speedSize;
        readonly List<string> drives = new List<string>();
        readonly Button speedBtn;
        readonly TextBlock speedStatus;
        readonly StackPanel speedBars;
        volatile bool speedCancel;
        bool speedRunning;

        public StoragePage() : base("storage", "Storage", "Is the drive good or bad? Health, wear and errors, a surface scan and real speed.")
        {
            var re = Action("Re-check health");
            re.Click += async (s, e) => await RunHealth();

            disksHost = new StackPanel();
            Body.Children.Add(disksHost);
            Body.Children.Add(Ui.Label("Drives and free space"));
            volumes = new CardGrid { MinColumnWidth = 300, MaxColumns = 4 };
            Body.Children.Add(volumes);
            Body.Children.Add(Ui.Label("Tests"));
            var tests = new CardGrid { MinColumnWidth = 460, MaxColumns = 2 };
            Body.Children.Add(tests);

            // scan card
            var s1 = new StackPanel();
            scanAbout = Ui.Muted("");
            s1.Children.Add(scanAbout);
            scanMode = new Segmented("Quick check  (under a minute)", "Deep scan  (whole disk)");
            scanMode.Selected = 0;
            scanMode.Changed += i => ShowScanMode();
            s1.Children.Add(scanMode);
            scanDisk = new Segmented();
            s1.Children.Add(scanDisk);
            scanBtn = Ui.Primary("▶  Start quick check");
            scanBtn.HorizontalAlignment = HorizontalAlignment.Left;
            scanBtn.Click += async (s, e) =>
            {
                if (scanning) { scanCancel = true; return; }
                int i = scanDisk.Selected;
                if (i < 0 || i >= scanDisks.Count) return;
                if (scanMode.Selected == 1) await RunDeepScan(scanDisks[i]);
                else await RunScan(scanDisks[i]);
            };
            s1.Children.Add(scanBtn);
            scanImage = new Image { Height = 30, Stretch = Stretch.Fill, Margin = new Thickness(0, 6, 0, 4) };
            RenderOptions.SetBitmapScalingMode(scanImage, BitmapScalingMode.NearestNeighbor);
            s1.Children.Add(new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = scanImage, Background = T.Card2 });
            var legend = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) };
            legend.Children.Add(Legend(T.Good, "fast"));
            legend.Children.Add(Legend(T.Warn, "slow"));
            legend.Children.Add(Legend(T.Bad, "unreadable"));
            legend.Children.Add(Legend(T.Card2, "not scanned"));
            s1.Children.Add(legend);
            // read speed across the disk (deep scan only)
            var graph = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 8) };
            graph.Children.Add(new TextBlock { Text = "Read speed from the start (left) to the end (right) of the disk", FontSize = 11, Foreground = T.Faint, Margin = new Thickness(0, 0, 0, 3) });
            speedImage = new Image { Height = 70, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(speedImage, BitmapScalingMode.NearestNeighbor);
            graph.Children.Add(new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = speedImage, Background = T.Card2 });
            speedScale = new TextBlock { FontSize = 11, Foreground = T.Faint, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap };
            graph.Children.Add(speedScale);
            speedGraph = graph;
            s1.Children.Add(graph);
            scanStatus = Ui.Muted("");
            s1.Children.Add(scanStatus);
            scanResult = Ui.Text("", 14, T.Text, FontWeights.SemiBold);
            s1.Children.Add(scanResult);
            ShowScanMode();
            tests.Children.Add(Ui.Card("Surface scan", s1, double.NaN, Icons.Pixels, Ui.B("#F472B6")));

            // speed card
            var s2 = new StackPanel();
            s2.Children.Add(Ui.Muted("Writes a test file, reads it back and does random reads, without Windows' cache. The file is deleted afterwards."));
            var sysDrive = Path.GetPathRoot(Environment.SystemDirectory);
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady || d.DriveType != DriveType.Fixed) continue;
                    drives.Add(d.Name);
                }
                catch { }
            }
            speedDrive = new Segmented(drives.Select(d => d.TrimEnd('\\')).ToArray());
            int si = drives.FindIndex(d => string.Equals(d, sysDrive, StringComparison.OrdinalIgnoreCase));
            speedDrive.Selected = si >= 0 ? si : 0;
            s2.Children.Add(speedDrive);
            speedSize = new Segmented("256 MB", "1 GB", "4 GB");
            speedSize.Selected = 1;
            s2.Children.Add(speedSize);
            speedBtn = Ui.Primary("▶  Test disk speed");
            speedBtn.HorizontalAlignment = HorizontalAlignment.Left;
            speedBtn.Click += async (s, e) =>
            {
                if (speedRunning) { speedCancel = true; return; }
                int mb = speedSize.Selected == 0 ? 256 : speedSize.Selected == 2 ? 4096 : 1024;
                int d = speedDrive.Selected;
                if (d >= 0 && d < drives.Count) await RunSpeed(drives[d], mb);
            };
            s2.Children.Add(speedBtn);
            speedStatus = Ui.Muted("");
            s2.Children.Add(speedStatus);
            speedBars = new StackPanel();
            s2.Children.Add(speedBars);
            s2.Children.Add(Ui.Muted("Typical: NVMe SSD 1,500–7,000 MB/s · SATA SSD 400–550 MB/s · hard disk 80–200 MB/s."));
            tests.Children.Add(Ui.Card("Speed test", s2, double.NaN, Icons.Speed, T.Accent2));
        }

        static UIElement Legend(Brush b, string text)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0) };
            sp.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(2), Background = b, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) });
            sp.Children.Add(new TextBlock { Text = text, FontSize = 11.5, Foreground = T.Muted });
            return sp;
        }

        public override void OnShown()
        {
            if (healthTask == null) healthTask = RunHealth();
        }

        public override void OnClosing()
        {
            scanCancel = true;
            speedCancel = true;
        }

        // The Full Test's Stop button.
        volatile bool autoStop;

        public void StopTests()
        {
            autoStop = true;
            if (scanning) scanCancel = true;
            if (speedRunning) speedCancel = true;
        }

        // ---------------------------------------------------------- health

        public async Task RunHealth()
        {
            disksHost.Children.Clear();
            disksHost.Children.Add(Ui.Card(null, Ui.Muted("Reading drive health…")));
            disks = await Task.Run(() => DiskHealth.Read());
            disksHost.Children.Clear();
            if (disks.Count == 0)
            {
                disksHost.Children.Add(Ui.Card(null, Ui.Muted("Windows didn't list any drives.")));
                Results.Set("storage", TestStatus.Warn, "Drive health not available");
                return;
            }
            foreach (var d in disks) disksHost.Children.Add(DiskCard(d));
            if (!App.IsAdmin)
                disksHost.Children.Add(new Border { Margin = new Thickness(8, 2, 8, 6), Child = Ui.Muted("The app isn't running as administrator, so some health details and the surface scans aren't available.") });

            // scan choices
            scanDisks.Clear();
            var labels = new List<string>();
            foreach (var d in disks) { scanDisks.Add(d.Number); labels.Add("Disk " + d.Number + " · " + Trim(d.Model, 22)); }
            var parent = (StackPanel)scanDisk.Parent;
            int idx = parent.Children.IndexOf(scanDisk);
            parent.Children.RemoveAt(idx);
            var seg = new Segmented(labels.ToArray());
            int sys = DiskHealth.SystemDisk();
            int pick = scanDisks.IndexOf(sys);
            seg.Selected = pick >= 0 ? pick : 0;
            seg.IsEnabled = !scanning;
            parent.Children.Insert(idx, seg);
            scanDisk = seg;

            FillVolumes();

            // only the PC's own drives count: a USB drive (maybe the one this app runs from) isn't part of the PC
            var counted = disks.Where(d => !d.External).ToList();
            if (counted.Count == 0) counted = disks;
            var worst = counted.Any(d => d.Verdict == TestStatus.Fail) ? TestStatus.Fail : counted.Any(d => d.Verdict == TestStatus.Warn) ? TestStatus.Warn : TestStatus.Pass;
            var detail = string.Join("; ", counted.Select(DiskHealth.Summary));
            if (!counted.Any(d => d.Counters || d.SmartSource != "") && !App.IsAdmin) detail += " (wear and temperature need administrator rights)";
            var usb = disks.Where(d => !counted.Contains(d)).Select(d => d.Model).ToList();
            if (usb.Count > 0) detail += " · not counted (USB): " + string.Join(", ", usb);
            Results.Set("storage", worst, detail);
        }

        static string Trim(string s, int n) { return s.Length > n ? s.Substring(0, n - 1) + "…" : s; }

        UIElement DiskCard(DiskReport d)
        {
            var color = Ui.StatusBrush(d.Verdict);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var v = new StackPanel();
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            head.Children.Add(Ui.IconTile(Icons.Storage, color, 44));
            var vt = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            vt.Children.Add(new TextBlock { Text = d.VerdictWord.ToUpperInvariant(), FontSize = 26, FontWeight = FontWeights.Bold, FontFamily = T.Display, Foreground = color });
            vt.Children.Add(new TextBlock { Text = "Disk " + d.Number + " · " + d.Kind, FontSize = 12, Foreground = T.Muted });
            head.Children.Add(vt);
            v.Children.Add(head);
            var reasons = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            foreach (var r in d.Reasons) reasons.Children.Add(new TextBlock { Text = "•  " + r, FontSize = 12.5, Foreground = d.Verdict == TestStatus.Pass ? T.Muted : color, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 3) });
            if (d.External)
                reasons.Children.Add(new TextBlock { Text = "Plugged in by USB: not part of this PC, so it doesn't count in the Full Test.", FontSize = 12, Foreground = T.Faint, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            v.Children.Add(reasons);
            var vb = new Border { Background = Ui.Alpha(color, 22), CornerRadius = new CornerRadius(12), Padding = new Thickness(18, 16, 18, 14), Margin = new Thickness(0, 0, 20, 0), Child = v };
            g.Children.Add(vb);

            var a = new List<KeyValuePair<string, string>>();
            a.Add(new KeyValuePair<string, string>("Model", d.Model));
            a.Add(new KeyValuePair<string, string>("Capacity", SysInfo.DiskSize(d.SizeBytes)));
            a.Add(new KeyValuePair<string, string>("Type", d.Kind + (d.Bus != "" && !d.Kind.Contains("NVMe") ? " · " + d.Bus : d.Bus.Contains("PCIe") ? " · PCIe" : "")));
            if (d.Firmware != "") a.Add(new KeyValuePair<string, string>("Firmware", d.Firmware));
            if (d.Serial != "") a.Add(new KeyValuePair<string, string>("Serial", d.Serial));
            a.Add(new KeyValuePair<string, string>("Windows status", d.HealthStatus == 0 ? "Healthy" : d.HealthStatus == 1 ? "Warning" : d.HealthStatus == 2 ? "Unhealthy" : "Unknown"));
            var col1 = Ui.KV(a, 120);
            Grid.SetColumn(col1, 1);
            g.Children.Add(col1);

            var b = new List<KeyValuePair<string, string>>();
            string needAdmin = App.IsAdmin ? "Not reported" : "Needs admin";
            string temp = d.Temp > 0 ? d.Temp.ToString("0") + " °C" : needAdmin;
            if (d.Temp > 0 && d.TempWarn > 0) temp += "  (warning at " + d.TempWarn.ToString("0") + " °C)";
            else if (d.Temp > 0 && d.TempMax > 0) temp += "  (limit " + d.TempMax.ToString("0") + " °C)";
            b.Add(new KeyValuePair<string, string>("Temperature", temp));
            b.Add(new KeyValuePair<string, string>("Life used", d.Wear >= 0 ? d.Wear.ToString("0") + "%  (" + Math.Max(0, 100 - d.Wear).ToString("0") + "% left)" : needAdmin));
            if (d.AvailSpare >= 0)
                b.Add(new KeyValuePair<string, string>("Spare space", d.AvailSpare.ToString("0") + "%" + (d.SpareThreshold > 0 ? "  (minimum " + d.SpareThreshold.ToString("0") + "%)" : "")));
            if (d.DataWrittenTB >= 0)
                b.Add(new KeyValuePair<string, string>("Data written", TB(d.DataWrittenTB) + (d.DataReadTB >= 0 ? "  ·  read " + TB(d.DataReadTB) : "")));
            b.Add(new KeyValuePair<string, string>("Power-on time", d.PowerOnHours < 0 ? needAdmin :
                d.PowerOnHours.ToString("N0") + " hours" + (d.IsNvme ? "  (sleep not counted)" : "  (" + (d.PowerOnHours / 24).ToString("N0") + " days)")));
            double cycles = d.PowerCycles >= 0 ? d.PowerCycles : d.StartStop;
            if (cycles > 0)
                b.Add(new KeyValuePair<string, string>("Power cycles", cycles.ToString("N0") + (d.UnsafeShutdowns >= 0 ? "  (" + d.UnsafeShutdowns.ToString("N0") + " sudden power cuts)" : "")));
            if (d.MediaErrors >= 0)
                b.Add(new KeyValuePair<string, string>("Data errors", d.MediaErrors.ToString("N0") + (d.MediaErrors == 0 ? "  (none)" : "  (could not be repaired)")));
            else if (d.Reallocated >= 0 || d.Pending >= 0 || d.Uncorrectable >= 0)
            {
                b.Add(new KeyValuePair<string, string>("Bad sectors", "replaced " + Count(d.Reallocated) + "  ·  pending " + Count(d.Pending) + "  ·  unreadable " + Count(d.Uncorrectable)));
                if (d.CrcErrors > 0) b.Add(new KeyValuePair<string, string>("Cable errors", d.CrcErrors.ToString("N0") + " (data errors on the cable / connector)"));
            }
            else
                b.Add(new KeyValuePair<string, string>("Uncorrected errors", d.ReadErrUnc >= 0 || d.WriteErrUnc >= 0 ? (Math.Max(0, d.ReadErrUnc) + Math.Max(0, d.WriteErrUnc)).ToString("N0") : needAdmin));
            b.Add(new KeyValuePair<string, string>("SMART status", d.PredictFailure ? "FAILURE PREDICTED" : d.CriticalWarning > 0 ? "WARNING (see the list on the left)" :
                d.SmartKnown ? "OK" : "Not reported"));
            var col2 = Ui.KV(b, 140);
            col2.Margin = new Thickness(16, 0, 0, 0);
            Grid.SetColumn(col2, 2);
            g.Children.Add(col2);

            var outer = new StackPanel();
            outer.Children.Add(g);
            if (d.Wear >= 0)
            {
                var bar = new ProgressBar { Maximum = 100, Value = Math.Max(2, d.Wear), Margin = new Thickness(0, 14, 0, 0), Height = 6 };
                if (d.Wear >= 70) bar.Foreground = d.Wear >= 90 ? T.Bad : T.Warn;
                outer.Children.Add(bar);
                outer.Children.Add(new TextBlock { Text = "Life used: " + d.Wear.ToString("0") + "%", FontSize = 11, Foreground = T.Faint, Margin = new Thickness(0, 4, 0, 0) });
            }
            if (d.SmartSource != "")
                outer.Children.Add(new TextBlock { Text = "Read from the drive's own " + d.SmartSource + ".", FontSize = 11, Foreground = T.Faint, Margin = new Thickness(0, 6, 0, 0) });
            if (d.Attributes != null && d.Attributes.Count > 0)
            {
                var table = AttrTable(d.Attributes);
                table.Visibility = Visibility.Collapsed;
                var toggle = Ui.Btn("Show all SMART values", "BtnSmall");
                toggle.HorizontalAlignment = HorizontalAlignment.Left;
                toggle.Margin = new Thickness(0, 10, 0, 0);
                toggle.Click += (s, e) =>
                {
                    bool show = table.Visibility != Visibility.Visible;
                    table.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                    toggle.Content = show ? "Hide SMART values" : "Show all SMART values";
                };
                outer.Children.Add(toggle);
                outer.Children.Add(table);
            }
            return Ui.Card(d.Model, outer, double.NaN, Icons.Storage, color);
        }

        static string TB(double tb) { return tb >= 1 ? tb.ToString(tb < 10 ? "0.00" : "N1") + " TB" : (tb * 1000).ToString("N0") + " GB"; }

        static string Count(double v) { return v < 0 ? "?" : v.ToString("N0"); }

        // Every SMART attribute of a SATA drive: value, worst, failure threshold and raw count.
        static UIElement AttrTable(List<SmartAttr> attrs)
        {
            var g = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            foreach (var w in new[] { 44.0, 250, 70, 70, 80, 140 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) });
            string[] head = { "ID", "Attribute", "Value", "Worst", "Threshold", "Raw" };
            int row = 0;
            g.RowDefinitions.Add(new RowDefinition());
            for (int c = 0; c < head.Length; c++)
            {
                var t = new TextBlock { Text = head[c], FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = T.Faint, Margin = new Thickness(0, 0, 8, 4) };
                Grid.SetColumn(t, c);
                g.Children.Add(t);
            }
            foreach (var a in attrs.OrderBy(x => x.Id))
            {
                row++;
                g.RowDefinitions.Add(new RowDefinition());
                string[] cells = { a.Id.ToString(), a.Name, a.Current.ToString(), a.Worst.ToString(), a.Threshold > 0 ? a.Threshold.ToString() : "-", a.Raw.ToString("N0") };
                for (int c = 0; c < cells.Length; c++)
                {
                    var t = new TextBlock { Text = cells[c], FontSize = 12, Foreground = a.Failing ? T.Bad : c == 1 ? T.Text : T.Muted, Margin = new Thickness(0, 1, 8, 1), FontFamily = c == 1 ? T.Font : T.Mono };
                    Grid.SetColumn(t, c);
                    Grid.SetRow(t, row);
                    g.Children.Add(t);
                }
            }
            return g;
        }

        void FillVolumes()
        {
            volumes.Children.Clear();
            foreach (var di in DriveInfo.GetDrives())
            {
                try
                {
                    if (!di.IsReady || (di.DriveType != DriveType.Fixed && di.DriveType != DriveType.Removable)) continue;
                    double used = 1 - (double)di.TotalFreeSpace / di.TotalSize;
                    var sp = new StackPanel();
                    sp.Children.Add(new TextBlock { Text = di.Name.TrimEnd('\\') + "  " + (di.VolumeLabel != "" ? di.VolumeLabel : di.DriveType == DriveType.Removable ? "Removable" : "Local disk"), FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = T.Text });
                    var bar = new ProgressBar { Maximum = 1, Value = used, Margin = new Thickness(0, 10, 0, 8) };
                    if (used > 0.9) bar.Foreground = T.Bad;
                    sp.Children.Add(bar);
                    sp.Children.Add(new TextBlock { Text = SysInfo.Size(di.TotalFreeSpace) + " free of " + SysInfo.Size(di.TotalSize) + "  ·  " + di.DriveFormat, FontSize = 12, Foreground = T.Muted });
                    volumes.Children.Add(Ui.Card(null, sp));
                }
                catch { }
            }
        }

        // ---------------------------------------------------------- surface scan

        public async Task RunScanAuto()
        {
            App.Main.ShowPage("storage");
            autoStop = false;
            if (disks == null) await (healthTask ?? (healthTask = RunHealth()));
            if (autoStop) { Results.Set("disk_scan", TestStatus.NotRun, "Stopped before the end"); return; }
            scanMode.Selected = 0;
            await RunScan(DiskHealth.SystemDisk());
        }

        // Full Test, Heavy level: deep scan of the whole system disk (the Full Test asks first).
        public async Task RunDeepScanAuto()
        {
            App.Main.ShowPage("storage");
            autoStop = false;
            if (disks == null) await (healthTask ?? (healthTask = RunHealth()));
            if (autoStop) { Results.Set("disk_scan", TestStatus.NotRun, "Stopped before the end"); return; }
            scanMode.Selected = 1;
            int sys = DiskHealth.SystemDisk();
            var info = disks == null ? null : disks.FirstOrDefault(d => d.Number == sys);
            await DeepScanRun(@"\\.\PhysicalDrive" + sys, info, sys);
        }

        // Rough time for a deep scan of this disk, in seconds: NVMe ~2 GB/s (3 GB/s measured on the test laptop),
        // SATA SSD ~450 MB/s, hard disk ~120 MB/s.
        public static double DeepScanSeconds(DiskReport d)
        {
            if (d == null || d.SizeBytes <= 0) return 0;
            return d.SizeBytes / 1e6 / (d.IsNvme ? 2000 : d.IsSsd ? 450 : 120);
        }

        async Task RunScan(int disk)
        {
            var info = disks == null ? null : disks.FirstOrDefault(d => d.Number == disk);
            bool ssd = info == null || info.IsSsd;
            int n = ssd ? 3000 : 800;
            double slowMs = ssd ? 150 : 600;
            map = new double[n];
            deepCells = null;
            speedGraph.Visibility = Visibility.Collapsed;
            scanBmp = new WriteableBitmap(500, 1, 96, 96, PixelFormats.Bgra32, null);
            scanImage.Source = scanBmp;
            DrawMap();
            scanning = true;
            scanCancel = false;
            SetScanControls();
            scanResult.Text = "";
            scanStatus.Text = "Scanning disk " + disk + "…";
            Results.Set("disk_scan", TestStatus.Running, "");
            int done = 0;
            scanTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            scanTimer.Tick += (s, e) => { DrawMap(); scanStatus.Text = "Scanning disk " + disk + "… " + (done * 100 / n) + "%"; };
            scanTimer.Start();
            var m = map;
            SurfaceScan.Result r;
            try { r = await Task.Run(() => SurfaceScan.Run(@"\\.\PhysicalDrive" + disk, slowMs, m, i => done = i, () => scanCancel)); }
            finally
            {
                scanTimer.Stop();
                scanning = false;
                SetScanControls();
            }
            DrawMap();
            var name = info != null ? info.Model : "Disk " + disk;
            if (r.Error != null)
            {
                scanStatus.Text = r.Error;
                Results.Set("disk_scan", TestStatus.NotRun, r.Error);
                return;
            }
            if (r.Cancelled)
            {
                scanStatus.Text = "Scan stopped after " + r.Done + " areas.";
                Results.Set("disk_scan", TestStatus.NotRun, "Scan stopped before the end");
                return;
            }
            scanStatus.Text = "Read " + r.Done.ToString("N0") + " areas (" + r.GB.ToString("0.0") + " GB) spread over the whole disk in " + r.Seconds.ToString("0") + " s.";
            string detail = name + ": " + r.Done.ToString("N0") + " areas read across the disk, " + r.Errors + " unreadable, " + r.Slow + " slow (avg " + r.AvgMs.ToString("0.0") + " ms, max " + r.MaxMs.ToString("0") + " ms)";
            if (r.Errors > 0)
            {
                scanResult.Text = "✗ " + r.Errors + " unreadable area(s): the disk has bad sectors.";
                scanResult.Foreground = T.Bad;
                Results.Set("disk_scan", TestStatus.Fail, detail + " - bad sectors found");
            }
            else if (r.Slow > Math.Max(2, r.Done / 100))
            {
                scanResult.Text = "⚠ No unreadable areas, but " + r.Slow + " were very slow (weak spots).";
                scanResult.Foreground = T.Warn;
                Results.Set("disk_scan", TestStatus.Warn, detail + " - some slow areas");
            }
            else
            {
                scanResult.Text = "✓ Every area read fine. Average " + r.AvgMs.ToString("0.0") + " ms, slowest " + r.MaxMs.ToString("0") + " ms.";
                scanResult.Foreground = T.Good;
                Results.Set("disk_scan", TestStatus.Pass, detail);
            }
        }

        void ShowScanMode()
        {
            bool deep = scanMode.Selected == 1;
            scanAbout.Text = deep
                ? "Reads every part of the disk from start to end and times it, like the deep scans of HD Tune or Victoria. It finds every bad sector, pinpoints where " +
                  "they are, and draws the read speed across the whole disk. Read only: nothing is written or changed. A few minutes on an SSD; " +
                  "on a big hard disk it can take hours. You can stop it at any time."
                : "Reads small areas spread across the whole disk and times each one. Unreadable areas mean bad sectors; " +
                  "very slow areas mean weak spots. Nothing is written or changed. Takes about 10–40 seconds.";
            SetScanControls();
        }

        void SetScanControls()
        {
            if (scanBtn == null) return;
            scanBtn.Content = scanning ? "■  Stop" : scanMode.Selected == 1 ? "▶  Start deep scan" : "▶  Start quick check";
            scanMode.IsEnabled = !scanning;
            if (scanDisk != null) scanDisk.IsEnabled = !scanning;
        }

        async Task RunDeepScan(int disk)
        {
            var info = disks == null ? null : disks.FirstOrDefault(d => d.Number == disk);
            if (!ConfirmDeepScan(info, disk)) return;
            await DeepScanRun(@"\\.\PhysicalDrive" + disk, info, disk);
        }

        // "This reads the whole disk… about N minutes": true = start.
        public static bool ConfirmDeepScan(DiskReport info, int disk)
        {
            bool ssd = info == null || info.IsSsd;
            var name = info != null ? info.Model : "Disk " + disk;
            string size = info != null ? SysInfo.DiskSize(info.SizeBytes) : "";
            double secs = DeepScanSeconds(info);
            string est = secs > 0 ? Duration(secs) : "a while";
            return Ui.Ask("Deep scan of " + name,
                       "This reads the whole disk" + (size != "" ? " (" + size + ")" : "") + " from start to end. It only reads: nothing is written or changed.\n\n" +
                       "It should take about " + est + " on this " + (ssd ? "SSD" : "hard disk") + ". You can keep using the PC (it may feel slower), the PC won't go to " +
                       "sleep while it runs, and you can stop at any time. On a laptop, plug in the charger first.",
                       "Start deep scan", "Cancel") == 0;
        }

        // Runs the deep scan on a disk (or, for testing, any file path) and shows the progress and result.
        async Task DeepScanRun(string path, DiskReport info, int disk)
        {
            bool ssd = info == null || info.IsSsd;
            var name = info != null ? info.Model : "Disk " + disk;
            var before = Results.Get("disk_scan");
            var beforeStatus = before.Status;
            var beforeDetail = before.Detail;
            map = null;
            deepCells = new int[500];
            deepSpeed = new double[500];
            scanBmp = new WriteableBitmap(500, 1, 96, 96, PixelFormats.Bgra32, null);
            scanImage.Source = scanBmp;
            speedBmp = new WriteableBitmap(500, 60, 96, 96, PixelFormats.Bgra32, null);
            speedImage.Source = speedBmp;
            speedGraph.Visibility = Visibility.Visible;
            speedScale.Text = "";
            DrawMap();
            DrawSpeed();
            scanning = true;
            scanCancel = false;
            SetScanControls();
            scanResult.Text = "";
            scanStatus.Text = "Deep scan of disk " + disk + ": starting…";
            Results.Set("disk_scan", TestStatus.Running, "");

            var res = new DeepScan.Result();
            var cells = deepCells;
            var speed = deepSpeed;
            var clock = Stopwatch.StartNew();
            long lastDone = 0;
            double lastT = 0, rateNow = 0;
            scanTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            scanTimer.Tick += (s, e) =>
            {
                DrawMap();
                DrawSpeed();
                long done = res.Done, total = res.Size;
                double t = clock.Elapsed.TotalSeconds;
                if (t - lastT >= 1)
                {
                    double r = (done - lastDone) / 1e6 / (t - lastT);
                    rateNow = rateNow == 0 ? r : rateNow * 0.6 + r * 0.4;
                    lastDone = done;
                    lastT = t;
                }
                if (total <= 0) return;
                double avg = done / 1e6 / Math.Max(0.001, t);
                scanStatus.Text = "Deep scan: " + (done * 100.0 / total).ToString("0.0") + "%  ·  " + Gb(done) + " of " + Gb(total) +
                                  (rateNow > 0 ? "  ·  " + rateNow.ToString("N0") + " MB/s" : "") +
                                  (avg > 1 && done > 0 ? "  ·  about " + Duration((total - done) / 1e6 / avg) + " left" : "") +
                                  "  ·  " + Clock(t) + " so far" +
                                  (res.BadSpots > 0 ? "  ·  " + res.BadSpots + " bad spot" + (res.BadSpots == 1 ? "" : "s") : "");
            };
            scanTimer.Start();
            double slowMs = ssd ? 250 : 600;
            Exception crash = null;
            try { await Task.Run(() => DeepScan.Run(path, slowMs, cells, speed, res, () => scanCancel)); }
            catch (Exception ex) { crash = ex; }
            finally
            {
                scanTimer.Stop();
                scanning = false;
                SetScanControls();
            }
            if (crash != null) { App.Log(crash); res.Error = "The scan stopped because of an error: " + crash.Message; }
            DrawMap();
            DrawSpeed();

            double secs = res.Seconds > 0 ? res.Seconds : clock.Elapsed.TotalSeconds;
            double avgRate = res.Done / 1e6 / Math.Max(0.001, secs);
            double pct = res.Size > 0 ? res.Done * 100.0 / res.Size : 0;
            var slowest = speed.Where(v => v > 0).DefaultIfEmpty(0).Min();
            string where = res.BadOffsets.Count == 0 ? "" :
                " at " + string.Join(", ", res.BadOffsets.Select(o => Gb(o)).Distinct().Take(6)) + (res.BadOffsets.Select(o => Gb(o)).Distinct().Count() > 6 ? " and more" : "");
            bool complete = !res.Cancelled && res.Error == null;
            string speeds = "average " + avgRate.ToString("N0") + " MB/s" + (slowest > 0 ? ", lowest " + slowest.ToString("N0") + " MB/s" : "");
            string readPart = complete
                ? "the whole disk (" + Gb(res.Size) + ") read in " + Duration(secs) + ", " + speeds
                : Gb(res.Done) + " of " + Gb(res.Size) + " read in " + Duration(secs) + ", " + speeds;
            string detail = "Deep scan of " + name + ": " + readPart + "; " + res.BadSpots + " bad spot(s)" + where + ", " + res.Slow + " slow part(s)";

            // nothing read at all: could not start
            if (res.Error != null && res.Done == 0)
            {
                scanStatus.Text = res.Error;
                if (beforeStatus == TestStatus.Pass || beforeStatus == TestStatus.Warn || beforeStatus == TestStatus.Fail) Results.Set("disk_scan", beforeStatus, beforeDetail);
                else Results.Set("disk_scan", TestStatus.NotRun, res.Error);
                return;
            }
            scanStatus.Text = complete ? "Read the whole disk (" + Gb(res.Size) + ") in " + Duration(secs) + ": " + speeds + "."
                            : res.Cancelled ? "Stopped at " + pct.ToString("0") + "%: " + readPart + "."
                            : "Stopped by an error after " + readPart + ".";
            if (res.BadSpots > 0)
            {
                scanResult.Text = "✗ " + res.BadSpots + " unreadable spot" + (res.BadSpots == 1 ? "" : "s") + " (bad sectors)" + where +
                                  ". The disk is failing: back up its data and replace it (if you're buying this PC, count on a new disk).";
                scanResult.Foreground = T.Bad;
                Results.Set("disk_scan", TestStatus.Fail, detail + (res.Cancelled ? " (stopped at " + pct.ToString("0") + "%)" : "") + " - bad sectors found");
            }
            else if (res.Error != null)
            {
                scanResult.Text = "✗ " + res.Error;
                scanResult.Foreground = T.Bad;
                Results.Set("disk_scan", TestStatus.Fail, detail + " - " + res.Error);
            }
            else if (res.Cancelled)
            {
                scanResult.Text = "No problems in the part that was read. Run it to the end to check the whole disk.";
                scanResult.Foreground = T.Muted;
                if (beforeStatus == TestStatus.Pass || beforeStatus == TestStatus.Warn || beforeStatus == TestStatus.Fail) Results.Set("disk_scan", beforeStatus, beforeDetail);
                else Results.Set("disk_scan", TestStatus.NotRun, "Deep scan stopped at " + pct.ToString("0") + "%: no errors in the " + Gb(res.Done) + " read");
            }
            else if (res.Slow > Math.Max(10, res.Done / DeepScan.Chunk / 2000))
            {
                scanResult.Text = "⚠ No bad sectors, but " + res.Slow + " parts of the disk read very slowly (weak spots that may fail later).";
                scanResult.Foreground = T.Warn;
                Results.Set("disk_scan", TestStatus.Warn, detail + " - some slow areas");
            }
            else
            {
                scanResult.Text = "✓ The whole disk read fine: no bad sectors" + (res.Slow > 0 ? " (" + res.Slow + " briefly slow part" + (res.Slow == 1 ? "" : "s") + ", normal while the PC is in use)" : "") + ".";
                scanResult.Foreground = T.Good;
                Results.Set("disk_scan", TestStatus.Pass, detail);
            }
        }

        static string Gb(long bytes)
        {
            double gb = bytes / 1e9;
            return gb < 10 ? gb.ToString("0.0") + " GB" : gb.ToString("N0") + " GB";
        }

        public static string Duration(double seconds)
        {
            if (seconds < 90)
            {
                var s = Math.Max(1, Math.Round(seconds));
                return s.ToString("0") + (s == 1 ? " second" : " seconds");
            }
            if (seconds < 3600) return Math.Round(seconds / 60).ToString("0") + " minutes";
            var h = (int)(seconds / 3600);
            var m = (int)Math.Round((seconds - h * 3600) / 60);
            if (m == 60) { h++; m = 0; }
            return h + " h" + (m > 0 ? " " + m + " min" : "");
        }

        static string Clock(double seconds)
        {
            var t = TimeSpan.FromSeconds(seconds);
            return t.TotalHours >= 1 ? ((int)t.TotalHours) + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00") : t.Minutes + ":" + t.Seconds.ToString("00");
        }

        static int Px(Color c) { return (255 << 24) | (c.R << 16) | (c.G << 8) | c.B; }

        static Color Mix(Color a, Color b, double k)
        {
            return Color.FromRgb((byte)(a.R * k + b.R * (1 - k)), (byte)(a.G * k + b.G * (1 - k)), (byte)(a.B * k + b.B * (1 - k)));
        }

        static Color StateColor(int state)
        {
            return state == 0 ? T.Card2.Color : state == 1 ? T.Good.Color : state == 2 ? T.Warn.Color : T.Bad.Color;
        }

        void DrawMap()
        {
            if (scanBmp == null) return;
            int w = scanBmp.PixelWidth;
            var px = new int[w];
            if (deepCells != null)
            {
                int n = deepCells.Length;
                for (int x = 0; x < w; x++) px[x] = Px(StateColor(deepCells[Math.Min(n - 1, x * n / w)]));
            }
            else if (map != null)
            {
                int n = map.Length;
                double slow = map.Length >= 3000 ? 150 : 600;
                for (int x = 0; x < w; x++)
                {
                    int a = x * n / w, b = Math.Max(a + 1, (x + 1) * n / w);
                    int state = 0; // 0 none, 1 ok, 2 slow, 3 error
                    for (int i = a; i < b && i < n; i++)
                    {
                        double v = map[i];
                        int st = v == 0 ? 0 : v < 0 ? 3 : v > slow ? 2 : 1;
                        if (st > state) state = st;
                    }
                    px[x] = Px(StateColor(state));
                }
            }
            else return;
            scanBmp.WritePixels(new Int32Rect(0, 0, w, 1), px, w * 4, 0);
        }

        // Speed graph: one column per map pixel, height = read speed there. Unreadable parts are a full red column.
        void DrawSpeed()
        {
            if (speedBmp == null || deepSpeed == null || deepCells == null) return;
            int w = speedBmp.PixelWidth, h = speedBmp.PixelHeight, n = deepSpeed.Length;
            double max = 0, min = double.MaxValue, sum = 0;
            int count = 0;
            foreach (var v in deepSpeed)
                if (v > 0) { if (v > max) max = v; if (v < min) min = v; sum += v; count++; }
            var bg = T.Card2.Color;
            int bgPx = Px(bg);
            var px = new int[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = bgPx;
            // faint guide lines at 25 / 50 / 75 %
            int guide = Px(Mix(T.Line.Color, bg, 0.9));
            foreach (var f in new[] { 0.25, 0.5, 0.75 })
            {
                int y = (int)(h - f * (h - 4));
                for (int x = 0; x < w; x++) px[y * w + x] = guide;
            }
            for (int x = 0; x < w; x++)
            {
                int c = Math.Min(n - 1, x * n / w);
                int state = deepCells[c];
                if (state == 3)
                {
                    int red = Px(T.Bad.Color);
                    for (int y = 0; y < h; y++) px[y * w + x] = red;
                    continue;
                }
                double v = deepSpeed[c];
                if (v <= 0 || max <= 0) continue;
                int top = h - Math.Max(1, (int)Math.Round(v / max * (h - 4)));
                var line = state == 2 ? T.Warn.Color : T.Accent2.Color;
                int fill = Px(Mix(line, bg, 0.28)), edge = Px(line);
                for (int y = top; y < h; y++) px[y * w + x] = y <= top + 1 ? edge : fill;
            }
            speedBmp.WritePixels(new Int32Rect(0, 0, w, h), px, w * 4, 0);
            speedScale.Text = count == 0 ? "" : "Top of the graph = " + max.ToString("N0") + " MB/s  ·  average " + (sum / count).ToString("N0") + " MB/s  ·  lowest " + min.ToString("N0") + " MB/s" +
                (deepCells.Any(s => s == 3) ? "  ·  red = unreadable" : "");
        }

        // ---------------------------------------------------------- speed

        public async Task RunSpeedAuto(int mb = 256)
        {
            App.Main.ShowPage("storage");
            speedSize.Selected = mb >= 4096 ? 2 : mb >= 1024 ? 1 : 0;
            await RunSpeed(Path.GetPathRoot(Environment.SystemDirectory), mb);
        }

        async Task RunSpeed(string drive, int mb)
        {
            if (drive == null) return;
            speedRunning = true;
            speedCancel = false;
            speedBtn.Content = "■  Stop";
            speedBars.Children.Clear();
            Results.Set("disk_speed", TestStatus.Running, "");
            string folder = string.Equals(drive, Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase) ? Path.GetTempPath() : drive;
            try
            {
                var free = new DriveInfo(drive).AvailableFreeSpace;
                if (free < (long)mb * 1024 * 1024 * 2)
                {
                    speedStatus.Text = "Not enough free space on " + drive + " for this test size.";
                    Results.Set("disk_speed", TestStatus.NotRun, "Not enough free space for the test");
                    return;
                }
                var dispatcher = Dispatcher;
                var r = await Task.Run(() => DiskBench.Run(folder, mb, msg => dispatcher.BeginInvoke(new Action(() => speedStatus.Text = msg)), () => speedCancel));
                if (r.Error != null)
                {
                    speedStatus.Text = r.Error;
                    Results.Set("disk_speed", r.Error == "Cancelled" ? TestStatus.NotRun : TestStatus.Warn, r.Error == "Cancelled" ? "Stopped before the end" : r.Error);
                    return;
                }
                speedStatus.Text = "Finished (" + drive.TrimEnd('\\') + ", " + (mb >= 1024 ? mb / 1024 + " GB" : mb + " MB") + " test file).";
                speedBars.Children.Add(Metric("Sequential read", r.ReadMBs.ToString("N0") + " MB/s", r.ReadMBs / Math.Max(3500, r.ReadMBs)));
                speedBars.Children.Add(Metric("Sequential write", r.WriteMBs.ToString("N0") + " MB/s", r.WriteMBs / Math.Max(3500, r.WriteMBs)));
                speedBars.Children.Add(Metric("Random 4K read", r.Iops4K.ToString("N0") + " IOPS", r.Iops4K / Math.Max(25000, r.Iops4K)));
                var detail = drive.TrimEnd('\\') + " read " + r.ReadMBs.ToString("N0") + " MB/s, write " + r.WriteMBs.ToString("N0") + " MB/s, random 4K " + r.Iops4K.ToString("N0") + " IOPS";
                bool slow = r.ReadMBs < 80 || r.WriteMBs < 40;
                Results.Set("disk_speed", slow ? TestStatus.Warn : TestStatus.Pass, detail + (slow ? " - slow: an old hard disk or a failing drive" : ""));
            }
            finally
            {
                speedRunning = false;
                speedBtn.Content = "▶  Test disk speed";
            }
        }

        static UIElement Metric(string label, string value, double fraction)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 8, 0, 4) };
            var row = new DockPanel();
            var v = new TextBlock { Text = value, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = T.Text };
            DockPanel.SetDock(v, Dock.Right);
            row.Children.Add(v);
            row.Children.Add(new TextBlock { Text = label, FontSize = 13, Foreground = T.Muted, VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(row);
            sp.Children.Add(new ProgressBar { Maximum = 1, Value = Math.Max(0.02, fraction), Margin = new Thickness(0, 6, 0, 0) });
            return sp;
        }
    }
}
