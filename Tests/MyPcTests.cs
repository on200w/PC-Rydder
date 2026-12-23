using PCRydder;

namespace Tests;

public class MyPcTests
{
    static readonly MyPc.Data Empty = new(null, null, null, null, null, null, null, null, null);
    const long GB = 1L << 30;

    static PcPart One(MyPc.Data data, string kind) => Assert.Single(MyPc.Describe(data), p => p.Kind == kind);

    [Fact]
    public void Det_som_ikke_kan_leses_vises_som_ukjent()
    {
        var parts = MyPc.Describe(Empty);
        Assert.Equal(["Prosessor", "Skjermkort", "Minne (RAM)", "Hovedkort", "Disk", "Windows"], parts.Select(p => p.Kind));
        Assert.All(parts.Where(p => p.Kind != "Minne (RAM)"), p => Assert.Equal("Ukjent", p.Name));
    }

    [Fact]
    public void Virtuelle_skjermer_er_ikke_skjermkort()
    {
        var part = One(Empty with
        {
            Gpus = [new("Meta Virtual Monitor", @"ROOT\DISPLAY\0000", null, null, null, null, null), new("Radeon RX 5500 XT", @"PCI\VEN_1002", "32.0", 8 * GB, 1920, 1080, 144)],
        }, "Skjermkort");
        Assert.Equal("Radeon RX 5500 XT", part.Name);
        Assert.Equal("8 GB skjermminne, 1920 × 1080 ved 144 Hz, driver 32.0", part.Details);
    }

    [Fact]
    public void Viser_skjermkortet_når_alle_er_virtuelle() =>
        Assert.Equal("Microsoft Basic Display Adapter", One(Empty with { Gpus = [new("Microsoft Basic Display Adapter", @"ROOT\BASICDISPLAY\0000", null, null, null, null, null)] }, "Skjermkort").Name);

    [Fact]
    public void Minne_oppsummeres()
    {
        var part = One(Empty with { Rams = [new(8 * GB, 26, 3200), new(8 * GB, 26, 3200)], Slots = 4 }, "Minne (RAM)");
        Assert.Equal(("16 GB DDR4", "2 × 8 GB, 3200 MT/s, 2 av 4 plasser i bruk"), (part.Name, part.Details));
    }

    [Fact]
    public void Fylltekst_fra_hovedkortet_skjules() =>
        Assert.DoesNotContain(MyPc.Describe(Empty with { Computers = [new("System manufacturer", "System Product Name")] }), p => p.Kind == "Modell");

    [Theory]
    [InlineData("LENOVO", "ThinkPad X1", "LENOVO ThinkPad X1")]
    [InlineData("HP", "HP EliteBook 840", "HP EliteBook 840")]
    [InlineData("Default string", "NUC 13", "NUC 13")]
    public void Modell_gjentar_ikke_produsenten(string maker, string model, string expected) =>
        Assert.Equal(expected, One(Empty with { Computers = [new(maker, model)] }, "Modell").Name);

    [Fact]
    public void Teksten_som_kopieres_har_en_linje_per_del() =>
        Assert.Equal($"Prosessor: Ryzen 7 (8 kjerner){Environment.NewLine}Disk: Ukjent",
            MyPc.ToText([new("", "Prosessor", "Ryzen 7", "8 kjerner"), new("", "Disk", "Ukjent", "")]));

    [Fact]
    public void Kan_lese_PCen_testen_kjører_på()
    {
        var parts = MyPc.Read();
        Assert.NotEqual("Ukjent", parts.First(p => p.Kind == "Prosessor").Name);
        Assert.StartsWith("Windows", parts.First(p => p.Kind == "Windows").Name);
        Assert.DoesNotContain(Environment.MachineName, MyPc.ToText(parts), StringComparison.OrdinalIgnoreCase);
    }
}
