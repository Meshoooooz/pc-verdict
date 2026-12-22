// Reads the drive's own health record (SMART): the health log of NVMe SSDs, and the SMART attributes of SATA drives.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PCVerdict
{
    class SmartAttr
    {
        public int Id, Current, Worst, Threshold;
        public long Raw;
        public string Name = "";
        // a value at or below its threshold means the drive itself considers that part failing
        public bool Failing { get { return Threshold > 0 && Threshold < 254 && Current > 0 && Current <= Threshold; } }
    }

    static class DiskSmart
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int returned, IntPtr ovl);

        const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;

        // NVMe "protocol specific" query (log page or identify data). Returns the data, or null.
        static byte[] NvmeQuery(SafeFileHandle h, int dataType, int requestValue, int length)
        {
            int total = 8 + 40 + length;
            var b = new byte[total];
            BitConverter.GetBytes(50).CopyTo(b, 0);        // StorageDeviceProtocolSpecificProperty
            BitConverter.GetBytes(0).CopyTo(b, 4);         // PropertyStandardQuery
            BitConverter.GetBytes(3).CopyTo(b, 8);         // ProtocolTypeNvme
            BitConverter.GetBytes(dataType).CopyTo(b, 12); // 1 = identify, 2 = log page
            BitConverter.GetBytes(requestValue).CopyTo(b, 16);
            BitConverter.GetBytes(40).CopyTo(b, 24);       // the data follows the 40-byte request header
            BitConverter.GetBytes(length).CopyTo(b, 28);
            int ret;
            if (!DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, b, total, b, total, out ret, IntPtr.Zero) || ret < 48) return null;
            // reply: version, size, then the same header; the data starts at 8 + its offset
            int offset = BitConverter.ToInt32(b, 8 + 16), len = BitConverter.ToInt32(b, 8 + 20);
            if (offset <= 0) offset = 40;
            if (len <= 0 || len > length) len = length;
            if (8 + offset + len > total) return null;
            var data = new byte[len];
            Array.Copy(b, 8 + offset, data, 0, len);
            return data;
        }

        // NVMe SSDs: health log page 02h (works without admin rights) plus the temperature limits from the identify data.
        public static bool ReadNvme(DiskReport r)
        {
            try
            {
                using (var h = CreateFile(@"\\.\PhysicalDrive" + r.Number, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    if (h.IsInvalid) return false;
                    var log = NvmeQuery(h, 2, 2, 512);
                    if (log == null || log.Length < 200) return false;
                    r.SmartSource = "NVMe health log";
                    r.SmartKnown = true;
                    r.CriticalWarning = log[0];
                    int kelvin = BitConverter.ToUInt16(log, 1);
                    if (kelvin > 230 && kelvin < 400) r.Temp = kelvin - 273;
                    r.AvailSpare = log[3];
                    r.SpareThreshold = log[4];
                    r.Wear = log[5];
                    // 128-bit counters; the low 64 bits are plenty. Data units are 512,000 bytes.
                    r.DataReadTB = BitConverter.ToUInt64(log, 32) * 512000.0 / 1e12;
                    r.DataWrittenTB = BitConverter.ToUInt64(log, 48) * 512000.0 / 1e12;
                    r.PowerCycles = BitConverter.ToUInt64(log, 112);
                    r.PowerOnHours = BitConverter.ToUInt64(log, 128);
                    r.UnsafeShutdowns = BitConverter.ToUInt64(log, 144);
                    r.MediaErrors = BitConverter.ToUInt64(log, 160);
                    r.ErrorLogEntries = BitConverter.ToUInt64(log, 176);
                    r.WarnTempMinutes = BitConverter.ToUInt32(log, 192);
                    r.CritTempMinutes = BitConverter.ToUInt32(log, 196);
                    var id = NvmeQuery(h, 1, 1, 4096); // identify controller
                    if (id != null && id.Length >= 270)
                    {
                        int warn = BitConverter.ToUInt16(id, 266), crit = BitConverter.ToUInt16(id, 268);
                        if (warn > 273 && warn < 400) r.TempWarn = warn - 273;
                        if (crit > 273 && crit < 400) r.TempCrit = crit - 273;
                    }
                    return true;
                }
            }
            catch { return false; }
        }

        // SATA / ATA drives: SMART attribute table from the disk driver (needs admin rights).
        public static bool ReadAta(DiskReport r, string pnp, List<ManagementObject> data, List<ManagementObject> thresholds)
        {
            try
            {
                if (pnp == "") return false;
                Func<ManagementObject, bool> mine = o => SysInfo.S(o, "InstanceName").StartsWith(pnp, StringComparison.OrdinalIgnoreCase);
                var d = data.FirstOrDefault(mine);
                if (d == null) return false;
                var th = thresholds.FirstOrDefault(mine);
                return ParseAta(r, d["VendorSpecific"] as byte[], th == null ? null : th["VendorSpecific"] as byte[]);
            }
            catch { return false; }
        }

        // vs: the 512-byte SMART data block (attribute table at offset 2, 30 entries of 12 bytes); tv: the matching thresholds block.
        public static bool ParseAta(DiskReport r, byte[] vs, byte[] tv)
        {
            try
            {
                if (vs == null || vs.Length < 362) return false;
                var list = new List<SmartAttr>();
                for (int i = 0; i < 30; i++)
                {
                    int o = 2 + i * 12;
                    int id = vs[o];
                    if (id == 0) continue;
                    var a = new SmartAttr { Id = id, Current = vs[o + 3], Worst = vs[o + 4], Name = AttrName(id) };
                    long raw = 0;
                    for (int j = 5; j >= 0; j--) raw = (raw << 8) | vs[o + 5 + j];
                    a.Raw = raw;
                    if (tv != null)
                        for (int t = 0; t < 30; t++)
                        {
                            int to = 2 + t * 12;
                            if (to + 1 < tv.Length && tv[to] == id) { a.Threshold = tv[to + 1]; break; }
                        }
                    list.Add(a);
                }
                if (list.Count == 0) return false;
                r.Attributes = list;
                r.SmartSource = "SMART";
                r.SmartKnown = true;
                Func<int, SmartAttr> A = x => list.FirstOrDefault(a => a.Id == x);
                var temp = A(194) ?? A(190);
                if (temp != null) { long t = temp.Raw & 0xFF; if (t > 0 && t < 100) r.Temp = t; }
                var poh = A(9);
                if (poh != null) r.PowerOnHours = poh.Raw & 0xFFFFFFFF;
                var pc = A(12);
                if (pc != null) r.PowerCycles = pc.Raw & 0xFFFFFFFF;
                var re = A(5);
                if (re != null) r.Reallocated = re.Raw & 0xFFFFFFFF;
                var pe = A(197);
                if (pe != null) r.Pending = pe.Raw & 0xFFFFFFFF;
                var un = A(198);
                if (un != null) r.Uncorrectable = un.Raw & 0xFFFFFFFF;
                var crc = A(199);
                if (crc != null) r.CrcErrors = crc.Raw & 0xFFFFFFFF;
                var shut = A(192) ?? A(174);
                if (shut != null) r.UnsafeShutdowns = shut.Raw & 0xFFFFFFFF;
                if (r.IsSsd)
                    foreach (int lifeId in new[] { 231, 233, 169, 202, 177 })
                    {
                        // normalised value counts down from 100 (new) as the flash wears
                        var l = A(lifeId);
                        if (l != null && l.Current > 0 && l.Current <= 100) { r.Wear = 100 - l.Current; break; }
                    }
                return true;
            }
            catch { return false; }
        }

        public static string AttrName(int id)
        {
            switch (id)
            {
                case 1: return "Read error rate";
                case 2: return "Throughput performance";
                case 3: return "Spin-up time";
                case 4: return "Start/stop count";
                case 5: return "Reallocated sectors";
                case 7: return "Seek error rate";
                case 8: return "Seek time performance";
                case 9: return "Power-on hours";
                case 10: return "Spin retry count";
                case 11: return "Calibration retries";
                case 12: return "Power cycles";
                case 13: return "Soft read error rate";
                case 170: return "Available reserved space";
                case 171: return "Program fail count";
                case 172: return "Erase fail count";
                case 173: return "Wear leveling count";
                case 174: return "Unexpected power loss";
                case 175: return "Program fail count (chip)";
                case 177: return "Wear leveling count";
                case 179: return "Used reserved blocks";
                case 180: return "Unused reserved blocks";
                case 181: return "Program fail count";
                case 182: return "Erase fail count";
                case 183: return "Runtime bad blocks";
                case 184: return "End-to-end errors";
                case 187: return "Reported uncorrectable errors";
                case 188: return "Command timeouts";
                case 189: return "High fly writes";
                case 190: return "Airflow temperature";
                case 191: return "G-sense errors";
                case 192: return "Power-off retracts";
                case 193: return "Load/unload cycles";
                case 194: return "Temperature";
                case 195: return "ECC recovered";
                case 196: return "Reallocation events";
                case 197: return "Pending sectors";
                case 198: return "Uncorrectable sectors";
                case 199: return "Interface CRC errors";
                case 200: return "Write error rate";
                case 202: return "Lifetime used / data address marks";
                case 220: return "Disk shift";
                case 222: return "Loaded hours";
                case 223: return "Load retries";
                case 225: return "Host writes";
                case 226: return "Load-in time";
                case 230: return "Head amplitude / life curve";
                case 231: return "SSD life left";
                case 232: return "Endurance remaining";
                case 233: return "Media wearout indicator";
                case 234: return "Average erase count";
                case 235: return "Good block count";
                case 240: return "Head flying hours";
                case 241: return "Total data written";
                case 242: return "Total data read";
                case 254: return "Free fall protection";
                default: return "Attribute " + id;
            }
        }
    }
}
