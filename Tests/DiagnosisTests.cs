using System.Xml.Linq;
using PCRydder;
using PCRydder.Pages;
using static PCRydder.Checks;

namespace Tests;

public class ChecksTests
{
    const long GB = 1L << 30;
    static readonly DateTime Now = new(2026, 12, 22, 12, 0, 0);

    [Theory]
    [InlineData(1000, 4, Severity.Critical)]
    [InlineData(1000, 40, Severity.Warning)]
    [InlineData(1000, 60, Severity.Info)]
    [InlineData(1000, 200, Severity.Ok)]
    [InlineData(100, 15, Severity.Ok)]
    public void Windows_disk(long total, long free, Severity expected) =>
        Assert.Equal(expected, Assert.Single(Space([new("(C:)", total * GB, free * GB)], "C:")).Severity);

    [Fact]
    public void Full_datadisk_er_bare_info() =>
        Assert.Equal(Severity.Info, Assert.Single(Space([new("(C:)", 1000 * GB, 500 * GB), new("(D:)", 1000 * GB, 1 * GB)], "C:")).Severity);

    [Theory]
    [InlineData(26200, "Professional", Severity.Ok)]
    [InlineData(26100, "Professional", Severity.Critical)]
    [InlineData(26100, "Enterprise", Severity.Ok)]
    [InlineData(26100, "EnterpriseS", Severity.Info)]
    [InlineData(99999, "Core", Severity.Info)]
    public void Versjon(int build, string edition, Severity expected) =>
        Assert.Equal(expected, Assert.Single(Version(build, 1, edition, Now)).Severity);

    [Theory]
    [InlineData(1, 0x4004F401, null, Severity.Ok, "gyldig")]
    [InlineData(5, 0xC004F213, null, Severity.Warning, "hovedkort")]
    [InlineData(5, 0xC004F074, null, Severity.Warning, "jobb eller skole")]
    [InlineData(5, 0xC004F034, "[4.0] Core OEM:DM", Severity.Warning, "Windows Home, men Windows Pro")]
    [InlineData(5, 0xC004F034, "[4.0] Professional OEM:DM", Severity.Warning, "ligger i hovedkortet")]
    [InlineData(null, 0, null, Severity.Warning, "ikke lagt inn")]
    [InlineData(5, 0xC004F213, "", Severity.Warning, "hovedkort")]
    [InlineData(2, 0, null, Severity.Info, "aktiveringssiden")]
    [InlineData(9, 0, null, Severity.Unknown, "ikke kjenner")]
    public void Aktivering(int? status, long reason, string? boardKey, Severity expected, string text)
    {
        var f = Assert.Single(Activation(new(status, reason, boardKey), "Professional"));
        Assert.Equal(expected, f.Severity);
        Assert.Contains(text, f.Text);
        Assert.Equal(expected == Severity.Ok ? Fix.None : Fix.Activation, f.Fix);
    }

    [Theory]
    [InlineData(Health.Good, true, 0L, null, Severity.Ok, "virus")]
    [InlineData(Health.Good, false, 0L, "Norton", Severity.Ok, "virus")]
    [InlineData(Health.Good, null, null, "Norton", Severity.Ok, "virus")]
    [InlineData(Health.Good, true, 30L, null, Severity.Warning, "virus-gammel")]
    [InlineData(Health.Good, false, 30L, "Norton", Severity.Ok, "virus")]
    [InlineData(Health.Unavailable, true, 0L, null, Severity.Ok, "virus")]
    [InlineData(Health.Unavailable, false, 0L, null, Severity.Unknown, "virus-ukjent")]
    [InlineData(Health.Unavailable, null, null, null, Severity.Unknown, "virus-ukjent")]
    [InlineData(Health.Snoozed, true, 0L, null, Severity.Warning, "virus-pause")]
    [InlineData(Health.Poor, true, 0L, null, Severity.Warning, "virus-varsel")]
    [InlineData(Health.Poor, false, 0L, "Norton", Severity.Critical, "virus-av")]
    [InlineData(Health.Poor, false, 0L, null, Severity.Critical, "virus-av")]
    public void Virusbeskyttelse(Health health, bool? realTime, long? age, string? other, Severity expected, string id)
    {
        var f = Assert.Single(Antivirus(health, new(other is null ? [] : [other], realTime is null ? null : new(realTime, age, true))));
        Assert.Equal((expected, id), (f.Severity, f.Id));
    }

