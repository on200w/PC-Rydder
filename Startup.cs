using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PCRydder;

public record StartupEntry(string Name, string Command, string Publisher, bool Enabled, bool AllUsers, string ApprovedKey)
{
    /// <summary>Hvorfor programmet bør stå på, eller tomt når det trygt kan slås av.</summary>
    public string Important { get; init; } = "";
    public bool IsImportant => Important != "";
    public string Details => string.Join("  •  ", new[] { Important, Publisher, AllUsers ? "Alle brukere" : "" }.Where(s => s != ""));
}

/// <summary>
/// Oppstartsprogrammer. Av/på lagres på samme sted som Oppgavebehandling bruker (StartupApproved),
/// så ingenting slettes og alt kan slås på igjen.
/// </summary>
public static class Startup
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunKey32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    static RegistryKey Hive(bool allUsers) => RegistryKey.OpenBaseKey(
        allUsers ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);

    public static List<StartupEntry> GetEntries()
    {
        var list = new List<StartupEntry>();
        AddRegistry(list, false, RunKey, "Run");
        AddRegistry(list, true, RunKey, "Run");
        AddRegistry(list, true, RunKey32, "Run32");
        AddFolder(list, false, Environment.SpecialFolder.Startup);
        AddFolder(list, true, Environment.SpecialFolder.CommonStartup);
        return [.. list.OrderByDescending(e => e.Enabled).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    static void AddRegistry(List<StartupEntry> list, bool allUsers, string key, string approved)
    {
        using var hive = Hive(allUsers);
        using var run = hive.OpenSubKey(key);
        if (run is null) return;
        foreach (var name in run.GetValueNames())
        {
            if (name == "" || run.GetValue(name)?.ToString() is not { Length: > 0 } command) continue;
            var (exe, publisher) = (GetExe(command), GetPublisher(command));
            list.Add(new(name, command, publisher, IsEnabled(hive, approved, name), allUsers, approved) { Important = WhyImportant(exe, publisher) });
        }
    }

    static void AddFolder(List<StartupEntry> list, bool allUsers, Environment.SpecialFolder folder)
    {
        var path = Environment.GetFolderPath(folder);
        if (!Directory.Exists(path)) return;
        using var hive = Hive(allUsers);
        foreach (var file in Directory.EnumerateFiles(path))
        {
            var name = Path.GetFileName(file);
            if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
            list.Add(new(name, file, "", IsEnabled(hive, "StartupFolder", name), allUsers, "StartupFolder"));
        }
    }

    static bool IsEnabled(RegistryKey hive, string approved, string name)
    {
        using var key = hive.OpenSubKey(Approved + approved);
        // Oddetall i første byte = slått av. Mangler verdien, er programmet på.
        return key?.GetValue(name) is not byte[] { Length: > 0 } data || (data[0] & 1) == 0;
    }

    public static void SetEnabled(StartupEntry entry, bool enabled)
    {
        var data = new byte[12];
        data[0] = (byte)(enabled ? 2 : 3);
        if (!enabled) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(data, 4);
        using var hive = Hive(entry.AllUsers);
        using var key = hive.CreateSubKey(Approved + entry.ApprovedKey, writable: true);
        key.SetValue(entry.Name, data, RegistryValueKind.Binary);
    }

    public const string Missing = "(filen finnes ikke)";

    // Disse kan starte hva som helst, så plasseringen sier ikke noe om hva oppføringen er
    static readonly string[] Launchers = ["rundll32", "regsvr32", "cmd", "powershell", "wscript", "cscript", "mshta", "msiexec", "explorer", "conhost", "OneDriveSetup"];

    static readonly Regex Security = new(@"\b(Avast|AVG|Avira|Bitdefender|ESET|F-Secure|WithSecure|G DATA|Gen Digital|Kaspersky|Malwarebytes|McAfee|Norton|NortonLifeLock|Panda Security|Sophos|Symantec|Trend Micro|Webroot)\b", RegexOptions.IgnoreCase);
    static readonly Regex Drivers = new(@"\b(Advanced Micro Devices|Alps|AMD|Conexant|Dolby|DTS|ELAN|Elantech|Goodix|Intel|NVIDIA|Realtek|Synaptics|Wacom|Waves Audio)\b", RegexOptions.IgnoreCase);

    /// <summary>
    /// Kjenner igjen sikkerhetsprogrammer, drivere og deler av Windows. Bare filer i mapper som krever administrator
    /// regnes som viktige, slik at et program i brukermappen ikke kan utgi seg for å være en driver.
    /// </summary>
    public static string WhyImportant(string exe, string publisher)
    {
        if (publisher == Missing) return ""; // starter uansett ikke
        var windows = IsIn(exe, Environment.SpecialFolder.Windows);
        if (!windows && !IsIn(exe, Environment.SpecialFolder.ProgramFiles) && !IsIn(exe, Environment.SpecialFolder.ProgramFilesX86)) return "";
        if (Launchers.Contains(Path.GetFileNameWithoutExtension(exe), StringComparer.OrdinalIgnoreCase)) return "";
        if (Security.IsMatch(publisher) || Path.GetFileName(exe).StartsWith("SecurityHealth", StringComparison.OrdinalIgnoreCase)) return "Sikkerhet";
        if (Drivers.IsMatch(publisher) || exe.Contains(@"\DriverStore\", StringComparison.OrdinalIgnoreCase)) return "Driver";
        return windows ? "Del av Windows" : "";
    }

    static bool IsIn(string file, Environment.SpecialFolder folder) =>
        Environment.GetFolderPath(folder) is { Length: > 0 } path && file.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase);

    /// <summary>Programfilen i en kommando med eller uten anførselstegn og argumenter.</summary>
    public static string GetExe(string command)
    {
        command = Environment.ExpandEnvironmentVariables(command).Trim();
        if (command.StartsWith('"')) return command.Split('"')[1];
        var end = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return end < 0 ? command : command[..(end + 4)];
    }

    static string GetPublisher(string command)
    {
        try
        {
            var exe = GetExe(command);
            return File.Exists(exe) ? FileVersionInfo.GetVersionInfo(exe).CompanyName?.Trim() ?? "" : Missing;
        }
        catch (Exception) { return ""; } // bare pynt i listen
    }
}
