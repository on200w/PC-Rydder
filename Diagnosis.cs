using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace PCRydder;

/// <summary>Unknown betyr at noe ikke kunne sjekkes. Det skal aldri vises som friskt.</summary>
public enum Severity { Ok, Info, Unknown, Warning, Critical }

/// <summary>Hva brukeren kan gjøre med et funn. En fast liste, slik at lagrede skanninger aldri kan starte noe annet.</summary>
public enum Fix
{
    None, RepairSystem, RepairDisk, FlushDns, ResetWinsock, ClearUpdateCache, ClearPrintQueue, RestartAudio, RestartBluetooth, // reparasjoner i Repairs.All
    Admin, FreeSpace, WindowsUpdate, StoreUpdates, Devices, Reliability, Services, Network, MemoryTest, Activation,
    Antivirus, Firewall, DeviceSecurity, Encryption, InstalledApps,
}

/// <summary>Id er lik fra gang til gang for samme problem, slik at skanninger kan sammenlignes.</summary>
public record Finding(string Id, string Title, string Text, Severity Severity, string? Details = null, Fix Fix = Fix.None)
{
    public string Check { get; init; } = "";
}

public record Check(string Id, string Name, Func<CancellationToken, Task<IReadOnlyList<Finding>>> Run);

public record Scan(DateTime Time, bool Admin, List<Finding> Findings)
{
    [JsonIgnore] public int Critical => Findings.Count(f => f.Severity == Severity.Critical);
    [JsonIgnore] public int Warnings => Findings.Count(f => f.Severity == Severity.Warning);
    [JsonIgnore] public int Unknown => Findings.Count(f => f.Severity == Severity.Unknown);

    [JsonIgnore] public string Summary =>
        Critical + Warnings == 0 ? "Ingen problemer funnet" + (Unknown > 0 ? $", {Unknown} ikke sjekket" : "")
        : $"{Critical} kritisk, {(Warnings == 1 ? "1 advarsel" : $"{Warnings} advarsler")}" + (Unknown > 0 ? $", {Unknown} ikke sjekket" : "");

    /// <summary>Problemer fra forrige skanning som er borte. Kontroller som ikke fikk svar denne gangen, regnes ikke som løst.</summary>
    public List<Finding> SolvedSince(Scan previous) =>
        [.. previous.Findings.Where(p => p.Severity >= Severity.Warning
            && Findings.Any(f => f.Check == p.Check)
            && !Findings.Any(f => f.Check == p.Check && (f.Severity == Severity.Unknown || f.Id == p.Id)))];
}

public static class Diagnosis
{
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    /// <summary>Kjører kontrollene samtidig. En kontroll som feiler eller henger, gir «ukjent» og stopper ikke resten.</summary>
    public static async Task<Scan> RunAsync(IReadOnlyList<Check> checks, IProgress<string>? done, CancellationToken cancel, TimeSpan? timeout = null)
    {
        var results = await Task.WhenAll(checks.Select(async check =>
        {
            var findings = await RunOneAsync(check, timeout ?? Timeout, cancel);
            done?.Report(check.Name);
            return findings.Select(f => f with { Check = check.Id });
        }));
        cancel.ThrowIfCancellationRequested();
        return new(DateTime.Now, MainWindow.IsAdmin, [.. results.SelectMany(r => r).OrderByDescending(f => f.Severity)]);
    }

    static async Task<IReadOnlyList<Finding>> RunOneAsync(Check check, TimeSpan timeout, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(timeout);
        try { return await Task.Run(() => check.Run(limit.Token), limit.Token).WaitAsync(limit.Token); }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return Failed("Kontrollen brukte for lang tid."); }
        catch (Exception e) { return Failed(e.Message); }

        Finding[] Failed(string why) =>
            [new(check.Id + "-ukjent", $"{check.Name}: kunne ikke sjekkes", "PC-Vaktmester fikk ikke svar fra Windows, så tilstanden er ukjent.", Severity.Unknown, why)];
    }
}