    [Fact]
    public void Manipuleringsbeskyttelse_av_er_bare_info()
    {
        var f = Antivirus(Health.Good, new([], new(true, 0, false)));
        Assert.Equal([Severity.Ok, Severity.Info], f.Select(x => x.Severity));
        Assert.Single(Antivirus(Health.Good, new(["Norton"], new(false, 0, false)))); // gjelder ikke når et annet program er i bruk
    }

    [Theory]
    [InlineData(Health.Good, Severity.Ok)]
    [InlineData(Health.Poor, Severity.Warning)]
    [InlineData(Health.Snoozed, Severity.Warning)]
    [InlineData(Health.NotMonitored, Severity.Unknown)]
    [InlineData(Health.Unavailable, Severity.Unknown)]
    public void Brannmur(Health health, Severity expected) => Assert.Equal(expected, Assert.Single(Firewall(health)).Severity);

    [Theory]
    [InlineData(1, Severity.Ok)]
    [InlineData(0, Severity.Info)]
    [InlineData(null, Severity.Unknown)]
    public void Sikker_oppstart(int? enabled, Severity expected) => Assert.Equal(expected, Assert.Single(SecureBoot(enabled)).Severity);

    [Theory]
    [InlineData(1, Severity.Ok, "gjenopprettingsnøkkelen")]
    [InlineData(2, Severity.Info, "stjålet")]
    [InlineData(5, Severity.Info, "ikke filene akkurat nå")]
    [InlineData(8, Severity.Info, "ikke filene ennå")]
    [InlineData(0, Severity.Unknown, "oppgir ikke")]
    [InlineData(null, Severity.Unknown, "oppgir ikke")]
    public void Kryptering(int? state, Severity expected, string text)
    {
        var f = Assert.Single(Encryption(state));
        Assert.Equal(expected, f.Severity);
        Assert.Contains(text, f.Text);
    }

    [Theory]
    [InlineData("virus")]
    [InlineData("brannmur")]
    [InlineData("secureboot")]
    [InlineData("kryptering")]
    [InlineData("fjernstyring")]
    public async Task Sikkerhet_kan_leses_på_denne_PCen(string id) =>
        Assert.All(await All.Single(c => c.Id == id).Run(default), f => Assert.StartsWith(id, f.Id));

    [Fact]
    public async Task Aktivering_kan_leses_på_denne_PCen()
    {
        var f = Assert.Single(await All.Single(c => c.Id == "aktivering").Run(default));
        Assert.StartsWith("aktivering", f.Id);
        Assert.DoesNotMatch("[A-Z0-9]{5}-[A-Z0-9]{5}", f.Text + f.Details); // aldri en produktnøkkel
    }

    [Fact]
    public void Fjernstyring()
    {
        Assert.Equal(Severity.Ok, Assert.Single(RemoteControl(["Google Chrome", "LogMeIn Hamachi"], [])).Severity);

        var f = RemoteControl(["TeamViewer", "ScreenConnect Client (1a2b)"], [new("TeamViewer_Service", null), new("AnyDesk (1)", @"C:\Temp\AnyDesk (1).exe")]);
        Assert.Equal(["fjernstyring:AnyDesk", "fjernstyring:TeamViewer", "fjernstyring:ScreenConnect"], f.Select(x => x.Id));
        Assert.All(f, x => Assert.Equal(Severity.Warning, x.Severity));
        Assert.Equal([Fix.None, Fix.InstalledApps, Fix.InstalledApps], f.Select(x => x.Fix)); // et program som ikke er installert, kan ikke avinstalleres
        Assert.Contains(@"C:\Temp\AnyDesk (1).exe", f[0].Details);
        Assert.Equal("Installert: TeamViewer\nKjører nå: TeamViewer_Service", f[1].Details);
    }

    static UpdateEntry Update(string title, int daysAgo, int result, uint code = 0) => new(title, Now.AddDays(-daysAgo), result, unchecked((int)code));

    [Fact]
    public void Feil_som_senere_gikk_bra_er_lost() =>
        Assert.Equal(Severity.Ok, Assert.Single(Updates([Update("KB1", 3, 4), Update("KB1", 2, 4), Update("KB1", 1, 2)], false)).Severity);

