using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PCRydder;

public record DiskInfo(string Name, long Total, long Free)
{
    public double UsedPercent => Total == 0 ? 0 : 100.0 * (Total - Free) / Total;
    public bool NearlyFull => UsedPercent >= 90;
    public string Text => $"{Cleaner.FormatSize(Free)} ledig av {Cleaner.FormatSize(Total)}";
}

public record MemoryUser(string Name, int Count, long Bytes)
{
    public string Size => Cleaner.FormatSize(Bytes);
    public string Label => Count > 1 ? $"{Name} ({Count} prosesser)" : Name;
}

public static class SystemInfo
{
    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirtual, AvailVirtual, AvailExtended;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    public static (long Total, long Used) GetMemory()
    {
        var s = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref s) ? ((long)s.TotalPhys, (long)(s.TotalPhys - s.AvailPhys)) : (0, 0);
    }

    public static List<DiskInfo> GetDisks()
    {
        var disks = new List<DiskInfo>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType == DriveType.Fixed && d.IsReady)
                    disks.Add(new($"{d.VolumeLabel} ({d.Name.TrimEnd('\\')})".Trim(), d.TotalSize, d.AvailableFreeSpace));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return disks;
    }

    public static List<MemoryUser> GetTopMemory(int count)
    {
        var all = new List<(string Name, long Bytes)>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try { all.Add((p.ProcessName, p.WorkingSet64)); }
                catch (InvalidOperationException) { } // avsluttet i mellomtiden
            }
        }
        return [.. all.Where(p => p.Name is not ("Idle" or "Memory Compression"))
            .GroupBy(p => p.Name)
            .Select(g => new MemoryUser(g.Key, g.Count(), g.Sum(p => p.Bytes)))
            .OrderByDescending(m => m.Bytes).Take(count)];
    }

    public static TimeSpan Uptime => TimeSpan.FromMilliseconds(Environment.TickCount64);
}
