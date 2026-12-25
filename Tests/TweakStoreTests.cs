using Microsoft.Win32;
using PCRydder;

namespace Tests;

/// <summary>Bruker en egen testnøkkel og en midlertidig mappe, aldri de ekte innstillingene.</summary>
public sealed class TweakStoreTests : IDisposable
{
    readonly string key = @"Software\PC-Vaktmester-test-" + Guid.NewGuid();
    readonly string folder = Directory.CreateTempSubdirectory("pcrydder").FullName;
    readonly TweakStore store;

    public TweakStoreTests() => store = new(folder);

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(key, false);
        Directory.Delete(folder, true);
    }

    string StateFile => Path.Combine(folder, "innstillinger.json");
    string PreviousFile => Path.Combine(folder, "innstillinger.forrige.json");

    RegValue Value(string name, object? on, object? off, string sub = "") => new(RegistryHive.CurrentUser, key + sub, name, on, off);
    static Tweak Make(string id, params RegValue[] values) => new(id, TweakGroup.Customize, "Test", id, "", null, values);
    Tweak Simple(string id) => Make(id, Value(id, 1, 0));

    object? Get(string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(key);
        return k?.GetValue(name);
    }

    void Set(string name, object value)
    {
        using var k = Registry.CurrentUser.CreateSubKey(key);
        k.SetValue(name, value);
    }

    [Fact]
    public void Tilbakestiller_til_verdiene_fra_før_første_endring()
    {
        Set("tall", 7);
        Set("tekst", "egen");
        var tweak = Make("a", Value("tall", 1, 0), Value("tekst", "1", "0"), Value("mangler", 1, 0));
        Assert.False(store.CanRestore([tweak]));

        store.Apply(tweak, false);
        store.Apply(tweak, true);
        store.Apply(tweak, false);
        Assert.Equal((0, "0", 0), (Get("tall"), Get("tekst"), Get("mangler")));
        Assert.False(tweak.IsOn());

        var reopened = new TweakStore(folder); // appen er startet på nytt
        Assert.True(reopened.CanRestore([tweak]));
        Assert.Empty(reopened.Restore([tweak]));
        Assert.Equal((7, "egen", null), (Get("tall"), Get("tekst"), Get("mangler")));
        Assert.False(reopened.CanRestore([tweak]));
    }

    [Fact]
    public void Tilbakestiller_bare_det_som_er_valgt()
    {
        var (a, b) = (Simple("a"), Simple("b"));
        store.Apply(a, false);
        store.Apply(b, false);
        Assert.Empty(store.Restore([a]));
        Assert.Null(Get("a"));
        Assert.Equal(0, Get("b"));
        Assert.True(store.CanRestore([b]));
    }

    [Fact]
    public void Nøkkelen_fjernes_når_den_ikke_fantes_fra_før()
    {
        var menu = Make("meny", Value("", "", null, @"\InprocServer32")); // som klassisk høyreklikkmeny
        store.Apply(menu, true);
        using (var made = Registry.CurrentUser.OpenSubKey(key + @"\InprocServer32")) Assert.Equal("", made?.GetValue(""));
        Assert.Empty(store.Restore([menu]));
        using var left = Registry.CurrentUser.OpenSubKey(key + @"\InprocServer32");
        Assert.Null(left);
    }

    [Fact]
    public void Ukjent_format_endres_ikke()
    {
        Set("a", new byte[] { 1, 2 });
        Assert.Throws<IOException>(() => store.Apply(Simple("a"), false));
        Assert.Equal(new byte[] { 1, 2 }, Get("a"));
    }

    [Fact]
    public void Det_som_ikke_lar_seg_tilbakestille_kan_prøves_igjen()
    {
        var (on, locked) = (true, false);
        var stubborn = Make("s") with { Get = () => on, Set = v => on = locked ? throw new UnauthorizedAccessException() : v };
        var other = Simple("a");
        store.Apply(stubborn, false);
        store.Apply(other, false);
        locked = true;
        Assert.Equal([stubborn], store.Restore([stubborn, other]));
        Assert.Null(Get("a")); // feilen stoppet ikke resten
        locked = false;
        Assert.Empty(store.Restore([stubborn, other]));
        Assert.True(on);
    }

    [Fact]
    public void Kan_angre_selv_om_endringen_stoppet_halvveis()
    {
        var tweak = Make("a", Value("a", 1, 0)) with { Get = () => true, Set = _ => throw new UnauthorizedAccessException() };
        Assert.Throws<UnauthorizedAccessException>(() => store.Apply(tweak, false));
        Assert.True(store.CanRestore([tweak]));
    }

    [Fact]
    public void Oppdager_det_som_er_endret_utenfor_appen()
    {
        var tweak = Simple("a");
        store.Apply(tweak, false);
        Assert.Empty(store.GetChanged([tweak]));
        Set("a", 1);
        Assert.Equal([(tweak, false)], store.GetChanged([tweak]));
        store.Forget([tweak]);
        Assert.Empty(store.GetChanged([tweak]));
        Assert.True(store.CanRestore([tweak]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{\"Original\":{")]
    [InlineData("\0\0\0\0")] // vanlig etter strømbrudd
    [InlineData(null)] // filen er borte
    public void Bruker_forrige_versjon_når_filen_er_ødelagt(string? content)
    {
        Set("a", 7);
        Set("b", 8);
        var (a, b) = (Simple("a"), Simple("b"));
        store.Apply(a, false);
        store.Apply(b, false);
        Assert.False(store.UsesPrevious());
        if (content is null) File.Delete(StateFile); else File.WriteAllText(StateFile, content);

        var reopened = new TweakStore(folder);
        Assert.True(reopened.CanRestore([a]));
        Assert.True(reopened.UsesPrevious());
        reopened.Apply(a, true); // endring virker, og den ødelagte filen erstatter ikke den gode
        Assert.Contains("\"a\"", File.ReadAllText(PreviousFile));
        Assert.False(new TweakStore(folder).UsesPrevious()); // reparert
        Assert.Empty(reopened.Restore([a, b]));
        Assert.Equal((7, 8), (Get("a"), Get("b"))); // også den siste endringen kunne angres
    }

    [Fact]
    public void Endrer_ingenting_når_begge_versjonene_er_ødelagt()
    {
        var tweak = Simple("a");
        store.Apply(tweak, false);
        File.WriteAllText(StateFile, "x");
        File.WriteAllText(PreviousFile, "y");
        Assert.Throws<IOException>(() => store.Apply(tweak, true));
        Assert.Throws<IOException>(() => store.Restore([tweak]));
        Assert.Equal(0, Get("a"));
        Assert.Equal(("x", "y"), (File.ReadAllText(StateFile), File.ReadAllText(PreviousFile)));
    }

    [Fact]
    public void Låst_fil_gir_feil_i_stedet_for_eldre_versjon()
    {
        var tweak = Simple("a");
        store.Apply(tweak, false);
        using (File.Open(StateFile, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Throws<IOException>(() => store.Apply(tweak, true));
        Assert.Equal(0, Get("a"));
        Assert.False(store.UsesPrevious());
    }

    [Fact]
    public void Profil_viser_bare_det_som_er_annerledes()
    {
        var (a, b) = (Simple("a"), Simple("b"));
        var file = Path.Combine(folder, "profil.json");
        Profile.Export(file, [a, b, Simple("ukjent")]);
        store.Apply(a, false);
        Assert.Equal([(a, true)], Profile.Compare(file, [a, b]));
    }
}
