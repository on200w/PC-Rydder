using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PCRydder;

public record RepairStep(string Name, string File, string[] Arguments, Encoding? Encoding = null);

/// <summary>Consequence og Undo vises før brukeren bekrefter. Checks kjøres før og etter, for å se om reparasjonen hjalp. WindowsLog er loggen Windows selv skriver imens.</summary>
public record Repair(Fix Id, string Icon, string Name, string Description, string Consequence, string Undo, RepairStep[] Steps, string[] Checks, bool NeedsRestart = false, string? Afterwards = null, string? WindowsLog = null)
{
    /// <summary>Alle reparasjonene krever administrator.</summary>
    public static bool Usable => MainWindow.IsAdmin;
}

public record RepairResult(List<(string Step, int ExitCode, string LastLine)> Steps, string? LogFile)
{
    public bool Ok => Steps.All(s => s.ExitCode == 0);
}

public static class Repairs
{
    static string System32(string file) => Path.Combine(Environment.SystemDirectory, file);
    static readonly string SystemDrive = Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\');

    public static readonly Repair[] All =
    [
        new(Fix.RepairSystem, "\uE90F", "Reparer systemfiler", "Finner og reparerer skadede Windows-filer med DISM og SFC.",
            "Tar ofte 15–60 minutter og trenger internett. Dine egne filer påvirkes ikke.", "Kan ikke angres.",
            [new("Reparerer Windows-bildet (DISM)", System32("dism.exe"), ["/Online", "/Cleanup-Image", "/RestoreHealth"]),
             new("Kontrollerer systemfiler (SFC)", System32("sfc.exe"), ["/scannow"], Encoding.Unicode)],
            ["systemfiler"], Afterwards: "Start PC-en på nytt hvis SFC reparerte filer.",
            WindowsLog: Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Logs", "CBS", "CBS.log")),
        new(Fix.RepairDisk, "\uEDA2", "Sjekk Windows-disken", "Leter etter feil i filsystemet mens Windows kjører.",
            "Kan ta noen minutter. Enkle feil rettes med en gang. Andre feil må rettes ved omstart, og det får du beskjed om.", "Rettede feil kan ikke angres.",
            [new("Sjekker " + SystemDrive, System32("chkdsk.exe"), [SystemDrive, "/scan"])], ["disk"]),
        new(Fix.ClearUpdateCache, "\uE895", "Slett nedlastede oppdateringsfiler", "Hjelper når samme Windows-oppdatering feiler flere ganger.",
            "Windows Update stopper et øyeblikk, og oppdateringer som ikke er installert, må lastes ned på nytt. Installerte oppdateringer påvirkes ikke.", "Kan ikke angres.",
            [new("Sletter nedlastede oppdateringer", PowerShell.Exe, PowerShell.Arguments("""
                $running = Get-Service wuauserv, BITS | Where-Object Status -eq Running
                try {
                    Stop-Service BITS, wuauserv -Force
                    Get-ChildItem -LiteralPath "$env:SystemRoot\SoftwareDistribution\Download" -Force | Remove-Item -Recurse -Force
                } finally { $running | Start-Service }
                'Filene er slettet.'
                """), Encoding.UTF8)],
            ["oppdatering"], Afterwards: "Gå til Windows Update og prøv på nytt. Helsesjekken viser den gamle feilen til oppdateringen er installert."),
        new(Fix.FlushDns, "\uE774", "Tøm DNS-buffer", "Hjelper når enkelte nettsider ikke vil laste.",
            "Første besøk på en nettside kan gå litt tregere.", "Trenger ikke angres. Windows bygger opp bufferen igjen.",
            [new("Tømmer DNS-bufferen", System32("ipconfig.exe"), ["/flushdns"])], ["nettverk"]),
        new(Fix.ResetWinsock, "\uE839", "Tilbakestill nettverkskomponenter", "Setter Winsock til standard når nettverket er tilkoblet, men ikke virker.",
            "PC-en må startes på nytt etterpå. VPN, brannmur og lignende programmer må kanskje installeres på nytt.", "Kan ikke angres.",
            [new("Tilbakestiller Winsock", System32("netsh.exe"), ["winsock", "reset"])], ["nettverk"], NeedsRestart: true),
        new(Fix.ClearPrintQueue, "\uE749", "Tøm utskriftskøen", "Hjelper når en utskrift har satt seg fast, eller skriveren ikke svarer.",
            "Alle utskrifter som venter på denne PC-en, slettes, uansett hvilken skriver de skal til. Du må skrive dem ut på nytt.", "Kan ikke angres.",
            [new("Tømmer utskriftskøen", PowerShell.Exe, Restart("Spooler", "Spooler", """
                $folder = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Print\Printers').DefaultSpoolDirectory
                Get-ChildItem -LiteralPath $folder -File -Force | Where-Object Extension -in '.spl', '.shd' | Remove-Item -Force
                """, "Utskriftskøen er tømt."), Encoding.UTF8)],
            [], Afterwards: "Prøv å skrive ut på nytt. Virker det fortsatt ikke, slå skriveren av og på, og start PC-en på nytt."),
        new(Fix.RestartAudio, "\uE767", "Start lyden på nytt", "Hjelper når lyden er borte eller hakker.",
            "Lyden blir borte et øyeblikk. Programmer som spiller av eller tar opp lyd, må kanskje startes på nytt.", "Trenger ikke angres.",
            [new("Starter lydtjenestene på nytt", PowerShell.Exe, Restart("AudioEndpointBuilder", "Audiosrv", "", "Lydtjenestene er startet på nytt."), Encoding.UTF8)],
            [], Afterwards: "Er lyden fortsatt borte, sjekk at riktig høyttaler er valgt i lydinnstillingene, og start PC-en på nytt."),
        new(Fix.RestartBluetooth, "\uE702", "Start Bluetooth på nytt", "Hjelper når en Bluetooth-enhet ikke vil koble til.",
            "Trådløs mus, tastatur og hodetelefoner som bruker Bluetooth, kan miste kontakten et øyeblikk. Enhetene er fortsatt paret.", "Trenger ikke angres.",
            [new("Starter Bluetooth-tjenesten på nytt", PowerShell.Exe, Restart("bthserv", "bthserv", "", "Bluetooth-tjenesten er startet på nytt."), Encoding.UTF8)],
            [], Afterwards: "Slå enheten av og på. Virker den fortsatt ikke, fjern den i Bluetooth-innstillingene og par den på nytt."),
    ];

    /// <summary>Stopper en tjeneste, kjører whileStopped og starter start igjen, også hvis noe feiler. Er tjenesten deaktivert, endres ingenting.</summary>
    static string[] Restart(string stop, string start, string whileStopped, string done) => PowerShell.Arguments($$"""
        $off = Get-Service {{stop}}, {{start}} | Where-Object StartType -eq Disabled | Select-Object -First 1
        if ($off) { throw "Tjenesten «$($off.DisplayName)» er deaktivert. Slå den på under Tjenester i Windows og prøv igjen." }
        $service = Get-Service {{stop}}
        $names = @('{{start}}') + @($service.DependentServices | Where-Object Status -eq Running | ForEach-Object Name)
        try {
            Stop-Service {{stop}} -Force -NoWait
            $service.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30))
            {{whileStopped}}
        } finally { Start-Service $names }
        '{{done}}'
        """);

    /// <summary>Bare én reparasjon kan kjøre om gangen.</summary>
    public static Repair? Running { get; private set; }

    public static async Task<RepairResult> RunAsync(Repair repair, IProgress<(string Text, double? Percent)> progress, string? logFolder = null, IProgress<string>? output = null)
    {
        if (Running is not null) throw new InvalidOperationException("En annen reparasjon kjører allerede.");
        Running = repair;
        try
        {
            var log = new StringBuilder($"{repair.Name}, {DateTime.Now:yyyy-MM-dd HH:mm:ss}\r\n");
            var steps = new List<(string, int, string)>();
            void Write(string line)
            {
                log.Append(line).Append("\r\n");
                output?.Report(line);
            }
            foreach (var step in repair.Steps)
            {
                progress.Report((step.Name, null));
                log.Append("\r\n");
                Write($"> {Path.GetFileName(step.File)} {(step.File == PowerShell.Exe ? "(skript)" : string.Join(' ', step.Arguments))}");
                var last = "";
                int code;
                try
                {
                    code = await Task.Run(() => RunStep(step, line =>
                    {
                        if (Percent(line) is { } p) { progress.Report((step.Name, p)); return; }
                        Write(line);
                        last = line;
                    }));
                }
                catch (System.ComponentModel.Win32Exception e) { code = e.NativeErrorCode; last = e.Message; Write(last); }
                Write($"Avslutningskode: {code}");
                steps.Add((step.Name, code, last));
            }
            return new(steps, SaveLog(repair, log.ToString(), logFolder ?? Path.Combine(AppData.Folder, "logger")));
        }
        finally { Running = null; }
    }

    static string? SaveLog(Repair repair, string text, string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, $"{DateTime.Now:yyyyMMdd-HHmmss}-{repair.Id}.txt");
            File.WriteAllText(file, text);
            return file;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    static int RunStep(RepairStep step, Action<string> line)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var info = new ProcessStartInfo(step.File, step.Arguments)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            StandardOutputEncoding = step.Encoding ?? Encoding.GetEncoding(CultureInfo.InstalledUICulture.TextInfo.OEMCodePage),
        };
        using var p = Process.Start(info)!;
        // Fremdriften oppdateres med \r på samme linje, og det regnes også som linjeskift her
        while (p.StandardOutput.ReadLine() is { } text)
            if (text.Trim('\0', ' ', '\uFEFF') is { Length: > 0 } t) line(t);
        p.WaitForExit();
        return p.ExitCode;
    }

    /// <summary>Leser prosenten fra fremdriftslinjer som «[=== 42.0% ===]» og «Verification 42% complete.»</summary>
    public static double? Percent(string line) =>
        Regex.Match(line, @"(?<![\d.,])(\d{1,3})(?:[.,]\d+)?\s?%") is { Success: true } m && int.Parse(m.Groups[1].Value) is <= 100 and var p ? p : null;
}