    [Fact]
    public void Feil_etter_suksess_meldes()
    {
        var f = Assert.Single(Updates([Update("KB1", 3, 2), Update("KB1", 2, 4, 0x800F081F), Update("KB1", 1, 4, 0x800F081F)], false));
        Assert.Equal((Severity.Warning, Fix.RepairSystem), (f.Severity, f.Fix));
        Assert.Contains("0x800F081F", f.Details);
    }

    [Fact]
    public void Store_apper_er_ikke_windows_feil()
    {
        var f = Updates([Update("9NBLGGH4NNS1-Microsoft.DesktopAppInstaller", 1, 4, 0x80240034), Update("KB1", 1, 2)], false);
        Assert.DoesNotContain(f, x => x.Severity > Severity.Info);
        Assert.Contains(f, x => x.Fix == Fix.StoreUpdates && x.Details!.StartsWith("Microsoft.DesktopAppInstaller"));
    }

    [Fact]
    public void Tom_historikk_er_ikke_i_orden() => Assert.Equal(Severity.Info, Assert.Single(Updates([], false)).Severity);

    static LoggedEvent[] Many(int n, string source, int id, string subject) => [.. Enumerable.Range(1, n).Select(i => new LoggedEvent(source, id, Now.AddDays(-i), subject))];

    [Fact]
    public void Samme_blaskjerm_telles_en_gang()
    {
        var f = Assert.Single(Events([.. Many(1, "Microsoft-Windows-Kernel-Power", 41, "159"), .. Many(1, "Microsoft-Windows-WER-SystemErrorReporting", 1001, "0x9f")]));
        Assert.Equal((Severity.Warning, "blåskjerm"), (f.Severity, f.Id));
    }

    [Fact]
    public void Enkelthendelser_gir_ikke_advarsel()
    {
        Assert.Equal(Severity.Info, Assert.Single(Events([.. Many(1, "Microsoft-Windows-Kernel-Power", 41, "0")])).Severity);
        Assert.Equal(Severity.Ok, Assert.Single(Events([.. Many(2, "Application Error", 1000, "a.exe"), .. Many(2, "disk", 11, "d")])).Severity);
    }

    [Fact]
    public void Gjentatte_krasj_og_diskfeil()
    {
        var f = Events([.. Many(3, "Application Error", 1000, "A.exe"), .. Many(2, "Application Hang", 1002, "a.EXE"), .. Many(1, "disk", 7, "d")]);
        Assert.Equal(Severity.Warning, f.Single(x => x.Id == "krasj:a.exe").Severity);
        Assert.Equal(Severity.Critical, f.Single(x => x.Id == "diskfeil:d").Severity);
    }

    [Fact]
    public void Enheter()
    {
        var f = Devices([new("Kjerne", @"ROOT\KDNIC\0000", 22), new("Mikser", "x", 22), new(null, "y", 28)]);
        Assert.Equal(2, f.Count);
        Assert.Equal("Mikser", f.Single(x => x.Id == "enheter-av").Details);
        Assert.Equal(Severity.Warning, f.Single(x => x.Id == "enhet:y").Severity);
    }

    [Fact]
    public void Ukjent_disk_vises_aldri_som_frisk()
    {
        Assert.Equal(Severity.Unknown, Assert.Single(Disks([])).Severity);
        Assert.Equal([Severity.Ok, Severity.Warning, Severity.Critical, Severity.Unknown], Disks([new("a", 0), new("b", 1), new("c", 2), new("d", 5)]).Select(f => f.Severity));
    }

    [Fact]
    public void Batteri()
    {
        static XDocument R(int design, int full) => XDocument.Parse($"<BatteryReport xmlns='http://x'><Batteries><Battery><DesignCapacity>{design}</DesignCapacity><FullChargeCapacity>{full}</FullChargeCapacity></Battery></Batteries></BatteryReport>");
        Assert.Equal(Severity.Warning, Battery(R(50000, 20000)).Single().Severity);
        Assert.Equal(Severity.Ok, Battery(R(50000, 48000)).Single().Severity);
        Assert.Equal(Severity.Unknown, Battery(R(0, 0)).Single().Severity);
        Assert.Equal(Severity.Unknown, Battery(new XDocument()).Single().Severity);
    }

