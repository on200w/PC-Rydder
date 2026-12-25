using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json;
using Microsoft.Win32;

namespace PCRydder;

public enum TweakGroup { Performance, Privacy, Customize }

/// <summary>
/// En registerverdi og hva den skal være når funksjonen er på og av. null betyr at verdien slettes.
/// AlsoOff er andre verdier som også betyr «av».
/// </summary>
public record RegValue(RegistryHive Hive, string Key, string Name, object? On, object? Off, bool DefaultOn = true, object? AlsoOff = null)
{
    // Policies-nøklene er skrivebeskyttet for vanlige brukere, også under HKEY_CURRENT_USER.
    public bool NeedsAdmin => Hive != RegistryHive.CurrentUser || Key.Contains(@"\Policies\", StringComparison.OrdinalIgnoreCase);

    public object? Read()
    {
        using var root = RegistryKey.OpenBaseKey(Hive, RegistryView.Registry64);
        using var key = root.OpenSubKey(Key);
        return key?.GetValue(Name);
    }

    public bool IsOn()
    {
        var value = Read();
        if (value is null) return DefaultOn;
        if (value.Equals(Off) || value.Equals(AlsoOff)) return false;
        return value.Equals(On) || DefaultOn;
    }

    public void Write(object? value)
    {
        using var root = RegistryKey.OpenBaseKey(Hive, RegistryView.Registry64);
        if (value is not null)
        {
            using var key = root.CreateSubKey(Key);
            key.SetValue(Name, value, value is int ? RegistryValueKind.DWord : RegistryValueKind.String);
            return;
        }
        bool empty;
        using (var key = root.OpenSubKey(Key, writable: true))
        {
            if (key is null) return;
            key.DeleteValue(Name, throwOnMissingValue: false);
            empty = key.ValueCount == 0 && key.SubKeyCount == 0;
        }
        // Noen innstillinger (klassisk høyreklikkmeny) gjelder så lenge nøkkelen finnes, selv om den er tom.
        if (empty) root.DeleteSubKey(Key, throwOnMissingSubKey: false);
    }
}

/// <summary>
/// En Windows-funksjon som kan slås av og på. Recommended er null når det er smak og behag.
/// Bruker enten Values eller, for det som ikke ligger i registeret, Get og Set.
/// </summary>
public record Tweak(string Id, TweakGroup Group, string Category, string Name, string Description, bool? Recommended, params RegValue[] Values)
{
    public Func<bool>? Get { get; init; }
    public Action<bool>? Set { get; init; }

    public bool NeedsAdmin => Values.Any(v => v.NeedsAdmin);
    public bool Usable => MainWindow.IsAdmin || !NeedsAdmin;

    public bool IsOn() => Get?.Invoke() ?? Values.Any(v => v.IsOn());

    public void Write(bool on)
    {
        Set?.Invoke(on);
        foreach (var v in Values) v.Write(on ? v.On : v.Off);
    }
}

/// <summary>En registerverdi slik den var før første endring. Number og Text er begge null hvis den ikke fantes.</summary>
public record SavedValue(RegistryHive Hive, string Key, string Name, int? Number, string? Text)
{
    public bool Matches(RegValue v) => Hive == v.Hive && Name == v.Name && Key.Equals(v.Key, StringComparison.OrdinalIgnoreCase);
}

public class TweakState
{
    /// <summary>Opprinnelig av/på for innstillinger uten registerverdier, og fra PC-Rydder 2.0.</summary>
    public Dictionary<string, bool> Original { get; set; } = [];
    public List<SavedValue> Values { get; set; } = [];
    /// <summary>Det brukeren sist valgte. Brukes til å oppdage at Windows har endret noe.</summary>
    public Dictionary<string, bool> Wanted { get; set; } = [];
}

/// <summary>
/// Endrer innstillinger, og tar vare på hvordan de var fra før.
/// Kall Broadcast.SettingsChanged én gang når alle endringene er gjort.
/// </summary>
public class TweakStore(string folder)
{
    public static readonly TweakStore Default = new(AppData.Folder);

    string StateFile => Path.Combine(folder, "innstillinger.json");
    string PreviousFile => Path.Combine(folder, "innstillinger.forrige.json");
    string OldBackup => Path.Combine(folder, "opprinnelig.json"); // fra versjon 2.0

    bool usedPrevious;

    /// <summary>Om den forrige versjonen av filen er tatt i bruk, fordi den nyeste er ødelagt eller borte.</summary>
    public bool UsesPrevious()
    {
        TryLoad();
        return usedPrevious;
    }

    /// <summary>Null hvis filen mangler eller innholdet er ødelagt. En låst fil gir feil, for den kan være helt fin.</summary>
    static TweakState? Read(string file)
    {
        if (!File.Exists(file)) return null;
        try { return JsonSerializer.Deserialize<TweakState>(File.ReadAllText(file)); }
        catch (JsonException) { return null; }
    }

    TweakState Load()
    {
        if (Read(StateFile) is { } state) return state;
        if (Read(PreviousFile) is { } previous)
        {
            usedPrevious = true;
            return previous;
        }
        // Å begynne på nytt ville lagret dagens verdier som de opprinnelige
        if (File.Exists(StateFile) || File.Exists(PreviousFile))
            throw new IOException($"Sikkerhetskopien av innstillingene er ødelagt, så ingenting ble endret. Den ligger i {folder}.");
        return File.Exists(OldBackup)
            ? new() { Original = JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllText(OldBackup)) ?? [] }
            : new();
    }

