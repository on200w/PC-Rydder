using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PCRydder;

public record RepairStep(string Name, string File, string[] Arguments, Encoding? Encoding = null);

/// <summary>Consequence og Undo vises før brukeren bekrefter. Checks kjøres før og etter, for å se om reparasjonen hjalp.</summary>
public record Repair(Fix Id, string Icon, string Name, string Description, string Consequence, string Undo, RepairStep[] Steps, string[] Checks, bool NeedsRestart = false, string? Afterwards = null)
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
            ["systemfiler"], Afterwards: "Start PC-en på nytt hvis SFC reparerte filer."),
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
    ];

    /// <summary>Bare én reparasjon kan kjøre om gangen.</summary>
    public static Repair? Running { get; private set; }

    public static async Task<RepairResult> RunAsync(Repair repair, IProgress<(string Text, double? Percent)> progress, string? logFolder = null)
    {
        if (Running is not null) throw new InvalidOperationException("En annen reparasjon kjører allerede.");
        Running = repair;
        try
        {
            var log = new StringBuilder($"{repair.Name}, {DateTime.Now:yyyy-MM-dd HH:mm:ss}\r\n");
            var steps = new List<(string, int, string)>();
            foreach (var step in repair.Steps)
            {
                progress.Report((step.Name, null));
                log.Append($"\r\n> {Path.GetFileName(step.File)} {(step.File == PowerShell.Exe ? "(skript)" : string.Join(' ', step.Arguments))}\r\n");
                var last = "";
                int code;
                try
                {
                    code = await Task.Run(() => RunStep(step, line =>
                    {
                        if (Percent(line) is { } p) { progress.Report((step.Name, p)); return; }
                        log.Append(line).Append("\r\n");
                        last = line;
                    }));
                }
                catch (System.ComponentModel.Win32Exception e) { code = e.NativeErrorCode; last = e.Message; log.Append(last).Append("\r\n"); }
                log.Append($"Avslutningskode: {code}\r\n");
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