    [Theory]
    [InlineData("LAN", false, true, false, true, "nett")] // mange rutere svarer ikke på ping
    [InlineData("LAN", true, false, true, false, "nett-dns")]
    [InlineData("LAN", true, true, true, false, "nett-web")]
    [InlineData("LAN", true, false, false, false, "nett-internett")]
    [InlineData("LAN", false, false, false, false, "nett-ruter")]
    [InlineData(null, false, false, false, false, "nett-adapter")]
    public void Nettverk(string? adapter, bool gateway, bool dns, bool direct, bool web, string id) =>
        Assert.Equal(id, Assert.Single(Network(adapter, gateway, dns, direct, web)).Id);

    [Fact]
    public void Tjenester()
    {
        var f = Services([new("wuauserv", 4, 1), new("BITS", 3, 1), new("BFE", 2, 1)]);
        Assert.Contains(f, x => x.Id == "tjeneste:wuauserv" && x.Title.EndsWith("er deaktivert"));
        Assert.Contains(f, x => x.Id == "tjeneste:BFE" && x.Title.EndsWith("kjører ikke"));
        Assert.DoesNotContain(f, x => x.Id == "tjeneste:BITS");
    }
}

public class DiagnosisTests
{
    static Check Simple(string id, Severity s) => new(id, id, _ => Task.FromResult<IReadOnlyList<Finding>>([new(id, id, "", s)]));
    static Scan Make(params Finding[] f) => new(DateTime.Now, false, [.. f]);

    [Fact]
    public async Task En_feil_stopper_ikke_resten_og_verst_kommer_forst()
    {
        var names = new List<string>();
        var scan = await Diagnosis.RunAsync([Simple("a", Severity.Ok), new("b", "b", _ => throw new IOException("bom")), Simple("c", Severity.Critical)], new Now(names), default);
        Assert.Equal([Severity.Critical, Severity.Unknown, Severity.Ok], scan.Findings.Select(f => f.Severity));
        Assert.Equal("bom", scan.Findings[1].Details);
        Assert.Equal(3, names.Count);
    }
    class Now(List<string> list) : IProgress<string> { public void Report(string value) { lock (list) list.Add(value); } }

    [Fact]
    public async Task Treg_kontroll_blir_ukjent()
    {
        var scan = await Diagnosis.RunAsync([new("a", "a", async c => { await Task.Delay(-1, c); return []; })], null, default, TimeSpan.FromMilliseconds(100));
        Assert.Equal(Severity.Unknown, Assert.Single(scan.Findings).Severity);
    }

