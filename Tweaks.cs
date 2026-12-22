using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace PCRydder;

/// <summary>En Windows-innstilling som kan slås av og på. Recommended er null når det er smak og behag.</summary>
public record Tweak(string Id, string Name, string Description, bool? Recommended, Func<bool> Get, Action<bool> Set);

public static class Tweaks
{
    const string CV = @"Software\Microsoft\Windows\CurrentVersion\";

    public static readonly IReadOnlyList<Tweak> All =
    [
        new("animations", "Animasjoner", "Slå av for at vinduer og menyer skal åpnes med en gang", null, Animations.Get, Animations.Set),
        Reg("transparency", "Gjennomsiktighet", "Slå av for å avlaste grafikken på svakere PC-er", null, CV + @"Themes\Personalize", "EnableTransparency", true),
        Reg("gamemode", "Spillmodus", "Prioriterer spillet foran bakgrunnsoppgaver mens du spiller", true, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", true),
        Reg("recording", "Spillopptak i bakgrunnen", "Tar opp hele tiden mens du spiller, og kan gi lavere FPS", false, CV + "GameDVR", "HistoricalCaptureEnabled", false),
        Reg("silentapps", "Automatisk installerte forslag", "Lar Windows installere foreslåtte apper uten å spørre", false, CV + "ContentDeliveryManager", "SilentInstalledAppsEnabled", true),
        Reg("tips", "Tips og forslag", "Varsler med tips om hvordan du bruker Windows", false, CV + "ContentDeliveryManager", "SubscribedContent-338389Enabled", true),
        Reg("startads", "Anbefalinger i Start-menyen", "Tips, snarveier og foreslåtte apper i Start", false, CV + @"Explorer\Advanced", "Start_IrisRecommendations", true),
        Reg("highlights", "Søkehøydepunkter", "Bilder og nyheter fra nettet i søkefeltet", false, CV + "SearchSettings", "IsDynamicSearchBoxEnabled", true),
    ];

    /// <summary>Innstilling lagret som 0/1 under HKEY_CURRENT_USER.</summary>
    public static Tweak Reg(string id, string name, string description, bool? recommended, string key, string value, bool defaultOn) =>
        new(id, name, description, recommended,
            () =>
            {
                using var k = Registry.CurrentUser.OpenSubKey(key);
                return k?.GetValue(value) is int i ? i != 0 : defaultOn;
            },
            on =>
            {
                using var k = Registry.CurrentUser.CreateSubKey(key);
                k.SetValue(value, on ? 1 : 0, RegistryValueKind.DWord);
            });

    // ---- Slik det var før første endring ----

    public static readonly string BackupFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PC-Rydder", "opprinnelig.json");

    public static void Apply(Tweak tweak, bool on) => Apply(tweak, on, All, BackupFile);

    public static void Apply(Tweak tweak, bool on, IReadOnlyList<Tweak> all, string backup)
    {
        if (!File.Exists(backup))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
            File.WriteAllText(backup, JsonSerializer.Serialize(all.ToDictionary(t => t.Id, t => t.Get())));
        }
        tweak.Set(on);
    }

    public static void Restore() => Restore(All, BackupFile);

    public static void Restore(IReadOnlyList<Tweak> all, string backup)
    {
        var saved = JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllText(backup)) ?? [];
        foreach (var t in all)
            if (saved.TryGetValue(t.Id, out var on) && t.Get() != on) t.Set(on);
        File.Delete(backup);
    }
}

public static class Animations
{
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfoW(uint action, uint param, ref int value, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfoW(uint action, uint param, IntPtr value, uint flags);

    public static bool Get()
    {
        var on = 1;
        SystemParametersInfoW(0x1042, 0, ref on, 0); // SPI_GETCLIENTAREAANIMATION
        return on != 0;
    }

    public static void Set(bool on)
    {
        // SPI_SETCLIENTAREAANIMATION. 3 = lagre og varsle åpne programmer
        if (!SystemParametersInfoW(0x1043, 0, (IntPtr)(on ? 1 : 0), 3)) throw new Win32Exception();
    }
}

/// <summary>Strømmodus når PC-en er koblet til strøm (samme valg som i Innstillinger).</summary>
public static class PowerMode
{
    public static readonly (string Name, Guid Id)[] Modes =
    [
        ("Best strømeffektivitet", new("961cc777-2547-4f9d-8174-7d86181b8a7a")),
        ("Balansert", Guid.Empty),
        ("Best ytelse", new("ded574b5-45a0-4f42-8737-46345c09c238")),
    ];

    [DllImport("powrprof.dll")]
    static extern uint PowerGetUserConfiguredACPowerMode(out Guid mode);

    [DllImport("powrprof.dll")]
    static extern uint PowerSetUserConfiguredACPowerMode(in Guid mode);

    /// <summary>Null hvis denne Windows-versjonen eller strømplanen ikke støtter strømmodus.</summary>
    public static Guid? Get()
    {
        try { return PowerGetUserConfiguredACPowerMode(out var mode) == 0 ? mode : null; }
        catch (EntryPointNotFoundException) { return null; }
    }

    public static bool Set(Guid mode)
    {
        try { return PowerSetUserConfiguredACPowerMode(mode) == 0; }
        catch (EntryPointNotFoundException) { return false; }
    }
}
