using System.Diagnostics;
using Microsoft.Win32;

namespace PCRydder;

public record StartupEntry(string Name, string Command, string Publisher, bool Enabled, bool AllUsers, string ApprovedKey)
{
    public string Details => string.Join("  •  ", new[] { Publisher, AllUsers ? "Alle brukere" : "" }.Where(s => s != ""));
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
            list.Add(new(name, command, GetPublisher(command), IsEnabled(hive, approved, name), allUsers, approved));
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

    static string GetPublisher(string command)
    {
        try
        {
            command = Environment.ExpandEnvironmentVariables(command).Trim();
            string exe;
            if (command.StartsWith('"')) exe = command.Split('"')[1];
            else
            {
                var end = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                exe = end < 0 ? command : command[..(end + 4)];
            }
            return File.Exists(exe) ? FileVersionInfo.GetVersionInfo(exe).CompanyName?.Trim() ?? "" : "(filen finnes ikke)";
        }
        catch (Exception) { return ""; } // bare pynt i listen
    }
}