    [Fact]
    public async Task Avbryt_stopper_powershell()
    {
        using var cancel = new CancellationTokenSource(500);
        var time = System.Diagnostics.Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Diagnosis.RunAsync([new("a", "a", c => { PowerShell.Run("Start-Sleep 30", c); return Task.FromResult<IReadOnlyList<Finding>>([]); })], null, cancel.Token));
        Assert.True(time.Elapsed < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void Lost_krever_et_faktisk_svar()
    {
        static Finding F(string check, string id, Severity s) => new(id, id, "", s) { Check = check };
        var before = Make(F("a", "a1", Severity.Warning), F("b", "b1", Severity.Critical), F("c", "c1", Severity.Warning), F("d", "d1", Severity.Info));
        var after = Make(F("a", "ok", Severity.Ok), F("b", "?", Severity.Unknown), F("c", "c1", Severity.Warning), F("d", "ok", Severity.Ok));
        Assert.Equal("a1", Assert.Single(after.SolvedSince(before)).Id);
    }

    [Fact]
    public void Historikk()
    {
        var dir = Directory.CreateTempSubdirectory("pcrydder").FullName;
        try
        {
            var h = new ScanHistory(dir);
            Assert.Empty(h.Load());
            for (var i = 0; i < 25; i++) h.Add(Make(new Finding("æ" + i, "t", "x", Severity.Warning, "d", Fix.FlushDns) { Check = "c" }));
            var all = h.Load();
            Assert.Equal(20, all.Count);
            Assert.Equal(new Finding("æ24", "t", "x", Severity.Warning, "d", Fix.FlushDns) { Check = "c" }, all[0].Findings[0]);
            foreach (var bad in new[] { "{", "null", "[null]", "[{}]", "[{\"Findings\":[null]}]" })
            {
                File.WriteAllText(Path.Combine(dir, "skanninger.json"), bad);
                Assert.Empty(h.Load());
            }
            h.Clear();
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Rapport_uten_personlige_opplysninger()
    {
        Assert.Equal(@"C:\Users\<bruker>\a.txt på <pc>, <bruker>, <ip-adresse>, Karianne", Report.Clean(@"C:\Users\Kari Nordmann\a.txt på PC-1, kari, 192.168.1.1, Karianne", "Kari", "PC-1"));
        Assert.Contains("[Advarsel] Tittel", Report.ToText(Make(new Finding("a", "Tittel", "Tekst", Severity.Warning))));
    }
}

public class AppDataTests
{
    [Fact]
    public void Gammel_mappe_flyttes_uten_a_overskrive()
    {
        var root = Directory.CreateTempSubdirectory("pcrydder").FullName;
        try
        {
            var (old, folder) = (Path.Combine(root, "PC-Rydder"), Path.Combine(root, "PC-Vaktmester"));
            Assert.Equal(folder, AppData.Find(root)); // ny bruker
            Directory.CreateDirectory(old);
            var file = Path.Combine(old, "innstillinger.json");
            File.WriteAllText(file, "gammel");
            using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.Equal(old, AppData.Find(root)); // i bruk: fortsett med den gamle
            Assert.Equal(folder, AppData.Find(root));
            Assert.Equal("gammel", File.ReadAllText(Path.Combine(folder, "innstillinger.json")));
            Directory.CreateDirectory(old);
            File.WriteAllText(file, "eldre");
            Assert.Equal(folder, AppData.Find(root));
            Assert.Equal("gammel", File.ReadAllText(Path.Combine(folder, "innstillinger.json")));
        }
        finally { Directory.Delete(root, true); }
    }
}

public class RepairTests
{
    [Theory]
    [InlineData("[=====   42.0%   ===  ]", 42)]
    [InlineData("Kontrollen er 7 % fullført.", 7)]
    [InlineData("Versjon: 10.0.26100", null)]
    [InlineData("400 %", null)]
    public void Prosent(string line, int? expected) => Assert.Equal(expected, (int?)Repairs.Percent(line));

    [Fact]
    public void Alle_reparasjoner_har_ekte_filer_og_kontroller()
    {
        foreach (var r in Repairs.All)
        {
            Assert.All(r.Steps, s => Assert.True(File.Exists(s.File), s.File));
            Assert.All(r.Checks, id => Assert.Contains(Checks.All, c => c.Id == id));
            Assert.Equal("Reparer", new FindingRow(new("", "", "", Severity.Ok, null, r.Id)).FixText);
        }
    }

    sealed class Lines : List<string>, IProgress<string> { public void Report(string value) => Add(value); }

    [Fact]
    public async Task Kjorer_alle_trinn_og_lagrer_logg()
    {
        var dir = Directory.CreateTempSubdirectory("pcrydder").FullName;
        try
        {
            var repair = Repairs.All[0] with
            {
                Steps = [new("feil", PowerShell.Exe, PowerShell.Arguments("'10.0 %'; throw 'æøå'"), System.Text.Encoding.UTF8),
                         new("mangler", @"C:\finnes\ikke.exe", []),
                         new("ok", PowerShell.Exe, PowerShell.Arguments("'ferdig'"), System.Text.Encoding.UTF8)],
            };
            var output = new Lines();
            var result = await Repairs.RunAsync(repair, new Progress<(string, double?)>(), dir, output);
            Assert.False(result.Ok);
            Assert.Equal([1, 2, 0], result.Steps.Select(s => s.ExitCode));
            Assert.Equal(("æøå", "ferdig"), (result.Steps[0].LastLine, result.Steps[2].LastLine));
            Assert.Contains("Avslutningskode: 1", File.ReadAllText(result.LogFile!));
            Assert.Null(Repairs.Running);
            Assert.Contains("ferdig", output);
            Assert.Contains("Avslutningskode: 2", output);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("Manual", 0, "stopp Spooler,slett,start Spooler Fax,Utskriftskøen er tømt.")]
    [InlineData("Disabled", 1, "Tjenesten «Utskriftskø» er deaktivert. Slå den på under Tjenester i Windows og prøv igjen.")]
    public void Utskriftskoen_tommes_mens_tjenesten_er_stoppet(string startType, int exitCode, string expected)
    {
        var dir = Directory.CreateTempSubdirectory("pcrydder").FullName;
        try
        {
            foreach (var name in new[] { "00002.SPL", "00002.SHD", "annet.txt" }) File.WriteAllText(Path.Combine(dir, name), "");
            var script = System.Text.Encoding.Unicode.GetString(Convert.FromBase64String(Repairs.All.Single(r => r.Id == Fix.ClearPrintQueue).Steps[0].Arguments[^1]));
            // Funksjonene går foran de ekte kommandoene, så ingen tjenester røres
            var (code, output, error) = PowerShell.Run($$"""
                function Get-Service {
                    [pscustomobject]@{ DisplayName = 'Utskriftskø'; StartType = '{{startType}}'; DependentServices = @([pscustomobject]@{ Name = 'Fax'; Status = 'Running' }) } |
                        Add-Member ScriptMethod WaitForStatus { } -PassThru
                }
                function Stop-Service($Name, [switch]$Force, [switch]$NoWait) { "stopp $Name" }
                function Start-Service($Name) { if (!(Get-ChildItem '{{dir}}' -Filter *.spl)) { 'slett' }; "start $Name" }
                function Get-ItemProperty { [pscustomobject]@{ DefaultSpoolDirectory = '{{dir}}' } }
                {{script}}
                """);
            Assert.Equal((exitCode, expected), (code, string.Join(",", (output + error).Split('\n', StringSplitOptions.TrimEntries))));
            Assert.Equal(exitCode == 0 ? 1 : 3, Directory.GetFiles(dir).Length);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Loggen_til_Windows_leses_mens_den_skrives()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "gammelt\n");
            var tail = new LogTail(file);
            Assert.Empty(tail.Read());
            using (var open = new StreamWriter(new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true })
            {
                open.Write("2026-12-23 06:41:16, Info                  CBS    Laster ned æøå\r\n2026-12-23 06:41:17, Error                 CSI    Feil\r\nhalv");
                Assert.Equal(["06:41:16  Laster ned æøå", "06:41:17  Error: Feil"], tail.Read());
                open.Write(" linje\n");
                Assert.Equal(["halv linje"], tail.Read());
                open.Write(string.Concat(Enumerable.Range(0, 20000).Select(i => $"linje {i}\n")));
                var many = tail.Read();
                Assert.Equal("linje 19999", many[^1]);
                Assert.All(many, l => Assert.StartsWith("linje ", l));
            }
            File.WriteAllText(file, "ny fil\n");
            Assert.Equal(["ny fil"], tail.Read());
        }
        finally { File.Delete(file); }
        Assert.Empty(new LogTail(@"C:\finnes\ikke.log").Read());
    }

    [Theory]
    [InlineData(2, 1, false)] // Windows stopper den selv når den er ferdig
    [InlineData(3, 1, false)]
    [InlineData(4, 1, true)]
    public void TrustedInstaller_varsles_bare_nar_den_er_deaktivert(int start, int status, bool problem) =>
        Assert.Equal(problem, Checks.Services([new("TrustedInstaller", start, status)]).Any(f => f.Id == "tjeneste:TrustedInstaller"));

    [Fact]
    public void Resultatet_lover_ikke_for_mye()
    {
        static Scan S(Severity s) => new(DateTime.Now, false, [new("x", "x", "", s)]);
        var ok = new RepairResult([("a", 0, "")], "log");
        string Title(RepairResult r, Severity before, Severity after) => RepairPage.Describe(Repairs.All[0], r, S(before), S(after)).Title;
        Assert.Equal("Problemet er løst", Title(ok, Severity.Warning, Severity.Ok));
        Assert.Equal("Reparasjonen er ferdig", Title(ok, Severity.Warning, Severity.Unknown));
        Assert.Contains("vises fortsatt", Title(ok, Severity.Warning, Severity.Warning));
        Assert.DoesNotContain("Før:", RepairPage.Describe(Repairs.All.Single(r => r.Id == Fix.RestartAudio), ok, new(DateTime.Now, true, []), new(DateTime.Now, true, [])).Text);
        Assert.Equal("Ikke alt gikk bra", Title(new([("a", 5, "")], null), Severity.Warning, Severity.Ok));
    }
}
