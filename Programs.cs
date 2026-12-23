using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace PCRydder;

/// <summary>Et installert program som har en nyere versjon i winget.</summary>
public record ProgramUpdate(string Name, string Id, string Installed, string Available);

public enum UpdateOutcome { Updated, NeedsRestart, Failed }

/// <summary>Oppdaterer vanlige programmer med Windows Package Manager (winget). Apper fra Microsoft Store er ikke med, for Store oppdaterer dem selv.</summary>
public static class Programs
{
    const char Cut = '…';

    // Installasjonsassistenten kan sette i gang en stor Windows-oppgradering, og winget kan ikke trygt bytte ut seg selv mens den kjører
    static readonly HashSet<string> Hidden = new(StringComparer.OrdinalIgnoreCase) { "Microsoft.WindowsInstallationAssistant", "Microsoft.AppInstaller" };

    // Hele stien, slik at en fil med samme navn i mappen appen ligger i, aldri kan bli startet i stedet
    static readonly string Exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");

    /// <summary>Navnet på programmet som oppdateres nå.</summary>
    public static string? Running { get; private set; }

    public static async Task<List<ProgramUpdate>> FindAsync(CancellationToken cancel)
    {
        var (code, output) = await RunAsync(["upgrade", "--source", "winget", "--disable-interactivity"], cancel);
        var found = Parse(output);
        if (found.Count == 0 && code is not (0 or NoneFound or NotApplicable)) throw new IOException(Explain(code));

        // winget korter ned lange navn når listen er bred. Et søk på ett program gir plass til hele navnet.
        using var limit = new SemaphoreSlim(3);
        var full = await Task.WhenAll(found.Select(async p =>
        {
            if (!p.Id.Contains(Cut) && !p.Name.Contains(Cut)) return p;
            await limit.WaitAsync(cancel);
            try
            {
                string[] exact = p.Id.Contains(Cut) ? [] : ["--exact"];
                var hit = p;
                for (var i = 0; i < 2 && hit == p; i++) // ett mislykket oppslag skal ikke skjule et program
                    hit = Complete(p, Parse((await RunAsync(["list", "--id", p.Id.TrimEnd(Cut), .. exact, "--source", "winget", "--disable-interactivity"], cancel)).Output));
                return hit;
            }
            finally { limit.Release(); }
        }));
        // Uten hele ID-en kan vi ikke være sikre på at riktig program oppdateres
        return [.. full.Where(p => !p.Id.Contains(Cut) && !Hidden.Contains(p.Id)).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Fyller inn hele navnet og ID-en, men bare når det er ett mulig treff.</summary>
    public static ProgramUpdate Complete(ProgramUpdate cut, List<ProgramUpdate> candidates)
    {
        static bool Fits(string shortText, string fullText) =>
            shortText.EndsWith(Cut) ? fullText.StartsWith(shortText.TrimEnd(Cut), StringComparison.Ordinal) : fullText == shortText;
        var hits = candidates.Where(c => !c.Id.Contains(Cut) && Fits(cut.Id, c.Id) && c.Installed == cut.Installed).ToList();
        if (hits.Select(h => h.Id).Distinct().Count() != 1) return cut;
        var names = hits.Select(h => h.Name).Where(n => Fits(cut.Name, n)).Distinct().ToList();
        return cut with { Id = hits[0].Id, Name = names.Count == 1 ? names[0] : cut.Name };
    }

    /// <summary>Leser tabellene fra winget. Overskriftene kan være oversatt, så bare plasseringen brukes.</summary>
    public static List<ProgramUpdate> Parse(string output)
    {
        var list = new List<ProgramUpdate>();
        var previous = "";
        int[]? columns = null;
        // Fremdriften skrives på samme linje med \r, så bare det siste teller
        foreach (var line in output.Split('\n').Select(l => l.TrimEnd('\r', ' ')).Select(l => l[(l.LastIndexOf('\r') + 1)..]))
        {
            if (line.Length > 10 && line.All(c => c == '-')) columns = Columns(previous);
            else if (columns is not null)
            {
                if (Split(line, columns) is [var name, var id, var installed, var available, ..]
                    && name != "" && id != "" && !id.Contains(' ') && installed != "" && available != "" && !available.Contains(' '))
                    list.Add(new(name, id, installed, available));
                else columns = null; // tabellen er slutt
            }
            previous = line;
        }
        return [.. list.DistinctBy(p => (p.Id, p.Installed))];
    }

    static int[]? Columns(string header)
    {
        var starts = Enumerable.Range(0, header.Length).Where(i => header[i] != ' ' && (i == 0 || header[i - 1] == ' ')).ToArray();
        return starts.Length >= 4 ? starts : null;
    }

    static List<string>? Split(string line, int[] columns)
    {
        // Kinesiske, japanske og koreanske tegn tar to plasser i tabellen
        var cells = columns.Select(_ => new StringBuilder()).ToList();
        var position = 0;
        foreach (var rune in line.EnumerateRunes())
        {
            var column = Array.FindLastIndex(columns, c => c <= position);
            // Et tegn rett foran en kolonne skal være mellomrom, ellers er dette ikke en rad i tabellen
            if (columns.Contains(position + 1) && rune.Value != ' ') return null;
            cells[column].Append(rune);
            position += Width(rune);
        }
        return [.. cells.Select(c => c.ToString().Trim())];
    }

    static int Width(Rune r) =>
        Rune.GetUnicodeCategory(r) is UnicodeCategory.NonSpacingMark or UnicodeCategory.Format ? 0
        : r.Value is >= 0x1100 and <= 0x115F or >= 0x2E80 and <= 0xA4CF or >= 0xAC00 and <= 0xD7A3 or >= 0xF900 and <= 0xFAFF or >= 0xFE30 and <= 0xFE6F or >= 0xFF00 and <= 0xFF60 or >= 0x1F300 and <= 0x1FAFF ? 2 : 1;

    /// <summary>Oppdaterer ett program uten spørsmål. Windows spør selv om tillatelse når installasjonen trenger administrator.</summary>
    public static async Task<(UpdateOutcome Outcome, string Text)> UpdateAsync(ProgramUpdate program)
    {
        if (Running is not null) throw new InvalidOperationException("En annen oppdatering kjører allerede.");
        Running = program.Name;
        try
        {
            var (code, _) = await RunAsync(["upgrade", "--id", program.Id, "--exact", "--source", "winget", "--silent",
                "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity"], default);
            return code switch
            {
                0 => (UpdateOutcome.Updated, ""),
                unchecked((int)0x8A150109) or unchecked((int)0x8A15010B) => (UpdateOutcome.NeedsRestart, ""),
                _ => (UpdateOutcome.Failed, Explain(code)),
            };
        }
        finally { Running = null; }
    }

    const int NoneFound = unchecked((int)0x8A150014), NotApplicable = unchecked((int)0x8A15002B);

    public static string Explain(int code) => unchecked((uint)code) switch
    {
        0x8A150101 or 0x8A150103 or 0x8A150111 => "Programmet er i bruk. Lukk det og prøv igjen.",
        0x8A150102 => "En annen installasjon pågår. Prøv igjen når den er ferdig.",
        0x8A150105 => "Det er ikke nok ledig plass.",
        0x8A150107 or 0x8A150008 => "Nedlastingen feilet. Sjekk nettet og prøv igjen.",
        0x8A15010A => "PC-en må startes på nytt først.",
        0x8A15010C or 0x800704C7 => "Installasjonen ble avbrutt.",
        0x8A15010F => "Organisasjonen din tillater ikke dette.",
        0x8A150011 => "Filen stemte ikke med kontrollsummen, så den ble ikke installert. Prøv igjen senere.",
        0x8A150056 => "Kan ikke oppdateres mens PC-Vaktmester kjører som administrator. Start appen på vanlig måte og prøv igjen.",
        0x8A150014 or 0x8A15002B => "Den nye versjonen passer ikke til installasjonen din. Oppdater fra programmet selv.",
        _ => $"Installasjonen feilet (kode 0x{code:X8}). Prøv å oppdatere fra programmet selv.",
    };

    static async Task<(int Code, string Output)> RunAsync(string[] arguments, CancellationToken cancel)
    {
        var info = new ProcessStartInfo(Exe, arguments)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        Process p;
        try { p = Process.Start(info)!; }
        catch (Win32Exception) { throw new IOException("Fant ikke winget. Installer «Appinstallasjonsprogram» fra Microsoft Store."); }
        using (p)
        {
            try
            {
                var output = await p.StandardOutput.ReadToEndAsync(cancel);
                await p.WaitForExitAsync(cancel);
                return (p.ExitCode, output);
            }
            catch (OperationCanceledException)
            {
                try { p.Kill(entireProcessTree: true); }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception or AggregateException) { } // alt avsluttet
                throw;
            }
        }
    }
}
