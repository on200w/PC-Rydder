using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;

namespace PCRydder;

/// <summary>Kontrollene i helsesjekken. De leser bare, og endrer aldri noe. Tolkningen er skilt ut slik at den kan testes.</summary>
public static class Checks
{
    public const int Days = 30;

    static readonly Dictionary<string, string> ServiceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["wuauserv"] = "Windows Update", ["BITS"] = "Bakgrunnsoverføring (BITS)", ["TrustedInstaller"] = "Installasjon av Windows-moduler",
        ["CryptSvc"] = "Kryptografiske tjenester", ["EventLog"] = "Hendelseslogg", ["Winmgmt"] = "Windows Management Instrumentation",
        ["BFE"] = "Grunnleggende filtreringsmotor", ["mpssvc"] = "Windows-brannmur", ["Dhcp"] = "DHCP-klient", ["Dnscache"] = "DNS-klient",
        ["Schedule"] = "Oppgaveplanlegging",
    };

    public static readonly Check[] All =
    [
        new("diskplass", "Diskplass", _ => Done(Space(SystemInfo.GetDisks(), Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\')))),
        new("versjon", "Windows-versjon", _ => Done(ReadVersion())),
        new("aktivering", "Windows-aktivering", c => Done(ReadActivation(c))),
        new("virus", "Virusbeskyttelse", c => Done(ReadAntivirus(c))),
        new("brannmur", "Brannmur", _ => Done(Firewall(ReadHealth(FirewallProvider)))),
        new("secureboot", "Secure Boot", _ => Done(ReadSecureBoot())),
        new("kryptering", "Kryptering", c => Done(ReadEncryption(c))),
        new("fjernstyring", "Svindelsjekk", _ => Done(RemoteControl(ReadInstalled(), ReadRemoteTools()))),
        new("oppdatering", "Windows Update", c => Done(ReadUpdates(c))),
        new("systemfiler", "Systemfiler", c => Done(ReadSystemFiles(c))),
        new("hendelser", "Krasj og feil", c => Done(Events(ReadEvents(c)))),
        new("tjenester", "Viktige tjenester", c => Done(Services(Query<ServiceState>(
            $"Get-Service -Name {string.Join(",", ServiceNames.Keys)} -ErrorAction SilentlyContinue | Select-Object Name, @{{n='Start';e={{[int]$_.StartType}}}}, @{{n='Status';e={{[int]$_.Status}}}}", c)))),
        new("enheter", "Enheter og drivere", c => Done(Devices(Query<Device>(
            "Get-CimInstance Win32_PnPEntity -Filter 'ConfigManagerErrorCode <> 0' | Select-Object Name, DeviceID, @{n='Code';e={[int]$_.ConfigManagerErrorCode}}", c)))),
        new("disk", "Diskhelse", c => Done(Disks(Query<PhysicalDisk>(
            "Get-CimInstance -Namespace root/microsoft/windows/storage -ClassName MSFT_PhysicalDisk | Select-Object FriendlyName, @{n='Health';e={[int]$_.HealthStatus}}", c)))),
        new("maskinvare", "Minne og batteri", c => Done(ReadHardware(c))),
        new("nettverk", "Nettverk", ReadNetworkAsync),
    ];

    static Task<IReadOnlyList<Finding>> Done(IReadOnlyList<Finding> f) => Task.FromResult(f);

    /// <summary>Kjører en spørring i PowerShell og leser svaret som en liste.</summary>
    static List<T> Query<T>(string script, CancellationToken cancel)
    {
        var r = PowerShell.Run($"ConvertTo-Json -Compress -Depth 3 @({script})", cancel);
        return r.ExitCode == 0 ? JsonSerializer.Deserialize<List<T>>(r.Output) ?? [] : throw new IOException(r.Error);
    }

    static string Date(DateTime t) => t.ToString("d. MMMM", Report.Norwegian);

    // Diskplass

    public static List<Finding> Space(List<DiskInfo> disks, string systemDrive)
    {
        const long GB = 1L << 30;
        var list = new List<Finding>();
        foreach (var d in disks.Where(d => d.Total > 0))
        {
            var free = 100 - d.UsedPercent;
            var system = d.Name.Contains($"({systemDrive})", StringComparison.OrdinalIgnoreCase);
            var id = "plass:" + d.Name;
            if (system && d.Free < 5 * GB)
                list.Add(new(id, $"Windows-disken er full: {d.Name}", "Windows kan bli ustabilt og klarer trolig ikke å installere oppdateringer. Frigjør plass nå.", Severity.Critical, d.Text, Fix.FreeSpace));
            else if (system && free < 10 && d.Free < 50 * GB)
                list.Add(new(id, $"Lite plass på Windows-disken: {d.Name}", "Oppdateringer kan feile når det er lite plass.", Severity.Warning, d.Text, Fix.FreeSpace));
            else if (system && free < 10)
                list.Add(new(id, $"Windows-disken begynner å bli full: {d.Name}", "Det er nok plass til oppdateringer nå, men rydd gjerne litt.", Severity.Info, d.Text, Fix.FreeSpace));
            else if (free < 5)
                list.Add(new(id, $"{d.Name} er nesten full", "Det påvirker ikke Windows, men du får snart ikke lagret mer her.", Severity.Info, d.Text, Fix.FreeSpace));
        }
        if (disks.Count == 0) list.Add(new("plass-ukjent", "Diskplass: kunne ikke sjekkes", "Fant ingen disker å lese.", Severity.Unknown));
        else if (list.Count == 0) list.Add(new("plass", "God diskplass", "Det er nok ledig plass på diskene.", Severity.Ok, string.Join("\n", disks.Select(d => $"{d.Name}: {d.Text}"))));
        return list;
    }

    // Windows-versjon

    // Siste dag med sikkerhetsoppdateringer: Home/Pro og Enterprise/Education
    static readonly Dictionary<int, (string Name, DateTime Home, DateTime Enterprise)> Support = new()
    {
        [22000] = ("21H2", new(2023, 10, 10), new(2024, 10, 8)),
        [22621] = ("22H2", new(2024, 10, 8), new(2025, 10, 14)),
        [22631] = ("23H2", new(2025, 11, 11), new(2026, 11, 10)),
        [26100] = ("24H2", new(2026, 10, 13), new(2027, 10, 12)),
        [26200] = ("25H2", new(2027, 10, 12), new(2028, 10, 10)),
    };

    static List<Finding> ReadVersion()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        return Version(Environment.OSVersion.Version.Build, k?.GetValue("UBR") as int? ?? 0, k?.GetValue("EditionID") as string ?? "", DateTime.Today);
    }

    public static List<Finding> Version(int build, int revision, string edition, DateTime today)
    {
        var details = $"Build {build}.{revision}, {edition}";
        // LTSC-utgaver har egne datoer, og nyere versjoner kjenner vi ikke
        if (edition.EndsWith('S') || !Support.TryGetValue(build, out var v))
            return [new("versjon", "Windows-versjon er lest", "PC-Vaktmester kjenner ikke sluttdatoen for denne versjonen.", Severity.Info, details)];
        var end = edition.StartsWith("Enterprise") || edition.StartsWith("Education") ? v.Enterprise : v.Home;
        var date = end.ToString("d. MMMM yyyy", Report.Norwegian);
        if (today > end)
            return [new("versjon-utgått", $"Windows 11 {v.Name} får ikke lenger sikkerhetsoppdateringer", $"Støtten tok slutt {date}. Oppgrader til en nyere versjon i Windows Update.", Severity.Critical, details, Fix.WindowsUpdate)];
        if (today > end.AddDays(-60))
            return [new("versjon-utgår", $"Windows 11 {v.Name} mister snart støtten", $"Du får sikkerhetsoppdateringer til {date}. Oppgrader før det.", Severity.Warning, details, Fix.WindowsUpdate)];
        return [new("versjon", $"Windows 11 {v.Name} er støttet", $"Du får sikkerhetsoppdateringer til {date}.", Severity.Ok, details)];
    }

    // Aktivering

    /// <summary>Status er LicenseStatus fra Windows, eller null når ingen nøkkel er installert. BoardKey beskriver nøkkelen i hovedkortet, for eksempel «[4.0] Core OEM:DM». Null når den ikke finnes, tom når den ikke kunne leses.</summary>
    public record License(int? Status, long Reason, string? BoardKey);

    /// <summary>State: 0 = gyldig lisens.</summary>
    [DllImport("slwga.dll")]
    static extern int SLIsGenuineLocal(in Guid application, out int state, nint reserved);

    // Når flere spør samtidig, kan Windows svare tomt eller «Ingen tilgang». Derfor prøves det på nytt, ellers kunne en gyldig lisens sett ut til å mangle.
    // Selve nøkkelen hentes aldri ut av PowerShell, bare utgaven den gjelder for. ESU-lisenser er tillegg og sier ikke om Windows er aktivert.
    static List<Finding> ReadActivation(CancellationToken cancel)
    {
        var license = Query<License>("""
            & {
                $app = "ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f'"
                foreach ($try in 1..4) {
                    $p = Get-CimInstance SoftwareLicensingProduct -Filter "$app AND PartialProductKey IS NOT NULL" -ErrorAction SilentlyContinue |
                        Where-Object { -not $_.LicenseIsAddon } | Sort-Object { $_.LicenseStatus -ne 1 } | Select-Object -First 1
                    if ($p) { break }
                    Start-Sleep -Milliseconds 700
                }
                $board = $null
                if (-not $p -or $p.LicenseStatus -ne 1) {
                    $board = ''
                    foreach ($try in 1..5) {
                        try {
                            $s = Get-CimInstance SoftwareLicensingService
                            $board = if ($s.OA3xOriginalProductKey) { [string]$s.OA3xOriginalProductKeyDescription } else { $null }
                            break
                        } catch { Start-Sleep -Milliseconds 700 }
                    }
                }
                [pscustomobject]@{
                    Status = $(if ($p) { [int]$p.LicenseStatus } else { $null })
                    Reason = $(if ($p) { [long]$p.LicenseStatusReason } else { 0 })
                    BoardKey = $board
                }
            }
            """, cancel).Single();
        // Fant spørringen ingen lisens, må Windows selv være enig før vi sier at den mangler
        if (license.Status is null && (SLIsGenuineLocal(new("55c92734-d682-4d71-983e-d6ec3f16059f"), out var state, 0) != 0 || state == 0))
            throw new IOException("Windows svarte ikke på spørsmålet om lisens. Ta helsesjekken på nytt om litt.");
        using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        return Activation(license, k?.GetValue("EditionID") as string ?? "");
    }

    public static List<Finding> Activation(License license, string edition)
    {
        if (license.Status == 1) return [new("aktivering", "Windows er aktivert", "Lisensen er gyldig.", Severity.Ok)];
        if (license.Status is < 0 or > 6)
            return [new("aktivering-ukjent", "Windows-aktivering: ukjent tilstand", "Windows ga et svar PC-Vaktmester ikke kjenner.", Severity.Unknown, $"Status {license.Status}", Fix.Activation)];

        var why = license.Reason switch
        {
            0xC004F213 or 0xC004F00F => "Det skjer ofte etter bytte av hovedkort. Velg «Feilsøk» på aktiveringssiden og logg på med Microsoft-kontoen lisensen hører til.",
            0xC004C008 => "Nøkkelen er trolig brukt på for mange PC-er. Har du flyttet den fra en annen PC, kan feilsøkingen på aktiveringssiden hjelpe.",
            0xC004C003 => "Microsoft har sperret nøkkelen. Kontakt den du kjøpte den av.",
            0xC004F074 => "Nøkkelen hører til en jobb eller skole, og Windows får ikke kontakt med serveren deres. Koble til nettverket der, eller spør IT-avdelingen.",
            _ when license.Status is null => "Det er ikke lagt inn noen produktnøkkel.",
            _ => "Åpne aktiveringssiden for å se hva som mangler.",
        };
        // Nøkkelen i hovedkortet er den mest nyttige opplysningen når den finnes
        if (license.BoardKey is { Length: > 0 })
        {
            var board = Regex.Match(license.BoardKey, @"\]\s*(\w+)").Groups[1].Value;
            why = board != "" && edition != "" && !board.Equals(edition, StringComparison.OrdinalIgnoreCase)
                ? $"PC-en ble levert med lisens for {EditionName(board)}, men {EditionName(edition)} er installert. Derfor virker ikke lisensen."
                : "PC-en ble levert med en Windows-lisens som ligger i hovedkortet. Velg «Feilsøk» på aktiveringssiden for å ta den i bruk.";
        }
        var details = (license.Status is { } s ? $"Status {s}" : "Ingen produktnøkkel") + (license.Reason != 0 ? $", kode 0x{license.Reason:X8}" : "")
            + license.BoardKey switch { null => "\nIngen nøkkel funnet i hovedkortet", "" => "", _ => "\nNøkkel funnet i hovedkortet" };
        return license.Status is 2 or 3 or 6
            ? [new("aktivering-frist", "Windows må aktiveres snart", why, Severity.Info, details, Fix.Activation)]
            : [new("aktivering-mangler", "Windows er ikke aktivert", why, Severity.Warning, details, Fix.Activation)];
    }

    static string EditionName(string edition) => edition switch
    {
        "Core" => "Windows Home", "CoreSingleLanguage" => "Windows Home Single Language", "Professional" => "Windows Pro", _ => "Windows " + edition,
    };

    // Sikkerhet

    /// <summary>Samlet vurdering fra Windows Sikkerhet. Regner også med programmer fra andre enn Microsoft.</summary>
    public enum Health { Good, NotMonitored, Poor, Snoozed, Unavailable }

    const int FirewallProvider = 1, AntivirusProvider = 4;

    [DllImport("wscapi.dll")]
    static extern int WscGetSecurityProviderHealth(int providers, out int health);

    static Health ReadHealth(int provider)
    {
        try { return WscGetSecurityProviderHealth(provider, out var h) == 0 && h is >= 0 and <= 3 ? (Health)h : Health.Unavailable; }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return Health.Unavailable; } // finnes ikke på Windows Server
    }

    /// <summary>Tilstanden til Microsoft Defender. Age er alderen på virusdefinisjonene i dager. Null betyr at Windows ikke svarte.</summary>
    public record Defender(bool? RealTime, long? Age, bool? Tamper);
    /// <summary>Others er virusprogrammer fra andre enn Microsoft.</summary>
    public record Protection(string[] Others, Defender? Defender);

    static List<Finding> ReadAntivirus(CancellationToken cancel) => Antivirus(ReadHealth(AntivirusProvider), Query<Protection>("""
        & {
            $d = Get-CimInstance MSFT_MpComputerStatus -Namespace root/Microsoft/Windows/Defender -ErrorAction SilentlyContinue
            [pscustomobject]@{
                Others = @(Get-CimInstance AntiVirusProduct -Namespace root/SecurityCenter2 -ErrorAction SilentlyContinue |
                    Where-Object { $_.displayName -notlike '*Defender*' } | ForEach-Object { [string]$_.displayName } | Sort-Object -Unique)
                Defender = $(if ($d) { [pscustomobject]@{ RealTime = $d.RealTimeProtectionEnabled; Age = $d.AntivirusSignatureAge; Tamper = $d.IsTamperProtected } } else { $null })
            }
        }
        """, cancel).Single());

    public static List<Finding> Antivirus(Health health, Protection p)
    {
        const int OldAfter = 7;
        var defender = p.Defender?.RealTime == true;
        var details = string.Join("\n", new[]
        {
            p.Others.Length > 0 ? "Andre virusprogrammer: " + string.Join(", ", p.Others) : null,
            p.Defender?.RealTime is { } on ? $"Microsoft Defender: {(on ? "på" : "av")}" : null,
            defender && p.Defender!.Age is >= 0 and < 10000 ? $"Virusdefinisjonene er {(p.Defender.Age == 1 ? "1 dag" : $"{p.Defender.Age} dager")} gamle" : null,
        }.OfType<string>());

        if (defender && p.Defender!.Age > OldAfter)
            return [new("virus-gammel", "Virusbeskyttelsen er utdatert", "Den kjenner ikke igjen de nyeste truslene. Se etter oppdateringer under «Virus- og trusselbeskyttelse».", Severity.Warning, details, Fix.Antivirus)];
        // Defender kan svare for seg selv når Windows Sikkerhet ikke gjør det
        if (health == Health.Good || (defender && (health is Health.NotMonitored or Health.Unavailable)))
        {
            var list = new List<Finding> { new("virus", "Virusbeskyttelsen er på", "Windows melder at PC-en er beskyttet mot virus.", Severity.Ok, details) };
            if (defender && p.Defender!.Tamper == false)
                list.Add(new("virus-manipulering", "Manipuleringsbeskyttelse er av", "Den hindrer at skadelige programmer slår av virusbeskyttelsen. Slå den på under innstillingene for virusbeskyttelse.", Severity.Info, null, Fix.Antivirus));
            return list;
        }
        return health switch
        {
            Health.Snoozed => [new("virus-pause", "Virusbeskyttelsen er satt på pause", "PC-en er ikke beskyttet akkurat nå. Slå beskyttelsen på igjen.", Severity.Warning, details, Fix.Antivirus)],
            Health.Poor when defender => [new("virus-varsel", "Virusbeskyttelsen trenger tilsyn", "Åpne Windows Sikkerhet for å se hva som er galt.", Severity.Warning, details, Fix.Antivirus)],
            Health.Poor when p.Others.Length > 0 => [new("virus-av", "Virusbeskyttelsen virker ikke som den skal", $"{string.Join(" og ", p.Others)} kan være slått av, utløpt eller utdatert. Åpne programmet, eller avinstaller det for å bruke Microsoft Defender.", Severity.Critical, details, Fix.Antivirus)],
            Health.Poor => [new("virus-av", "PC-en mangler virusbeskyttelse", "Slå på Microsoft Defender i Windows Sikkerhet. Det er gratis og følger med Windows.", Severity.Critical, details, Fix.Antivirus)],
            _ => [new("virus-ukjent", "Virusbeskyttelse: ukjent", "Windows oppgir ikke om PC-en er beskyttet.", Severity.Unknown, details == "" ? null : details, Fix.Antivirus)],
        };
    }

    public static List<Finding> Firewall(Health health) => health switch
    {
        Health.Good => [new("brannmur", "Brannmuren er på", "Den stopper uønskede tilkoblinger fra nettverket.", Severity.Ok)],
        Health.Poor or Health.Snoozed => [new("brannmur-av", "Brannmuren er av", "Andre på nettverket kan lettere nå PC-en. Slå den på for alle nettverkstyper.", Severity.Warning, null, Fix.Firewall)],
        _ => [new("brannmur-ukjent", "Brannmur: ukjent", "Windows oppgir ikke om brannmuren er på.", Severity.Unknown, null, Fix.Firewall)],
    };

    static List<Finding> ReadSecureBoot()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
        return SecureBoot(k?.GetValue("UEFISecureBootEnabled") as int?);
    }

    public static List<Finding> SecureBoot(int? enabled) => enabled switch
    {
        1 => [new("secureboot", "Secure Boot er på", "Det hindrer at skadelige programmer starter før Windows.", Severity.Ok)],
        // Endres oppstarten på en kryptert PC, ber Windows om gjenopprettingsnøkkelen
        0 => [new("secureboot-av", "Secure Boot er av", "Det beskytter PC-en før Windows starter, og noen spill krever det. Det slås på i BIOS/UEFI. Er disken kryptert, må du ha gjenopprettingsnøkkelen klar først.", Severity.Info, null, Fix.DeviceSecurity)],
        _ => [new("secureboot-ukjent", "Secure Boot: ukjent", "Windows oppgir ikke tilstanden. Det kan bety at PC-en starter på den gamle måten, uten UEFI.", Severity.Unknown, null, Fix.DeviceSecurity)],
    };

    /// <summary>Tallet Utforsker bruker for BitLocker. Det kan leses uten administrator.</summary>
    record Volume(int? State);

    static List<Finding> ReadEncryption(CancellationToken cancel) => Encryption(Query<Volume>(
        "[pscustomobject]@{ State = (New-Object -ComObject Shell.Application).NameSpace($env:SystemDrive).Self.ExtendedProperty('System.Volume.BitLockerProtection') }", cancel).Single().State);

    public static List<Finding> Encryption(int? state)
    {
        const string Key = "Lagre gjenopprettingsnøkkelen et annet sted enn på denne PC-en. Uten den kan du miste alle filene hvis Windows ber om den.";
        const string Where = "Har du logget på med Microsoft-konto, ligger nøkkelen ofte på account.microsoft.com/devices/recoverykey";
        return state switch
        {
            1 => [new("kryptering", "Windows-disken er kryptert", Key, Severity.Ok, Where)],
            2 or 7 => [new("kryptering-av", "Windows-disken er ikke kryptert", "Blir PC-en stjålet, kan andre lese filene dine. Det er viktigst på en bærbar PC. Slår du på kryptering, må du ta vare på gjenopprettingsnøkkelen.", Severity.Info, null, Fix.Encryption)],
            3 => [new("kryptering-pågår", "Windows-disken blir kryptert nå", "Du kan bruke PC-en som vanlig. " + Key, Severity.Info, Where, Fix.Encryption)],
            4 => [new("kryptering-fjernes", "Krypteringen av Windows-disken blir fjernet nå", "Når det er ferdig, kan andre lese filene hvis PC-en blir stjålet.", Severity.Info, null, Fix.Encryption)],
            5 => [new("kryptering-pause", "Krypteringen er satt på pause", "Disken er kryptert, men beskytter ikke filene akkurat nå. Det kan skyldes en oppdatering. Start PC-en på nytt, og slå den på igjen hvis det ikke hjelper.", Severity.Info, null, Fix.Encryption)],
            8 => [new("kryptering-venter", "Krypteringen er ikke tatt i bruk", "Disken er klargjort for kryptering, men beskytter ikke filene ennå. Slår du den på, må du ta vare på gjenopprettingsnøkkelen.", Severity.Info, null, Fix.Encryption)],
            _ => [new("kryptering-ukjent", "Kryptering: ukjent", "Windows oppgir ikke om disken er kryptert.", Severity.Unknown, state is null ? null : $"Kode {state}", Fix.Encryption)],
        };
    }

    // Svindelsjekk

    /// <summary>Fjernstyringsprogrammer svindlere ofte ber folk installere, og hva navnet på programmet eller prosessen starter med.</summary>
    static readonly Dictionary<string, string[]> RemoteTools = new()
    {
        ["AnyDesk"] = ["AnyDesk"], ["TeamViewer"] = ["TeamViewer"], ["UltraViewer"] = ["UltraViewer"], ["RustDesk"] = ["RustDesk"],
        ["HopToDesk"] = ["HopToDesk"], ["ScreenConnect"] = ["ScreenConnect", "ConnectWise Control"], ["Supremo"] = ["Supremo"],
        ["AweSun"] = ["AweSun", "AweRay"], ["Zoho Assist"] = ["Zoho Assist", "ZA_Connect"], ["LogMeIn"] = ["LogMeIn Client", "LogMeIn Rescue", "LMI_Rescue"],
        ["GoToAssist"] = ["GoToAssist"], ["Splashtop"] = ["Splashtop Streamer", "SRServer"], ["Remote Utilities"] = ["Remote Utilities", "rutserv"],
        ["Iperius Remote"] = ["Iperius Remote", "IperiusRemote"], ["Ammyy Admin"] = ["Ammyy", "AA_v3"], ["AeroAdmin"] = ["AeroAdmin"],
        ["Chrome Eksternt skrivebord"] = ["Chrome Remote Desktop", "remoting_host"],
    };

    static string? RemoteTool(string name) =>
        RemoteTools.FirstOrDefault(t => t.Value.Any(v => name.StartsWith(v, StringComparison.OrdinalIgnoreCase))).Key;

    /// <summary>Path er null når Windows ikke lar oss se hvor filen ligger.</summary>
    public record RunningProgram(string Name, string? Path);

    static List<string> ReadInstalled()
    {
        var names = new List<string>();
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Default) })
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var list = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            foreach (var id in list?.GetSubKeyNames() ?? [])
            {
                using var program = list!.OpenSubKey(id);
                if (program?.GetValue("DisplayName") is string name) names.Add(name);
            }
        }
        return names;
    }

    // Svindlere bruker ofte utgaver som ikke installeres. De finnes bare blant programmene som kjører.
    static List<RunningProgram> ReadRemoteTools()
    {
        var running = new List<RunningProgram>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                if (RemoteTool(p.ProcessName) is null) continue;
                string? path = null;
                try { path = p.MainModule?.FileName; }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException) { } // kjører som en annen bruker, eller er alt avsluttet
                running.Add(new(p.ProcessName, path));
            }
        }
        return running;
    }

    public static List<Finding> RemoteControl(List<string> installed, List<RunningProgram> running)
    {
        const string Ask = "Slike programmer brukes til vanlig fjernhjelp, men også av svindlere. Er det du eller noen du stoler på som bruker det, er alt i orden. ";
        const string Help = " Har en fremmed fått styre PC-en, koble den fra internett og ring banken din.";
        var list = new List<Finding>();
        foreach (var tool in RemoteTools.Keys)
        {
            var programs = installed.Where(n => RemoteTool(n) == tool).Distinct().ToList();
            var processes = running.Where(r => RemoteTool(r.Name) == tool).ToList();
            if (programs.Count + processes.Count == 0) continue;
            var details = string.Join("\n", programs.Select(n => "Installert: " + n).Concat(processes.Select(r => "Kjører nå: " + (r.Path ?? r.Name)).Distinct()));
            list.Add(programs.Count > 0
                ? new("fjernstyring:" + tool, $"{tool} kan fjernstyre PC-en. Kjenner du det igjen?", Ask + "Hvis ikke, bør du avinstallere det." + Help, Severity.Warning, details, Fix.InstalledApps)
                : new("fjernstyring:" + tool, $"{tool} kjører og kan fjernstyre PC-en. Kjenner du det igjen?", Ask + "Hvis ikke, bør du lukke det og slette filen. Den står under «Detaljer» når Windows oppgir den." + Help, Severity.Warning, details));
        }
        return list.Count > 0 ? list
            : [new("fjernstyring", "Ingen kjente fjernstyringsprogrammer funnet", "Svindlere ber ofte folk installere slike programmer. Gi aldri en fremmed som ringer deg, tilgang til PC-en.", Severity.Ok, "Sjekken kjenner bare de vanligste: " + string.Join(", ", RemoteTools.Keys))];
    }

    // Windows Update

    /// <summary>Result: 2 = vellykket, 3 = vellykket med feil, 4 = mislyktes, 5 = avbrutt.</summary>
    public record UpdateEntry(string Title, DateTime Time, int Result, int Code);
    record UpdateData(List<UpdateEntry> Entries);

    static List<Finding> ReadUpdates(CancellationToken cancel)
    {
        var data = Query<UpdateData>($$"""
            & {
                $s = (New-Object -ComObject Microsoft.Update.Session).CreateUpdateSearcher()
                $n = [Math]::Min($s.GetTotalHistoryCount(), 1000)
                $since = [DateTime]::UtcNow.AddDays(-{{Days}})
                $e = if ($n -gt 0) { $s.QueryHistory(0, $n) | Where-Object { $_.Operation -eq 1 -and $_.Date -ge $since } | ForEach-Object {
                    [pscustomobject]@{ Title = [string]$_.Title; Time = [DateTime]::SpecifyKind($_.Date, 'Utc').ToString('o'); Result = [int]$_.ResultCode; Code = [int]$_.HResult } } }
                [pscustomobject]@{ Entries = @($e) }
            }
            """, cancel);
        using var reboot = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
        return Updates([.. data.Single().Entries.Where(e => e is not null)], reboot is not null);
    }

    public static List<Finding> Updates(List<UpdateEntry> entries, bool needsRestart)
    {
        var list = new List<Finding>();
        // Bare oppdateringer der siste forsøk feilet. Feil som senere gikk bra, er løst.
        var failed = entries.GroupBy(e => e.Title)
            .Where(g => !g.Any(e => e.Result is 2 or 3 && e.Time >= g.Where(x => x.Result == 4).Select(x => x.Time).DefaultIfEmpty(DateTime.MaxValue).Max()))
            .Select(g => g.Where(e => e.Result == 4).OrderByDescending(e => e.Time).ToList())
            .Where(g => g.Count > 0).ToList();

        var store = failed.Where(g => StoreName(g[0].Title) is not null).ToList();
        foreach (var g in failed.Except(store))
        {
            var last = g[0];
            var (why, fix) = Explain(last.Code);
            list.Add(new("oppdatering:" + last.Title, $"Oppdatering feilet{(g.Count > 1 ? $" {g.Count} ganger" : "")}: {last.Title}", why,
                g.Count > 1 ? Severity.Warning : Severity.Info, $"Feilkode 0x{last.Code:X8}, sist {Date(last.Time.ToLocalTime())}", fix));
        }
        if (store.Count > 0)
            list.Add(new("oppdatering-apper", $"{(store.Count == 1 ? "1 app" : $"{store.Count} apper")} fra Microsoft Store ble ikke oppdatert",
                "Dette påvirker ikke Windows. Åpne Microsoft Store og se etter oppdateringer på nytt.", Severity.Info,
                string.Join("\n", store.Select(g => $"{StoreName(g[0].Title)}: 0x{g[0].Code:X8}, {g.Count} forsøk")), Fix.StoreUpdates));
        if (needsRestart)
            list.Add(new("omstart", "Windows venter på omstart", "En oppdatering er ikke ferdig før du starter PC-en på nytt.", Severity.Info, null, Fix.WindowsUpdate));
        if (failed.Count == store.Count)
        {
            var ok = entries.Where(e => e.Result is 2 or 3 && StoreName(e.Title) is null).Select(e => (DateTime?)e.Time).Max();
            list.Add(ok is null
                ? new("oppdatering-ingen", $"Ingen Windows-oppdateringer siste {Days} dager", "Det kan være normalt, men se gjerne etter oppdateringer selv.", Severity.Info, null, Fix.WindowsUpdate)
                : new("oppdatering", "Windows Update virker", $"Siste oppdatering ble installert {Date(ok.Value.ToLocalTime())}.", Severity.Ok));
        }
        return list;
    }

    /// <summary>Store-apper heter for eksempel «9NBLGGH4NNS1-Microsoft.DesktopAppInstaller» i historikken.</summary>
    static string? StoreName(string title) =>
        title.Length > 13 && title[12] == '-' && title[..12].All(c => char.IsAsciiDigit(c) || char.IsAsciiLetterUpper(c)) ? title[13..] : null;

    static (string, Fix) Explain(int code) => unchecked((uint)code) switch
    {
        0x80070070 => ("Det var ikke nok ledig plass. Frigjør plass og prøv igjen.", Fix.FreeSpace),
        0x800F081F or 0x80073712 or 0x800F0831 or 0x80070002 or 0x80070003 => ("Filer Windows trenger, mangler eller er skadet. Reparer systemfilene og prøv igjen.", Fix.RepairSystem),
        0x8024402C or 0x80072EE2 or 0x80072EFD or 0x80072EFE or 0x80072EE7 or 0x80072F8F => ("Windows fikk ikke kontakt med oppdateringstjenesten. Sjekk nettverket og klokken på PC-en.", Fix.Network),
        _ => ("Prøv Windows Update på nytt. Feiler det igjen, kan det hjelpe å slette de nedlastede filene.", Fix.ClearUpdateCache),
    };

    // Systemfiler

    record ImageHealth(int State);

    static List<Finding> ReadSystemFiles(CancellationToken cancel) => !MainWindow.IsAdmin
        ? [new("systemfiler-ukjent", "Systemfiler er ikke sjekket", "Windows krever administrator for å vise tilstanden.", Severity.Unknown, null, Fix.Admin)]
        : SystemFiles(Query<ImageHealth>("Repair-WindowsImage -Online -CheckHealth | Select-Object @{n='State';e={[int]$_.ImageHealthState}}", cancel).Single().State);

    public static List<Finding> SystemFiles(int state) => state switch
    {
        0 => [new("systemfiler", "Ingen kjente skader på systemfiler", "Windows har ikke registrert skader. En grundigere sjekk finner du under Reparasjon.", Severity.Ok)],
        1 => [new("systemfiler-skadet", "Systemfiler er skadet", "Windows har registrert skader som kan repareres.", Severity.Warning, null, Fix.RepairSystem)],
        2 => [new("systemfiler-ødelagt", "Systemfiler er skadet og kan ikke repareres", "Windows må trolig installeres på nytt. Ta sikkerhetskopi av filene dine først.", Severity.Critical)],
        _ => [new("systemfiler-ukjent", "Systemfiler: ukjent tilstand", "Windows ga et svar PC-Vaktmester ikke kjenner.", Severity.Unknown, $"Kode {state}")],
    };

    // Hendelseslogg

    /// <summary>Subject er første verdi i hendelsen: programmet, tjenesten, disken eller feilkoden.</summary>
    public record LoggedEvent(string Source, int Id, DateTime Time, string Subject);

    static List<LoggedEvent> ReadEvents(CancellationToken cancel)
    {
        var list = new List<LoggedEvent>();
        Read("System", "(Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41)" +
            " or (Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting'] and EventID=1001)" +
            " or (Provider[@Name='disk'] and (EventID=7 or EventID=11 or EventID=51))" +
            " or ((Provider[@Name='Ntfs'] or Provider[@Name='Microsoft-Windows-Ntfs']) and EventID=55)" +
            " or (Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (Level=1 or Level=2))" +
            " or (Provider[@Name='Service Control Manager'] and (EventID=7000 or EventID=7031 or EventID=7034))");
        Read("Application", "(Provider[@Name='Application Error'] and EventID=1000) or (Provider[@Name='Application Hang'] and EventID=1002)");
        return list;

        void Read(string log, string filter)
        {
            var query = $"*[System[TimeCreated[timediff(@SystemTime) <= {Days * 86_400_000L}] and ({filter})]]";
            using var reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, query));
            while (reader.ReadEvent() is { } e)
            {
                using (e)
                {
                    cancel.ThrowIfCancellationRequested();
                    list.Add(new(e.ProviderName, e.Id, e.TimeCreated ?? default, e.Properties.Count > 0 ? e.Properties[0].Value?.ToString() ?? "" : ""));
                }
            }
        }
    }

    public static List<Finding> Events(List<LoggedEvent> events)
    {
        var list = new List<Finding>();
        List<LoggedEvent> Of(string source, params int[] ids) =>
            [.. events.Where(e => e.Source == source && (ids.Length == 0 || ids.Contains(e.Id))).OrderByDescending(e => e.Time)];
        static string When(List<LoggedEvent> e) => string.Join("\n", e.Take(5).Select(x => x.Time.ToString("d. MMMM HH:mm", Report.Norwegian)));
        static string Times(int n) => n == 1 ? "1 gang" : $"{n} ganger";

        // En blåskjerm logges ofte begge steder, så de to telles ikke sammen
        var power = Of("Microsoft-Windows-Kernel-Power", 41);
        var reported = Of("Microsoft-Windows-WER-SystemErrorReporting", 1001);
        var stopped = power.Where(e => e.Subject is not ("0" or "")).ToList();
        var blue = reported.Count >= stopped.Count ? reported : stopped;
        if (blue.Count > 0)
            list.Add(new("blåskjerm", $"Windows har krasjet med blåskjerm {Times(blue.Count)}", "Skyldes oftest drivere eller maskinvare. Se etter driveroppdateringer, og ta en minnetest hvis det skjer igjen.",
                blue.Count >= 3 ? Severity.Critical : Severity.Warning, When(blue), Fix.MemoryTest));
        var off = power.Except(stopped).ToList();
        if (off.Count > 0)
            list.Add(new("strøm", $"PC-en har slått seg av uventet {Times(off.Count)}", "Kan være strømbrudd, at PC-en hang, eller at strømknappen ble holdt inne. Skjer det ofte, kan strømforsyning eller varme være årsaken.",
                off.Count >= 3 ? Severity.Warning : Severity.Info, When(off), Fix.Reliability));

        foreach (var g in Of("disk", 7).GroupBy(e => e.Subject))
            list.Add(new("diskfeil:" + g.Key, "En disk har ødelagte områder", "Ta sikkerhetskopi av viktige filer nå. Det kan også gjelde en minnepinne eller ekstern disk.", Severity.Critical, $"{g.Key}, {Times(g.Count())}\n{When([.. g])}", Fix.RepairDisk));
        foreach (var g in Of("disk", 11, 51).GroupBy(e => e.Subject).Where(g => g.Count() >= 3))
            list.Add(new("disktilkobling:" + g.Key, "En disk mister kontakten eller svarer dårlig", "Sjekk kabelen. Det kan også være en minnepinne som ble tatt ut for tidlig.", Severity.Warning, $"{g.Key}, {Times(g.Count())}\n{When([.. g])}", Fix.RepairDisk));
        List<LoggedEvent> ntfs = [.. Of("Ntfs", 55), .. Of("Microsoft-Windows-Ntfs", 55)];
        if (ntfs.Count > 0)
            list.Add(new("filsystem", "Windows har funnet feil i filsystemet", "Kjør en diskkontroll for å finne og rette feilen.", Severity.Warning, When(ntfs), Fix.RepairDisk));
        var whea = Of("Microsoft-Windows-WHEA-Logger");
        if (whea.Count > 0)
            list.Add(new("maskinvarefeil", $"Maskinvarefeil er registrert {Times(whea.Count)}", "Kan skyldes prosessor, minne eller overklokking. Slå av overklokking og ta en minnetest.", Severity.Warning, When(whea), Fix.MemoryTest));

        List<LoggedEvent> crashes = [.. Of("Application Error", 1000), .. Of("Application Hang", 1002)];
        foreach (var g in crashes.GroupBy(e => e.Subject, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() >= 3).OrderByDescending(g => g.Count()).Take(5))
            list.Add(new("krasj:" + g.Key.ToLowerInvariant(), $"{g.Key} har krasjet eller hengt {Times(g.Count())}", "Oppdater programmet, eller installer det på nytt.",
                g.Count() >= 5 ? Severity.Warning : Severity.Info, When([.. g.OrderByDescending(e => e.Time)]), Fix.Reliability));
        foreach (var g in Of("Service Control Manager").GroupBy(e => e.Subject).Where(g => g.Count() >= 5).OrderByDescending(g => g.Count()).Take(5))
            list.Add(new("tjenestefeil:" + g.Key, $"Tjenesten «{g.Key}» feiler ofte", "Hører ofte til et program som er fjernet eller må oppdateres. Trenger bare tiltak hvis noe ikke virker.", Severity.Info, $"{Times(g.Count())}, sist {Date(g.First().Time)}", Fix.Services));

        if (list.Count == 0) list.Add(new("hendelser", $"Ingen gjentatte krasj siste {Days} dager", "Hendelsesloggen viser ingen mønstre som tyder på problemer.", Severity.Ok));
        return list;
    }

    // Tjenester

    /// <summary>Start: 2 = automatisk, 4 = deaktivert. Status: 4 = kjører.</summary>
    public record ServiceState(string Name, int Start, int Status);

    public static List<Finding> Services(List<ServiceState> services)
    {
        var list = new List<Finding>();
        foreach (var (id, name) in ServiceNames)
        {
            var s = services.FirstOrDefault(x => x.Name.Equals(id, StringComparison.OrdinalIgnoreCase));
            // Windows setter selv TrustedInstaller til automatisk når den trengs, og stopper den når den er ferdig
            var mayStop = id.Equals("TrustedInstaller", StringComparison.OrdinalIgnoreCase);
            var problem = s is null ? "finnes ikke" : s.Start == 4 ? "er deaktivert" : s.Start == 2 && s.Status != 4 && !mayStop ? "kjører ikke" : null;
            if (problem is not null)
                list.Add(new("tjeneste:" + id, $"Tjenesten «{name}» {problem}", "Windows trenger den for å virke som normalt. Har du slått den av selv, kan du slå den på igjen under Tjenester.", Severity.Warning, id, Fix.Services));
        }
        if (list.Count == 0) list.Add(new("tjenester", "Viktige tjenester er i orden", "Ingen av dem er slått av eller mangler.", Severity.Ok, string.Join(", ", ServiceNames.Values)));
        return list;
    }

    // Enheter

    public record Device(string? Name, string DeviceID, int Code);

    public static List<Finding> Devices(List<Device> devices)
    {
        // Feilsøkingsadapteren er alltid slått av på vanlige PC-er
        devices = [.. devices.Where(d => !d.DeviceID.StartsWith(@"ROOT\KDNIC", StringComparison.OrdinalIgnoreCase))];
        static string NameOf(Device d) => d.Name ?? "Ukjent enhet";
        var list = new List<Finding>();
        foreach (var d in devices.Where(d => d.Code is not (22 or 45)))
        {
            var (text, severity) = d.Code switch
            {
                28 => ("Driveren mangler. Se under valgfrie oppdateringer i Windows Update, eller hos produsenten.", Severity.Warning),
                14 => ("Enheten virker først etter omstart.", Severity.Info),
                43 => ("Enheten meldte om en feil og ble stoppet. Koble den fra og til igjen, eller oppdater driveren.", Severity.Warning),
                _ => ("Enheten virker ikke som den skal. Prøv å oppdatere driveren.", Severity.Warning),
            };
            list.Add(new("enhet:" + d.DeviceID, $"Problem med {NameOf(d)}", text, severity, $"Feilkode {d.Code}", Fix.Devices));
        }
        var disabled = devices.Where(d => d.Code == 22).ToList();
        if (disabled.Count > 0)
            list.Add(new("enheter-av", disabled.Count == 1 ? "1 enhet er slått av" : $"{disabled.Count} enheter er slått av", "Dette er bare et problem hvis du savner enheten.", Severity.Info, string.Join("\n", disabled.Select(NameOf)), Fix.Devices));
        if (!list.Any(f => f.Severity >= Severity.Warning)) list.Add(new("enheter", "Ingen driverfeil", "Alle enheter som er slått på, virker ifølge Windows.", Severity.Ok));
        return list;
    }

    // Diskhelse, minne og batteri

    public record PhysicalDisk(string? FriendlyName, int Health);

    public static List<Finding> Disks(List<PhysicalDisk> disks) => disks.Count == 0
        ? [new("disk-ukjent", "Diskhelse: ukjent", "Windows ga ingen opplysninger om diskene.", Severity.Unknown)]
        : [.. disks.Select(d =>
        {
            var name = d.FriendlyName ?? "Disk";
            return d.Health switch
            {
                0 => new Finding("disk:" + name, $"{name} er frisk", "Disken melder ikke om feil. Ta likevel sikkerhetskopi, for disker kan svikte uten varsel.", Severity.Ok),
                1 => new Finding("disk-varsel:" + name, $"{name} varsler om problemer", "Ta sikkerhetskopi av viktige filer og planlegg å bytte disken.", Severity.Warning),
                2 => new Finding("disk-feil:" + name, $"{name} er i ferd med å svikte", "Ta sikkerhetskopi av viktige filer nå, og bytt disken.", Severity.Critical),
                _ => new Finding("disk-ukjent:" + name, $"{name}: ukjent diskhelse", "Disken oppgir ikke tilstanden sin til Windows.", Severity.Unknown, $"Kode {d.Health}"),
            };
        })];

    record MemoryModule(long Capacity, int? Speed);
    record Hardware(List<MemoryModule> Memory, int Batteries);

    static List<Finding> ReadHardware(CancellationToken cancel)
    {
        var h = Query<Hardware>("""
            [pscustomobject]@{
                Memory = @(Get-CimInstance Win32_PhysicalMemory | Select-Object Capacity, @{n='Speed';e={$_.ConfiguredClockSpeed}})
                Batteries = @(Get-CimInstance Win32_Battery).Count
            }
            """, cancel).Single();
        var list = new List<Finding>
        {
            h.Memory.Count == 0
                ? new("minne-ukjent", "Minne: ukjent", "Windows ga ingen opplysninger om minnebrikkene.", Severity.Unknown)
                : new("minne", $"Minne: {Cleaner.FormatSize(h.Memory.Sum(m => m.Capacity))}", "Dette viser bare hva som er installert. En minnetest finner feil.", Severity.Info,
                    string.Join("\n", h.Memory.Select(m => Cleaner.FormatSize(m.Capacity) + (m.Speed > 0 ? $", {m.Speed} MT/s" : ""))), Fix.MemoryTest),
        };
        if (h.Batteries > 0) list.AddRange(ReadBattery(cancel));
        return list;
    }

    static List<Finding> ReadBattery(CancellationToken cancel)
    {
        var file = Path.GetTempFileName();
        try
        {
            var r = PowerShell.Run($"powercfg.exe /batteryreport /xml /output '{file.Replace("'", "''")}' | Out-Null; if ($LASTEXITCODE) {{ throw 'powercfg svarte med feil' }}", cancel);
            return r.ExitCode == 0 ? Battery(XDocument.Load(file)) : Battery(new XDocument());
        }
        catch (System.Xml.XmlException) { return Battery(new XDocument()); }
        finally { File.Delete(file); }
    }

    public static List<Finding> Battery(XDocument report)
    {
        var list = new List<Finding>();
        foreach (var b in report.Descendants().Where(e => e.Name.LocalName == "Battery"))
        {
            long Value(string name) => long.TryParse(b.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value, out var v) ? v : 0;
            var (design, full) = (Value("DesignCapacity"), Value("FullChargeCapacity"));
            if (design <= 0 || full <= 0) continue;
            var percent = Math.Min(100, 100.0 * full / design);
            var details = $"{full / 1000.0:0.#} av {design / 1000.0:0.#} Wh";
            list.Add(percent < 50 ? new("batteri-slitt", $"Batteriet er slitt: {percent:0} % igjen av kapasiteten", "Du får merkbart kortere brukstid. Vurder å bytte batteriet.", Severity.Warning, details)
                : new("batteri", $"Batteriet har {percent:0} % av kapasiteten igjen", percent < 80 ? "Litt slitasje er normalt etter noen år." : "Batteriet er i god stand.", percent < 80 ? Severity.Info : Severity.Ok, details));
        }
        return list.Count > 0 ? list : [new("batteri-ukjent", "Batterihelse: ukjent", "Batteriet oppgir ikke kapasiteten sin til Windows.", Severity.Unknown)];
    }

    // Nettverk

    static async Task<IReadOnlyList<Finding>> ReadNetworkAsync(CancellationToken cancel)
    {
        var adapter = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .Select(n => (n.Name, Gateway: n.GetIPProperties().GatewayAddresses.Select(g => g.Address).FirstOrDefault(a => !a.Equals(IPAddress.Any) && !a.Equals(IPAddress.IPv6Any))))
            .FirstOrDefault(n => n.Gateway is not null);
        if (adapter.Gateway is null) return Network(null, false, false, false, false);

        var gateway = Try(async t => (await new Ping().SendPingAsync(adapter.Gateway, TimeSpan.FromSeconds(3), cancellationToken: t)).Status == IPStatus.Success);
        var dns = Try(async t => (await Dns.GetHostAddressesAsync("www.msftconnecttest.com", t)).Length > 0);
        var direct = Try(async t => { using var tcp = new TcpClient(); await tcp.ConnectAsync(IPAddress.Parse("1.1.1.1"), 443, t); return true; });
        // Samme adresse som Windows selv bruker for å sjekke tilkoblingen
        var web = Try(async t => { using var http = new HttpClient(); return await http.GetStringAsync("http://www.msftconnecttest.com/connecttest.txt", t) == "Microsoft Connect Test"; });
        return Network(adapter.Name, await gateway, await dns, await direct, await web);

        async Task<bool> Try(Func<CancellationToken, Task<bool>> test)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(TimeSpan.FromSeconds(8));
            try { return await test(limit.Token); }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
            catch (Exception e) when (e is PingException or SocketException or HttpRequestException or OperationCanceledException) { return false; }
        }
    }

    public static List<Finding> Network(string? adapter, bool gateway, bool dns, bool direct, bool web)
    {
        if (adapter is null)
            return [new("nett-adapter", "PC-en er ikke koblet til et nettverk", "Sjekk nettverkskabelen, eller koble til Wi-Fi.", Severity.Critical, null, Fix.Network)];
        static string Answer(bool ok) => ok ? "svarer" : "svarer ikke";
        var details = $"Nettverkskort: {adapter}\nRuter: {Answer(gateway)}\nDNS: {Answer(dns)}\nInternett: {Answer(direct)}\nNettside: {Answer(web)}";
        return [web ? new("nett", "Internett virker", "Nettverkskort, DNS og nettsider svarer.", Severity.Ok, details)
            : direct && !dns ? new("nett-dns", "Oppslag av nettadresser (DNS) svikter", "Internett virker, men PC-en finner ikke nettsidene. Tøm DNS-bufferen først.", Severity.Critical, details, Fix.FlushDns)
            : direct || dns && gateway ? new("nett-web", "Nettsider svarer ikke som forventet", "Et gjestenett kan kreve innlogging i nettleseren. VPN, proxy eller brannmur kan også være årsaken.", Severity.Warning, details, Fix.ResetWinsock)
            : gateway ? new("nett-internett", "Ruteren svarer, men internett gjør ikke det", "Feilen ligger trolig hos ruteren eller leverandøren. Start ruteren på nytt.", Severity.Critical, details, Fix.Network)
            : new("nett-ruter", "PC-en får ikke kontakt med ruteren eller internett", "Start ruteren på nytt, og koble til nettverket på nytt.", Severity.Critical, details, Fix.Network)];
    }
}
