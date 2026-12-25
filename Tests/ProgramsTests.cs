using PCRydder;

namespace Tests;

public class ProgramsTests
{
    // Utklipp av ekte utskrift, med fremdrift på samme linje som overskriften
    const string Table = "   - \r   \\ \r                    \rName                 Id                    Version      Available\r\n" +
        "----------------------------------------------------------------\r\n" +
        "Notepad++ (64-bit)   Notepad++.Notepad++   8.9.1        8.9.9.1\r\n" +
        "Ubisoft Connect      Ubisoft.Connect       < 175.4      175.4.0\r\n" +
        "Nefarius Virtual Ga… ViGEm.ViGEmBus        1.17.333.0   1.22.0\r\n" +
        "3 upgrades available.\r\n" +
        "1 package(s) have version numbers that cannot be determined. Use --include-unknown to see all results.\r\n";

    [Fact]
    public void Leser_tabellen() => Assert.Equal(
        [
            new("Notepad++ (64-bit)", "Notepad++.Notepad++", "8.9.1", "8.9.9.1"),
            new("Ubisoft Connect", "Ubisoft.Connect", "< 175.4", "175.4.0"),
            new("Nefarius Virtual Ga…", "ViGEm.ViGEmBus", "1.17.333.0", "1.22.0"),
        ], Programs.Parse(Table));

    [Fact]
    public void Leser_kildekolonne_oversatte_overskrifter_og_flere_tabeller()
    {
        const string text = "Navn      ID          Versjon Tilgjengelig Kilde\n------------------------------------------------\nA B       Firma.A     1.0     2.0          winget\n1 oppgradering.\n\n" +
            "Disse må velges selv:\nNavn Id     Versjon Tilgjengelig Kilde\n--------------------------------------\nC    F.C    1       2            winget\n";
        Assert.Equal([new("A B", "Firma.A", "1.0", "2.0"), new("C", "F.C", "1", "2")], Programs.Parse(text));
    }

    [Fact]
    public void Brede_tegn_forskyver_ikke_kolonnene() => Assert.Equal(new("微信 PC", "Tencent.WeChat", "3.9", "4.0"),
        Assert.Single(Programs.Parse("Name       Id             Version Available\n------------------------------------------\n微信 PC    Tencent.WeChat 3.9     4.0\n")));

    [Theory]
    [InlineData("")]
    [InlineData("No installed package found matching input criteria.")]
    [InlineData("Name Id Version Available\n-------------------------\n")]
    public void Tom_liste(string output) => Assert.Empty(Programs.Parse(output));

    [Fact]
    public void Fyller_inn_kuttede_navn_bare_når_treffet_er_sikkert()
    {
        var cut = new ProgramUpdate("Microsoft Windows Desk…", "Microsoft.DotNet.DesktopRunt…", "8.0.12", "8.0.34");
        ProgramUpdate eight = new("Microsoft Windows Desktop Runtime 8", "Microsoft.DotNet.DesktopRuntime.8", "8.0.12", "8.0.34"),
            six = new("Microsoft Windows Desktop Runtime 6", "Microsoft.DotNet.DesktopRuntime.6", "6.0.1", "6.0.2");
        Assert.Equal(eight, Programs.Complete(cut, [six, eight]));
        Assert.Equal(cut, Programs.Complete(cut, [six with { Installed = "8.0.12" }, eight])); // to mulige: ikke gjett
        Assert.Equal(cut, Programs.Complete(cut, []));
    }

    [Fact]
    public async Task Én_tillatelse_holder_for_flere_programmer()
    {
        var serving = Task.CompletedTask;
        var (starts, installed) = (0, new List<string>());
        using (var admin = await AdminUpdates.StartAsync(name =>
        {
            starts++;
            serving = AdminUpdates.ServeAsync(name, id =>
            {
                installed.Add(id);
                return id == "Uten.Winget" ? throw new IOException() : Task.FromResult(id == "I.Bruk" ? unchecked((int)0x8A150101) : 0);
            });
            return true;
        }))
        {
            Assert.Equal(0, await admin!.InstallAsync("Firma.A"));
            Assert.Equal(unchecked((int)0x8A150101), await admin.InstallAsync("I.Bruk"));
            Assert.Equal(AdminUpdates.NoWinget, await admin.InstallAsync("Uten.Winget"));
        }
        await serving.WaitAsync(TimeSpan.FromSeconds(10)); // kopien avslutter når appen kobler fra
        Assert.Equal(1, starts);
        Assert.Equal(["Firma.A", "I.Bruk", "Uten.Winget"], installed);
    }

    [Fact]
    public async Task Nei_til_tillatelsen_gir_ingen_kopi() => Assert.Null(await AdminUpdates.StartAsync(_ => false));

    [Theory]
    [InlineData(0x8A150101, "i bruk")]
    [InlineData(0x8A15010C, "avbrutt")]
    [InlineData(0x8A150056, "administrator")]
    [InlineData(0x80004005, "0x80004005")]
    public void Forklarer_feil(uint code, string text) => Assert.Contains(text, Programs.Explain(unchecked((int)code)));
}