public static class AppData
{
    /// <summary>Her ligger sikkerhetskopier, helsesjekker og logger.</summary>
    public static readonly string Folder = Find(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    /// <summary>Appen het PC-Rydder til og med 3.0. Mappen flyttes, slik at gamle endringer fortsatt kan angres.</summary>
    public static string Find(string root)
    {
        var (folder, old) = (Path.Combine(root, "PC-Vaktmester"), Path.Combine(root, "PC-Rydder"));
        if (Directory.Exists(folder) || !Directory.Exists(old)) return folder;
        try { Directory.Move(old, folder); return folder; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return old; } // prøver igjen ved neste oppstart
    }
}

/// <summary>Tidligere skanninger på denne PC-en. Bare de siste beholdes.</summary>
public class ScanHistory(string folder)
{
    const int Keep = 20;
    public static ScanHistory Default { get; } = new(AppData.Folder);

    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    string FilePath => Path.Combine(folder, "skanninger.json");

    /// <summary>Nyeste først. En skadet eller utilgjengelig fil gir tom historikk.</summary>
    public List<Scan> Load()
    {
        try
        {
            var scans = JsonSerializer.Deserialize<List<Scan?>>(File.ReadAllText(FilePath), Json) ?? [];
            return [.. scans.OfType<Scan>().Where(s => s.Findings is not null && s.Findings.All(f => f is not null))];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }

    public void Add(Scan scan)
    {
        Directory.CreateDirectory(folder);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(Load().Prepend(scan).Take(Keep), Json));
        File.Move(temp, FilePath, overwrite: true);
    }

    public void Clear() => File.Delete(FilePath);
}

public static class Report
{
    public static string ToText(Scan scan)
    {
        var s = new StringBuilder();
        s.AppendLine("Helsesjekk fra PC-Vaktmester").AppendLine(scan.Time.ToString("d. MMMM yyyy HH:mm", Norwegian));
        s.AppendLine(scan.Summary).AppendLine($"Kjørt som administrator: {(scan.Admin ? "ja" : "nei")}");
        foreach (var f in scan.Findings)
        {
            s.AppendLine().AppendLine($"[{Name(f.Severity)}] {f.Title}").AppendLine(f.Text);
            if (f.Details is not null) s.AppendLine(f.Details);
        }
        return s.ToString();
    }

    public static string ToJson(Scan scan) => JsonSerializer.Serialize(scan, ScanHistory.Json);

    public static Scan WithoutPersonalInfo(Scan scan) => scan with
    {
        Findings = [.. scan.Findings.Select(f => f with { Id = Clean(f.Id), Title = Clean(f.Title), Text = Clean(f.Text), Details = f.Details is null ? null : Clean(f.Details) })],
    };

    static string Clean(string text) => Clean(text, Environment.UserName, Environment.MachineName);

    /// <summary>Fjerner brukernavn, maskinnavn, brukermapper og IP-adresser.</summary>
    public static string Clean(string text, string user, string machine)
    {
        text = Regex.Replace(text, @"(?<=\\Users\\)[^\\\r\n""]+", "<bruker>", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"\b\d{1,3}(\.\d{1,3}){3}\b", "<ip-adresse>");
        foreach (var (name, label) in new[] { (machine, "<pc>"), (user, "<bruker>") })
            if (name.Length > 0)
                text = Regex.Replace(text, $@"(?<!\w){Regex.Escape(name)}(?!\w)", label, RegexOptions.IgnoreCase);
        return text;
    }

    public static readonly CultureInfo Norwegian = CultureInfo.GetCultureInfo("nb-NO");

    public static string Name(Severity s) => s switch
    {
        Severity.Critical => "Kritisk", Severity.Warning => "Advarsel", Severity.Unknown => "Ukjent", Severity.Info => "Til info", _ => "I orden",
    };
}
