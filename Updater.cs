using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32;

namespace PCRydder;

/// <summary>Changes er det som er nytt siden versjonen brukeren har, klart til å vises.</summary>
public record Release(Version Version, string Url, long Size, string Sha256, string Changes = "");

/// <summary>Ser etter nye versjoner på GitHub og bytter ut programfilen.</summary>
public static class Updater
{
    /// <summary>Første argument når den nye filen startes for å ta plassen til den gamle.</summary>
    public const string InstallArgument = "--oppdater";
    /// <summary>Lages av release.yml. En vanlig fil, fordi GitHubs API bare tillater 60 spørsmål i timen per nettadresse.</summary>
    const string Latest = "https://github.com/on200w/PC-Vaktmester/releases/latest/download/oppdatering.json";
    const string Asset = "PC-Vaktmester.exe";
    static readonly HttpClient Http = CreateClient(new HttpClientHandler());

    public static Version Current { get; } = Normalize(typeof(Updater).Assembly.GetName().Version!);

    /// <summary>Den nye filen lastes ned ved siden av programmet. Da vet vi også at mappen kan skrives til.</summary>
    static string NewFile => Path.ChangeExtension(Environment.ProcessPath!, ".ny.exe");

    static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    public static HttpClient CreateClient(HttpMessageHandler handler)
    {
        var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("PC-Vaktmester"); // GitHub krever en User-Agent
        return http;
    }

    public static Task<(bool Ok, Release? Newer)> CheckAsync() => CheckAsync(Http);

    /// <summary>Ok er false hvis vi ikke fikk noe brukbart svar. Newer er null hvis det ikke finnes noe nyere.</summary>
    public static async Task<(bool Ok, Release? Newer)> CheckAsync(HttpClient http)
    {
        try { return (true, Parse(await http.GetStringAsync(Latest), Current)); }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException or InvalidOperationException) { return (false, null); }
    }

    public static Release? Parse(string json, Version current)
    {
        using var doc = JsonDocument.Parse(json);
        if (!Version.TryParse(doc.RootElement.GetProperty("tag_name").GetString()?.TrimStart('v'), out var tag)) return null;
        var version = Normalize(tag);
        if (version <= current) return null;
        foreach (var a in doc.RootElement.GetProperty("assets").EnumerateArray())
        {
            // Uten kontrollsum kan ikke filen kontrolleres, og da tilbys den ikke
            if (a.GetProperty("name").GetString() == Asset && a.TryGetProperty("digest", out var d) && d.GetString() is { } digest && digest.StartsWith("sha256:"))
                return new(version, a.GetProperty("browser_download_url").GetString()!, a.GetProperty("size").GetInt64(), digest["sha256:".Length..],
                    doc.RootElement.TryGetProperty("changes", out var c) && c.ValueKind == JsonValueKind.String ? ChangesSince(c.GetString()!, current) : "");
        }
        return null;
    }

    /// <summary>Punktene fra Nytt.md for versjoner som er nyere enn current.</summary>
    public static string ChangesSince(string text, Version current)
    {
        var result = new List<string>();
        var include = false;
        foreach (var line in text.Split('\n').Select(l => l.Trim()))
        {
            if (line.StartsWith("## ")) include = Version.TryParse(line[3..], out var v) && Normalize(v) > current;
            else if (include && line.StartsWith("- ")) result.Add("•  " + line[2..]);
        }
        return string.Join("\n", result);
    }

    /// <summary>
    /// Holder versjonen under «Installerte apper» i Windows riktig, også når appen har oppdatert seg selv.
    /// Gjør ingenting for den portable utgaven, som ikke ligger i mappen det ble installert til.
    /// </summary>
    public static void RegisterVersion(string exe, Version version, string key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PC-Vaktmester_is1")
    {
        try
        {
            using var app = Registry.CurrentUser.OpenSubKey(key, writable: true);
            if (app?.GetValue("InstallLocation") is not string folder || folder == ""
                || !Path.GetFullPath(Path.Combine(folder, Asset)).Equals(Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase)) return;
            if (app.GetValue("DisplayVersion") as string != version.ToString()) app.SetValue("DisplayVersion", version.ToString());
        }
        catch (Exception e) when (TweakStore.IsExpected(e)) { } // bare til pynt, så appen skal starte uansett
    }

    /// <summary>Laster ned og kontrollerer den nye versjonen. Returnerer hvor den ligger.</summary>
    public static async Task<string> DownloadAsync(Release release, IProgress<int> progress)
    {
        var file = NewFile;
        await DownloadAsync(Http, release, file, progress);
        return file;
    }

    public static async Task DownloadAsync(HttpClient http, Release release, string file, IProgress<int> progress)
    {
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var output = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                using var response = await http.GetAsync(release.Url, HttpCompletionOption.ResponseHeadersRead);
                response.EnsureSuccessStatusCode();
                await using var input = await response.Content.ReadAsStreamAsync();
                using var stalled = new CancellationTokenSource();
                var buffer = new byte[1 << 17];
                long done = 0;
                while (true)
                {
                    stalled.CancelAfter(TimeSpan.FromSeconds(30)); // gjelder hver bit, så trege linjer får tid nok
                    var read = await input.ReadAsync(buffer, stalled.Token);
                    if (read == 0) break;
                    hash.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read));
                    done += read;
                    progress.Report((int)Math.Min(100, 100 * done / Math.Max(1, release.Size)));
                }
            }
            if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Filen ble ikke lastet ned riktig, og er slettet.");
        }
        catch
        {
            TryDelete(file);
            throw;
        }
    }

    /// <summary>Starter den nye filen, som bytter ut denne når appen er lukket.</summary>
    public static bool StartInstall(string newFile) =>
        Shell.Start(newFile, $"{InstallArgument} {Environment.ProcessId} \"{Environment.ProcessPath}\"");

    /// <summary>Kjøres av den nye filen: venter til den gamle appen er lukket, og kopierer seg selv over den.</summary>
    public static void Install(int oldProcess, string target)
    {
        try
        {
            using var old = Process.GetProcessById(oldProcess);
            old.WaitForExit(TimeSpan.FromSeconds(30));
        }
        catch (ArgumentException) { } // allerede lukket

        var copy = target + ".tmp";
        try
        {
            // Kopien gjøres ferdig før byttet, så den gamle filen er hel hvis noe går galt
            File.Copy(Environment.ProcessPath!, copy, true);
            for (var attempt = 1; ; attempt++)
            {
                try { File.Move(copy, target, true); return; }
                catch (Exception e) when (IsFileError(e) && attempt < 20) { Thread.Sleep(250); } // antivirus kan holde filen litt
            }
        }
        catch
        {
            TryDelete(copy);
            throw;
        }
    }

    /// <summary>Fjerner filen fra forrige oppdatering. Den kan være i bruk et øyeblikk etter omstarten.</summary>
    public static async Task CleanUpAsync()
    {
        for (var i = 0; i < 10 && !TryDelete(NewFile); i++) await Task.Delay(500);
    }

    public static bool IsFileError(Exception e) => e is IOException or UnauthorizedAccessException;

    static bool TryDelete(string file)
    {
        try { File.Delete(file); return true; }
        catch (Exception e) when (IsFileError(e)) { return false; }
    }
}
