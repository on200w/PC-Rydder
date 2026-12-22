using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PCRydder;

/// <summary>En mappe (eller enkeltfil) som kan ryddes. Bare filer eldre enn MinAge røres.</summary>
public record CleanTarget(string Path, TimeSpan MinAge);

public record CleanResult(long Bytes, int Files, int Skipped);

public class CleanCategory
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public bool OnByDefault { get; init; }
    public bool NeedsAdmin { get; init; }
    /// <summary>Prosess som må være lukket før det er trygt å rydde.</summary>
    public string? BlockingProcess { get; init; }
    public bool IsRecycleBin { get; init; }
    public Func<IEnumerable<CleanTarget>> Targets { get; init; } = () => [];

    public bool IsBlocked()
    {
        if (BlockingProcess is null) return false;
        var processes = Process.GetProcessesByName(BlockingProcess);
        foreach (var p in processes) p.Dispose();
        return processes.Length > 0;
    }
}

public static class Cleaner
{
    // Hopper over snarveier/koblinger (reparse points), så vi aldri havner utenfor mappen vi rydder i.
    static readonly EnumerationOptions Options = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    // Appen pakkes ut i Temp når den starter, og må ikke rydde bort seg selv mens den kjører.
    static readonly string OwnFolder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(AppContext.BaseDirectory));

    public static List<CleanCategory> GetCategories()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var threeDays = TimeSpan.FromDays(3);

        return
        [
            new()
            {
                Name = "Midlertidige filer",
                Description = "Rester fra programmer og installasjoner (eldre enn 3 dager)",
                OnByDefault = true,
                Targets = () => [new(Path.Combine(local, "Temp"), threeDays)],
            },
            new()
            {
                Name = "Krasjrapporter",
                Description = "Feilrapporter fra programmer som har krasjet",
                OnByDefault = true,
                Targets = () =>
                [
                    new(Path.Combine(local, "CrashDumps"), TimeSpan.Zero),
                    new(Path.Combine(local, @"Microsoft\Windows\WER\ReportArchive"), TimeSpan.Zero),
                    new(Path.Combine(local, @"Microsoft\Windows\WER\ReportQueue"), TimeSpan.Zero),
                ],
            },
            Chromium("Chrome", "chrome", Path.Combine(local, @"Google\Chrome\User Data")),
            Chromium("Edge", "msedge", Path.Combine(local, @"Microsoft\Edge\User Data")),
            Chromium("Brave", "brave", Path.Combine(local, @"BraveSoftware\Brave-Browser\User Data")),
            new()
            {
                Name = "Firefox-hurtigbuffer",
                Description = "Lagrede nettsidedeler. Passord og historikk beholdes",
                OnByDefault = true,
                BlockingProcess = "firefox",
                Targets = () => SubDirs(Path.Combine(local, @"Mozilla\Firefox\Profiles"))
                    .Select(p => new CleanTarget(Path.Combine(p, "cache2"), TimeSpan.Zero)),
            },
            new()
            {
                Name = "Grafikkbuffer",
                Description = "Kan hjelpe ved grafikkfeil. Spill kan laste tregere første gang etterpå",
                Targets = () =>
                [
                    new(Path.Combine(local, "D3DSCache"), TimeSpan.Zero),
                    new(Path.Combine(local, @"NVIDIA\DXCache"), TimeSpan.Zero),
                    new(Path.Combine(local, @"AMD\DxCache"), TimeSpan.Zero),
                ],
            },
            new()
            {
                Name = "Papirkurv",
                Description = "Tømmer papirkurven på alle disker. Kan ikke angres",
                IsRecycleBin = true,
            },
            new()
            {
                Name = "Windows: midlertidige filer",
                Description = "Systemets midlertidige filer (eldre enn 3 dager)",
                OnByDefault = true,
                NeedsAdmin = true,
                Targets = () => [new(Path.Combine(windows, "Temp"), threeDays)],
            },
            new()
            {
                Name = "Windows: krasjdumper",
                Description = "Brukes bare til feilsøking av blåskjerm og krasj",
                NeedsAdmin = true,
                Targets = () =>
                [
                    new(Path.Combine(windows, "Minidump"), TimeSpan.Zero),
                    new(Path.Combine(windows, "MEMORY.DMP"), TimeSpan.Zero),
                    new(Path.Combine(programData, @"Microsoft\Windows\WER\ReportArchive"), TimeSpan.Zero),
                    new(Path.Combine(programData, @"Microsoft\Windows\WER\ReportQueue"), TimeSpan.Zero),
                ],
            },
            new()
            {
                Name = "Windows Update: gamle nedlastinger",
                Description = "Nedlastede oppdateringsfiler (eldre enn 14 dager)",
                NeedsAdmin = true,
                Targets = () => [new(Path.Combine(windows, @"SoftwareDistribution\Download"), TimeSpan.FromDays(14))],
            },
        ];
    }

    static CleanCategory Chromium(string name, string process, string userData) => new()
    {
        Name = name + "-hurtigbuffer",
        Description = "Lagrede nettsidedeler. Passord og historikk beholdes",
        OnByDefault = true,
        BlockingProcess = process,
        Targets = () => SubDirs(userData)
            .Where(d => Path.GetFileName(d) is var n && (n == "Default" || n.StartsWith("Profile ")))
            .SelectMany(d => new[] { "Cache", "Code Cache", "GPUCache" }
                .Select(c => new CleanTarget(Path.Combine(d, c), TimeSpan.Zero))),
    };

    static IEnumerable<string> SubDirs(string path) =>
        Directory.Exists(path) ? Directory.EnumerateDirectories(path, "*", Options) : [];

    /// <summary>Regner ut hvor mye som kan slettes, uten å slette noe.</summary>
    public static CleanResult Analyze(CleanCategory c) => Run(c, delete: false);

    public static CleanResult Clean(CleanCategory c) => Run(c, delete: true);

    static CleanResult Run(CleanCategory c, bool delete)
    {
        if (c.IsRecycleBin) return RecycleBin.Run(delete);
        var total = new Counter();
        foreach (var t in c.Targets()) ProcessTarget(t, delete, total);
        return new(total.Bytes, total.Files, total.Skipped);
    }

    public static CleanResult RunTarget(CleanTarget t, bool delete)
    {
        var total = new Counter();
        ProcessTarget(t, delete, total);
        return new(total.Bytes, total.Files, total.Skipped);
    }

    class Counter { public long Bytes; public int Files, Skipped; }

    static void ProcessTarget(CleanTarget t, bool delete, Counter total)
    {
        if (!Path.IsPathFullyQualified(t.Path)) return;
        var cutoff = DateTime.UtcNow - t.MinAge;
        try
        {
            var file = new FileInfo(t.Path);
            if (file.Exists) { HandleFile(file, cutoff, delete, total); return; }
            var dir = new DirectoryInfo(t.Path);
            if (dir.Exists && !dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
                Walk(dir, cutoff, delete, total);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { total.Skipped++; }
    }

    static void Walk(DirectoryInfo dir, DateTime cutoff, bool delete, Counter total)
    {
        FileSystemInfo[] entries;
        try { entries = dir.GetFileSystemInfos("*", Options); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { total.Skipped++; return; }

        foreach (var entry in entries)
        {
            if (entry is FileInfo f) { HandleFile(f, cutoff, delete, total); continue; }
            var sub = (DirectoryInfo)entry;
            if (sub.FullName.Equals(OwnFolder, StringComparison.OrdinalIgnoreCase)) continue;
            var old = IsOld(sub, cutoff);
            Walk(sub, cutoff, delete, total);
            if (!delete || !old) continue;
            // Ikke-rekursiv sletting: feiler (og hoppes over) hvis mappen ikke er tom.
            try { sub.Delete(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    static void HandleFile(FileInfo f, DateTime cutoff, bool delete, Counter total)
    {
        try
        {
            if (!IsOld(f, cutoff)) return;
            var size = f.Length;
            if (delete) f.Delete();
            total.Bytes += size;
            total.Files++;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { total.Skipped++; } // i bruk
    }

    // Sjekker også opprettet-tid: utpakkede filer kan ha gammel endret-dato selv om de er helt nye.
    static bool IsOld(FileSystemInfo i, DateTime cutoff) =>
        i.LastWriteTimeUtc <= cutoff && i.CreationTimeUtc <= cutoff;

    public static string FormatSize(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0} MB",
        >= 1L << 10 => $"{bytes / (double)(1L << 10):0} KB",
        _ => $"{bytes} B",
    };
}

static class RecycleBin
{
    [StructLayout(LayoutKind.Sequential)]
    struct Info { public int cbSize; public long Size; public long Count; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHQueryRecycleBinW(string? root, ref Info info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHEmptyRecycleBinW(IntPtr hwnd, string? root, uint flags);

    public static CleanResult Run(bool delete)
    {
        var info = new Info { cbSize = Marshal.SizeOf<Info>() };
        if (SHQueryRecycleBinW(null, ref info) != 0 || info.Count == 0) return new(0, 0, 0);
        // 7 = ingen bekreftelse, fremdriftsvindu eller lyd (programmet har allerede spurt)
        if (delete && SHEmptyRecycleBinW(IntPtr.Zero, null, 7) != 0) return new(0, 0, (int)info.Count);
        return new(info.Size, (int)info.Count, 0);
    }
}