/// <summary>Leser det som blir lagt til i en loggfil mens et annet program skriver i den.</summary>
public class LogTail
{
    const int Max = 1 << 16; // skrives det mer enn dette mellom hver lesing, hoppes det over det eldste
    readonly string file;
    long position;

    public LogTail(string file)
    {
        this.file = file;
        try { position = new FileInfo(file).Length; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // finnes ikke ennå
    }

    /// <summary>Bare hele linjer returneres. Resten kommer neste gang.</summary>
    public string[] Read()
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length < position) position = 0; // Windows har begynt på en ny fil
            var skipped = stream.Length - position > Max;
            if (skipped) position = stream.Length - Max;
            stream.Position = position;
            var buffer = new byte[Max];
            var count = stream.ReadAtLeast(buffer, Max, throwOnEndOfStream: false);
            var end = Array.LastIndexOf(buffer, (byte)'\n', Math.Max(0, count - 1), count) + 1;
            position += end;
            var lines = Encoding.UTF8.GetString(buffer, 0, end).Split('\n').Select(Shorten).Where(l => l != "");
            return [.. skipped ? lines.Skip(1) : lines]; // den første kan være kuttet
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>«2026-12-23 06:41:16, Info       CBS    Tekst» blir «06:41:16  Tekst». Feil og advarsler beholder merket.</summary>
    public static string Shorten(string line) =>
        Regex.Replace(line.Trim('\r', ' ', '\uFEFF'), @"^\d{4}-\d\d-\d\d (\d\d:\d\d:\d\d), (?:Info|(\w+)) +(?:[A-Z]{3,4} +)?", m => $"{m.Groups[1].Value}  {(m.Groups[2].Success ? m.Groups[2].Value + ": " : "")}");
}
