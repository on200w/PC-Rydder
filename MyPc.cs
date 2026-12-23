using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace PCRydder;

/// <summary>Én del av PC-en slik den vises på siden og i teksten som kopieres.</summary>
public record PcPart(string Icon, string Kind, string Name, string Details)
{
    public Visibility DetailsVisibility => Details.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>Leser hva PC-en består av. Serienumre, brukernavn og PC-navn leses aldri.</summary>
public static class MyPc
{
    public record Cpu(string? Name, int? Cores, int? Threads);
    public record Gpu(string? Name, string? Device, string? Driver, long? Memory, int? Width, int? Height, int? Hertz);
    public record Ram(long? Size, int? Type, int? Speed);
    public record Board(string? Maker, string? Model);
    public record Firmware(string? Version, string? Date);
    public record Disk(string? Name, int? Media, int? Bus, long? Size);
    public record Windows(string? Name, string? Version, int? Build, int? Revision, int? SecureBoot);
    public record Data(List<Cpu>? Cpus, List<Gpu>? Gpus, List<Ram>? Rams, int? Slots, List<Board>? Boards, List<Board>? Computers,
        List<Firmware>? Bios, List<Disk>? Disks, List<Windows>? Windows);

    // Hver spørring står for seg selv, slik at én som feiler ikke tar med seg resten.
    // Win32_VideoController kan ikke vise mer enn 4 GB skjermminne, derfor leses det fra registeret.
    const string Script = """
        function Get-Part([scriptblock]$query) { try { ,@(& $query) } catch { ,@() } }
        $gpuMemory = @{}
        Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}\[0-9]*' -ErrorAction SilentlyContinue | ForEach-Object {
            $size = $_.'HardwareInformation.qwMemorySize'
            if ($_.DriverDesc -and $size -is [long]) { $gpuMemory[$_.DriverDesc] = $size }
        }
        ConvertTo-Json -Compress -Depth 4 @{
            Cpus = Get-Part { Get-CimInstance Win32_Processor | ForEach-Object { @{ Name = $_.Name; Cores = $_.NumberOfCores; Threads = $_.NumberOfLogicalProcessors } } }
            Gpus = Get-Part { Get-CimInstance Win32_VideoController | ForEach-Object {
                $size = $gpuMemory[[string]$_.Name]
                if (-not $size) { $size = $_.AdapterRAM }
                @{ Name = $_.Name; Device = $_.PNPDeviceID; Driver = $_.DriverVersion; Memory = $size
                   Width = $_.CurrentHorizontalResolution; Height = $_.CurrentVerticalResolution; Hertz = $_.CurrentRefreshRate } } }
            Rams = Get-Part { Get-CimInstance Win32_PhysicalMemory | ForEach-Object { @{ Size = $_.Capacity; Type = $_.SMBIOSMemoryType; Speed = $_.ConfiguredClockSpeed } } }
            Slots = $(try { [int](Get-CimInstance Win32_PhysicalMemoryArray | Measure-Object MemoryDevices -Sum).Sum } catch { 0 })
            Boards = Get-Part { Get-CimInstance Win32_BaseBoard | ForEach-Object { @{ Maker = $_.Manufacturer; Model = $_.Product } } }
            Computers = Get-Part { Get-CimInstance Win32_ComputerSystem | ForEach-Object { @{ Maker = $_.Manufacturer; Model = $_.Model } } }
            Bios = Get-Part { Get-CimInstance Win32_BIOS | ForEach-Object { @{ Version = $_.SMBIOSBIOSVersion; Date = $(if ($_.ReleaseDate) { $_.ReleaseDate.ToUniversalTime().ToString('yyyy-MM-dd', [cultureinfo]::InvariantCulture) } else { $null }) } } }
            Disks = Get-Part { Get-CimInstance MSFT_PhysicalDisk -Namespace root\Microsoft\Windows\Storage | Sort-Object { [int]$_.DeviceId } | ForEach-Object { @{ Name = $_.FriendlyName; Media = $_.MediaType; Bus = $_.BusType; Size = $_.Size } } }
            Windows = Get-Part {
                $v = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
                $s = Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\SecureBoot\State' -ErrorAction SilentlyContinue
                @{ Name = (Get-CimInstance Win32_OperatingSystem).Caption; Version = $v.DisplayVersion; Build = [int]$v.CurrentBuildNumber; Revision = $v.UBR; SecureBoot = $s.UEFISecureBootEnabled } }
        }
        """;

    public static List<PcPart> Read(CancellationToken cancel = default)
    {
        var r = PowerShell.Run(Script, cancel);
        if (r.ExitCode != 0) throw new IOException(r.Error);
        return Describe(JsonSerializer.Deserialize<Data>(r.Output) ?? throw new IOException("Tomt svar fra Windows."));
    }