    void Save(TweakState state)
    {
        Directory.CreateDirectory(folder);
        var temp = StateFile + ".tmp";
        using (var stream = File.Create(temp))
        {
            JsonSerializer.Serialize(stream, state);
            stream.Flush(flushToDisk: true); // ellers kan et strømbrudd ødelegge begge versjonene
        }
        if (Read(StateFile) is not null) File.Move(StateFile, PreviousFile, overwrite: true); // en ødelagt fil skal ikke erstatte en god
        File.Move(temp, StateFile, overwrite: true);
        File.Delete(OldBackup); // innholdet er nå med i StateFile
    }

    public void Apply(Tweak tweak, bool on)
    {
        var state = Load();
        if (!state.Original.ContainsKey(tweak.Id))
        {
            if (tweak.Get is not null) state.Original[tweak.Id] = tweak.IsOn();
            foreach (var v in tweak.Values.Where(v => !state.Values.Any(s => s.Matches(v))))
                state.Values.Add(v.Read() switch
                {
                    null => new(v.Hive, v.Key, v.Name, null, null),
                    int i => new(v.Hive, v.Key, v.Name, i, null),
                    string s => new(v.Hive, v.Key, v.Name, null, s),
                    _ => throw new IOException($"«{tweak.Name}» er lagret i et ukjent format og ble ikke endret."),
                });
        }
        Save(state); // før endringen, så den alltid kan angres
        tweak.Write(on);
        state.Wanted[tweak.Id] = on;
        Save(state);
    }

    public bool CanRestore(IEnumerable<Tweak> tweaks)
    {
        var state = TryLoad();
        return tweaks.Any(t => HasOriginal(state, t));
    }

    static bool HasOriginal(TweakState state, Tweak t) =>
        state.Original.ContainsKey(t.Id) || state.Values.Any(s => t.Values.Any(s.Matches));

    /// <summary>Setter tilbake slik det var før første endring. Returnerer dem som ikke lot seg endre.</summary>
    public List<Tweak> Restore(IEnumerable<Tweak> tweaks)
    {
        var state = Load();
        var failed = new List<Tweak>();
        foreach (var t in tweaks.Where(t => HasOriginal(state, t)).ToList())
        {
            try
            {
                foreach (var s in state.Values.Where(s => t.Values.Any(s.Matches)).ToList())
                    t.Values.First(s.Matches).Write((object?)s.Number ?? s.Text);
                if (state.Original.TryGetValue(t.Id, out var on) && t.IsOn() != on) t.Write(on);
            }
            catch (Exception e) when (IsExpected(e)) { failed.Add(t); continue; }
            state.Values.RemoveAll(s => t.Values.Any(s.Matches));
            state.Original.Remove(t.Id);
            state.Wanted.Remove(t.Id);
        }
        Save(state);
        return failed;
    }

    /// <summary>Innstillinger som ikke lenger er slik brukeren valgte, for eksempel etter en Windows-oppdatering.</summary>
    public List<(Tweak Tweak, bool Wanted)> GetChanged(IEnumerable<Tweak> tweaks)
    {
        var wanted = TryLoad().Wanted;
        return [.. tweaks.Where(t => wanted.TryGetValue(t.Id, out var on) && t.IsOn() != on).Select(t => (t, wanted[t.Id]))];
    }

    /// <summary>Godtar innstillingene slik de er nå.</summary>
    public void Forget(IEnumerable<Tweak> tweaks)
    {
        var state = Load();
        foreach (var t in tweaks) state.Wanted.Remove(t.Id);
        Save(state);
    }

    TweakState TryLoad()
    {
        try { return Load(); }
        catch (Exception e) when (IsExpected(e)) { return new(); }
    }

    public static bool IsExpected(Exception e) =>
        e is UnauthorizedAccessException or SecurityException or IOException or JsonException or System.ComponentModel.Win32Exception;
}

/// <summary>Profil: en fil med av/på for hver innstilling, som kan brukes på en annen PC.</summary>
public static class Profile
{
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static void Export(string file, IEnumerable<Tweak> tweaks) =>
        File.WriteAllText(file, JsonSerializer.Serialize(tweaks.ToDictionary(t => t.Id, t => t.IsOn()), Options));

    /// <summary>Leser filen og returnerer det som er annerledes på denne PC-en. Ukjente innstillinger hoppes over.</summary>
    public static List<(Tweak Tweak, bool On)> Compare(string file, IEnumerable<Tweak> tweaks)
    {
        var saved = JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllText(file)) ?? [];
        return [.. tweaks.Where(t => saved.TryGetValue(t.Id, out var on) && t.IsOn() != on).Select(t => (t, saved[t.Id]))];
    }
}

static class Broadcast
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessageTimeoutW(IntPtr window, uint message, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);

    [DllImport("shell32.dll")]
    static extern void SHChangeNotify(int id, uint flags, IntPtr item1, IntPtr item2);

    /// <summary>Ber oppgavelinjen, Utforsker og åpne programmer lese innstillingene på nytt.</summary>
    public static void SettingsChanged() => Task.Run(() =>
    {
        foreach (var area in new[] { "TraySettings", "ImmersiveColorSet", "Policy" })
            SendMessageTimeoutW(0xFFFF, 0x001A, 0, area, 2, 200, out _); // WM_SETTINGCHANGE til alle vinduer
        SHChangeNotify(0x08000000, 0, 0, 0); // SHCNE_ASSOCCHANGED
    });
}
