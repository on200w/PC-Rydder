using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace PCRydder;

public record InstalledApp(string Name, string Description, string PackageFullName);

/// <summary>Forhåndsinstallerte apper som trygt kan fjernes. Apper som ikke står i listen, vises ikke.</summary>
public static class Apps
{
    public static readonly IReadOnlyDictionary<string, (string Name, string Description)> Known =
        new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase)
        {
            ["Clipchamp.Clipchamp"] = ("Clipchamp", "Videoredigering"),
            ["Microsoft.BingNews"] = ("Nyheter", "Nyheter fra MSN"),
            ["Microsoft.BingWeather"] = ("Vær", "Værmelding fra MSN"),
            ["Microsoft.BingSearch"] = ("Bing-søk", "Nettreff i Windows-søk"),
            ["Microsoft.Copilot"] = ("Copilot", "Microsofts AI-assistent"),
            ["Microsoft.549981C3F5F10"] = ("Cortana", "Taleassistent som ikke lenger er i bruk"),
            ["Microsoft.Edge.GameAssist"] = ("Edge Game Assist", "Nettleser oppå spill"),
            ["Microsoft.GamingApp"] = ("Xbox", "Trengs for Game Pass og spill fra Xbox-appen"),
            ["Microsoft.XboxGamingOverlay"] = ("Game Bar", "Opptak og ytelse i spill (Win + G)"),
            ["Microsoft.Getstarted"] = ("Tips", "Innføring i Windows"),
            ["Microsoft.M365Companions"] = ("Microsoft 365-følgeapper", "Kontakter, filer og kalender på oppgavelinjen"),
            ["Microsoft.MicrosoftOfficeHub"] = ("Microsoft 365 Copilot", "Startside for Office. Word og Excel påvirkes ikke"),
            ["Microsoft.MicrosoftSolitaireCollection"] = ("Solitaire Collection", "Kabal med reklame"),
            ["Microsoft.MicrosoftStickyNotes"] = ("Gule lapper", "Notater som ikke er synkronisert, blir borte"),
            ["Microsoft.MicrosoftJournal"] = ("Journal", "Notater med penn. Notatene kan bli borte"),
            ["Microsoft.MixedReality.Portal"] = ("Mixed Reality-portal", "For VR-briller som ikke lenger støttes"),
            ["Microsoft.Office.OneNote"] = ("OneNote for Windows 10", "Gammel utgave av OneNote"),
            ["Microsoft.OutlookForWindows"] = ("Outlook (ny)", "E-post og kalender. Outlook i Office påvirkes ikke"),
            ["Microsoft.People"] = ("Personer", "Gammel kontaktapp"),
            ["Microsoft.PowerAutomateDesktop"] = ("Power Automate", "Automatisering av oppgaver"),
            ["Microsoft.SkypeApp"] = ("Skype", "Tjenesten er lagt ned"),
            ["Microsoft.Todos"] = ("Microsoft To Do", "Oppgavelister"),
            ["Microsoft.Windows.DevHome"] = ("Dev Home", "For utviklere. Ikke lenger i bruk"),
            ["Microsoft.WindowsAlarms"] = ("Klokke", "Alarmer og tidtaker"),
            ["Microsoft.WindowsCamera"] = ("Kamera", "Kameraappen. Selve kameraet virker fortsatt"),
            ["microsoft.windowscommunicationsapps"] = ("E-post og kalender", "Gammel app, erstattet av Outlook"),
            ["Microsoft.WindowsFeedbackHub"] = ("Tilbakemeldingssenter", "Send tilbakemeldinger til Microsoft"),
            ["Microsoft.WindowsMaps"] = ("Kart", "Ikke lenger i bruk"),
            ["Microsoft.WindowsSoundRecorder"] = ("Lydopptaker", "Opptak kan bli borte. Kopier dem først"),
            ["Microsoft.YourPhone"] = ("Telefonkobling", "Meldinger og bilder fra mobilen"),
            ["Microsoft.ZuneMusic"] = ("Mediespiller", "Spiller musikk og video"),
            ["Microsoft.ZuneVideo"] = ("Filmer og TV", "Gammel videospiller"),
            ["MicrosoftCorporationII.MicrosoftFamily"] = ("Family Safety", "Foreldrekontroll"),
            ["MicrosoftCorporationII.QuickAssist"] = ("Hurtighjelp", "Fjernhjelp fra andre"),
            ["MicrosoftTeams"] = ("Teams (gammel)", "Gammel privatutgave av Teams"),
            ["MSTeams"] = ("Microsoft Teams", "Møter og meldinger"),
            ["king.com.CandyCrushSaga"] = ("Candy Crush Saga", "Spill"),
            ["king.com.CandyCrushSodaSaga"] = ("Candy Crush Soda Saga", "Spill"),
            ["7EE7776C.LinkedInforWindows"] = ("LinkedIn", "Snarvei til LinkedIn"),
            ["SpotifyAB.SpotifyMusic"] = ("Spotify", "Musikk"),
            ["4DF9E0F8.Netflix"] = ("Netflix", "Film og serier"),
            ["Disney.37853FC22B2CE"] = ("Disney+", "Film og serier"),
            ["AmazonVideo.PrimeVideo"] = ("Prime Video", "Film og serier"),
            ["BytedancePte.Ltd.TikTok"] = ("TikTok", "Korte videoer"),
        };

    record Package(string Name, string PackageFullName);

    public static List<InstalledApp> GetInstalled()
    {
        var r = PowerShell.Run("ConvertTo-Json -Compress @(Get-AppxPackage | Where-Object { -not $_.NonRemovable -and -not $_.IsFramework } | Select-Object Name, PackageFullName)");
        if (r.ExitCode != 0) throw new IOException(r.Error);
        return Filter(r.Output);
    }

    public static List<InstalledApp> Filter(string json) =>
        [.. (JsonSerializer.Deserialize<List<Package>>(json) ?? [])
            .Where(p => Known.ContainsKey(p.Name))
            .Select(p => new InstalledApp(Known[p.Name].Name, Known[p.Name].Description, p.PackageFullName))
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>Fjerner appen for denne brukeren. Returnerer feilmeldingen, eller null hvis det gikk bra.</summary>
    public static string? Remove(InstalledApp app)
    {
        var r = PowerShell.Run($"Remove-AppxPackage -Package '{app.PackageFullName.Replace("'", "''")}'");
        return r.ExitCode == 0 ? null : r.Error;
    }
}

public enum RestorePointResult { Created, TooRecent, Failed }

public static class RestorePoint
{
    /// <summary>Krever administrator. Windows lager normalt høyst ett punkt per døgn.</summary>
    public static (RestorePointResult Result, string Error) Create()
    {
        var r = PowerShell.Run("""
            $before = (Get-ComputerRestorePoint | Select-Object -Last 1).SequenceNumber
            Checkpoint-Computer -Description 'PC-Vaktmester' -RestorePointType MODIFY_SETTINGS -WarningAction SilentlyContinue
            if ((Get-ComputerRestorePoint | Select-Object -Last 1).SequenceNumber -eq $before) { exit 2 }
            """);
        return (r.ExitCode switch { 0 => RestorePointResult.Created, 2 => RestorePointResult.TooRecent, _ => RestorePointResult.Failed }, r.Error);
    }
}

public static class PowerShell
{
    public static readonly string Exe = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");

    /// <summary>Første feil stopper skriptet og gir ExitCode 1.</summary>
    public static string[] Arguments(string script)
    {
        script = "$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'; [Console]::OutputEncoding = [Text.Encoding]::UTF8\n" +
            "try {\n" + script + "\n} catch { [Console]::Out.Write($_.Exception.Message); exit 1 }";
        return ["-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script))];
    }

    /// <summary>Kjører et skript skjult og venter til det er ferdig. Avbrytes det, stoppes PowerShell.</summary>
    public static (int ExitCode, string Output, string Error) Run(string script, CancellationToken cancel = default)
    {
        cancel.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo(Exe, Arguments(script))
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        using var p = Process.Start(info)!;
        using var stop = cancel.Register(() =>
        {
            try { p.Kill(entireProcessTree: true); }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) { } // alt avsluttet
        });
        var output = p.StandardOutput.ReadToEnd().Trim('\uFEFF', '\r', '\n', ' ');
        p.WaitForExit();
        cancel.ThrowIfCancellationRequested();
        return p.ExitCode == 0 ? (0, output, "") : (p.ExitCode, "", output);
    }
}