    public static List<PcPart> Describe(Data d)
    {
        var parts = new List<PcPart>();
        if (d.Computers?.FirstOrDefault() is { } c && Known(c.Model))
            parts.Add(new("\uE977", "Modell", MakerAndModel(c), ""));

        AddAll(d.Cpus, "\uE950", "Prosessor", p => p.Name,
            p => [p.Cores > 0 ? Count(p.Cores.Value, "kjerne", "kjerner") : "", p.Threads > 0 ? Count(p.Threads.Value, "tråd", "tråder") : ""]);

        // Virtuelle skjermer, for eksempel fra VR-briller og fjernstyring, er ikke skjermkort
        var gpus = d.Gpus?.Where(g => !IsVirtual(g)).ToList();
        AddAll(gpus is { Count: > 0 } ? gpus : d.Gpus, "\uE7F4", "Skjermkort", g => g.Name,
            g => [g.Memory > 0 ? $"{Size(g.Memory.Value)} skjermminne" : "",
                g.Width > 0 && g.Height > 0 ? $"{g.Width} × {g.Height}" + (g.Hertz > 1 ? $" ved {g.Hertz} Hz" : "") : "",
                Known(g.Driver) ? $"driver {g.Driver}" : ""]);

        parts.Add(Memory(d.Rams ?? [], d.Slots ?? 0));

        var bios = d.Bios?.FirstOrDefault();
        var board = d.Boards?.FirstOrDefault();
        parts.Add(new("\uE772", "Hovedkort", board is not null && Known(board.Model) ? MakerAndModel(board) : Unknown,
            Join(Known(bios?.Version) ? $"BIOS {bios!.Version!.Trim()}" + Date(bios.Date) : "")));

        AddAll(d.Disks, "\uEDA2", "Disk", x => x.Name,
            x => [x.Size > 0 ? Cleaner.FormatSize(x.Size.Value) : "", x.Media switch { 3 => "harddisk", 4 => "SSD", _ => "" },
                x.Bus switch { 7 => "USB", 11 => "SATA", 17 => "NVMe", _ => "" }]);

        AddAll(d.Windows, "\uE770", "Windows", w => w.Name?.Replace("Microsoft ", ""),
            w => [Known(w.Version) ? $"versjon {w.Version}" : "", w.Build > 0 ? $"build {w.Build}.{w.Revision ?? 0}" : "",
                w.SecureBoot switch { 1 => "sikker oppstart er på", 0 => "sikker oppstart er av", _ => "" }]);
        return parts;

        void AddAll<T>(List<T>? items, string icon, string kind, Func<T, string?> name, Func<T, string[]> details)
        {
            if (items is not { Count: > 0 }) { parts.Add(new(icon, kind, Unknown, "")); return; }
            foreach (var x in items) parts.Add(new(icon, kind, Known(name(x)) ? Tidy(name(x)!) : Unknown, Join(details(x))));
        }
    }

    static PcPart Memory(List<Ram> rams, int slots)
    {
        var total = rams.Sum(r => r.Size ?? 0);
        if (total == 0) total = SystemInfo.GetMemory().Total;
        var type = rams.Select(r => r.Type).Distinct().ToList() is [var t]
            ? t switch { 24 => "DDR3", 26 => "DDR4", 27 => "LPDDR", 28 => "LPDDR2", 29 => "LPDDR3", 30 => "LPDDR4", 34 => "DDR5", 35 => "LPDDR5", _ => "" } : "";
        var sticks = string.Join(" + ", rams.Where(r => r.Size > 0).GroupBy(r => r.Size!.Value).Select(g => $"{g.Count()} × {Size(g.Key)}"));
        var speed = rams.Min(r => r.Speed) ?? 0;
        return new("\uE964", "Minne (RAM)", total > 0 ? $"{Size(total)} {type}".Trim() : Unknown,
            Join(sticks, speed > 0 ? $"{speed} MT/s" : "", slots >= rams.Count && rams.Count > 0 ? $"{rams.Count} av {Count(slots, "plass", "plasser")} i bruk" : ""));
    }

    public static string ToText(IEnumerable<PcPart> parts)
    {
        var s = new StringBuilder();
        foreach (var p in parts) s.Append(p.Kind).Append(": ").Append(p.Name).AppendLine(p.Details.Length > 0 ? $" ({p.Details})" : "");
        return s.ToString().TrimEnd();
    }

    const string Unknown = "Ukjent";

    static bool IsVirtual(Gpu g) => g.Device is { } id && (id.StartsWith(@"ROOT\", StringComparison.OrdinalIgnoreCase) || id.StartsWith(@"SWD\", StringComparison.OrdinalIgnoreCase));

    /// <summary>Mange hovedkort leveres med fylltekst i stedet for navn.</summary>
    static bool Known(string? text) => !string.IsNullOrWhiteSpace(text)
        && !new[] { "System manufacturer", "System Product Name", "To be filled", "Default string", "Not Applicable", "O.E.M." }
            .Any(x => text.Contains(x, StringComparison.OrdinalIgnoreCase));

    static string MakerAndModel(Board b)
    {
        var model = Tidy(b.Model!);
        if (!Known(b.Maker)) return model;
        var maker = Tidy(b.Maker!);
        return model.StartsWith(maker.Split(' ')[0], StringComparison.OrdinalIgnoreCase) ? model : $"{maker} {model}";
    }

    static string Tidy(string text) => string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    static string Join(params string[] texts) => string.Join(", ", texts.Where(t => t.Length > 0));
    static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
    static string Size(long bytes) => bytes >= 1L << 30 ? $"{Math.Round(bytes / (double)(1L << 30), 1):0.#} GB" : Cleaner.FormatSize(bytes);
    static string Date(string? date) => DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
        ? $" fra {d.ToString("d. MMMM yyyy", Report.Norwegian)}" : "";
}
