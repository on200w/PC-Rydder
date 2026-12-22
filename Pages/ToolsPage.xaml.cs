using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace PCRydder.Pages;

/// <summary>Commands kjøres som administrator i et synlig vindu. Open åpner et program eller en innstillingsside.</summary>
public record Tool(string Icon, string Name, string Description, string? Commands = null, string? Open = null, string OpenArguments = "", bool RestartExplorer = false)
{
    public string Button => Open is not null ? "Åpne" : "Kjør";
    public string Arguments => $"/k \"{Commands} & echo. & echo Ferdig. Du kan lukke vinduet.\"";
}

public partial class ToolsPage : UserControl
{
    readonly MainWindow window;

    public static readonly Tool[] All =
    [
        new("\uEDA2", "Optimaliser systemdisken", "TRIM for SSD eller defragmentering for harddisk. Windows velger riktig metode.", Commands: "defrag %SystemDrive% /O /U"),
        new("\uE90F", "Reparer Windows-filer", "Finner og reparerer skadede systemfiler. Kan ta lang tid og trenger internett.", Commands: "dism /Online /Cleanup-Image /RestoreHealth & sfc /scannow"),
        new("\uEA99", "Rydd gamle Windows-komponenter", "Fjerner erstattede versjoner av systemfiler etter oppdateringer. Kan ta lang tid.", Commands: "dism /Online /Cleanup-Image /StartComponentCleanup"),
        new("\uE774", "Tøm DNS-buffer", "Kan hjelpe når enkelte nettsider ikke vil laste.", Commands: "ipconfig /flushdns"),
        new("\uE72C", "Start Utforsker på nytt", "Hjelper når oppgavelinjen henger, eller etter endringer under Tilpasning.", RestartExplorer: true),
        new("\uE896", "Oppdater programmer", "Oppdaterer alle programmer Windows Package Manager kjenner. Lagre arbeidet ditt og lukk programmene først.", Commands: "winget upgrade --all"),
        new("\uEDA2", "Sjekk systemdisken for feil", "Leter etter feil i filsystemet mens Windows kjører.", Commands: "chkdsk %SystemDrive% /scan"),
        new("\uE9D2", "Pålitelighetslogg", "Se når programmer og Windows har krasjet, dag for dag.", Open: "perfmon.exe", OpenArguments: "/rel"),
        new("\uE950", "Minnetest", "Sjekker om minnet (RAM) har feil. PC-en må starte på nytt.", Open: "mdsched.exe"),
        new("\uE772", "Enhetsbehandling", "Finn maskinvare med manglende eller defekte drivere.", Open: "devmgmt.msc"),
        new("\uE74D", "Avinstaller programmer", "Fjern programmer du ikke bruker lenger.", Open: "ms-settings:appsfeatures"),
        new("\uE8B7", "Lagringssensor", "La Windows rydde automatisk fremover.", Open: "ms-settings:storagepolicies"),
        new("\uE895", "Windows Update", "Se etter oppdateringer og nye drivere.", Open: "ms-settings:windowsupdate"),
        new("\uE9D9", "Oppgavebehandling", "Se hva som bruker prosessor, minne og disk akkurat nå.", Open: "taskmgr.exe"),
        new("\uE777", "Systemgjenoppretting", "Lag et gjenopprettingspunkt før større endringer.", Open: "SystemPropertiesProtection.exe"),
    ];

    public ToolsPage(MainWindow window)
    {
        this.window = window;
        InitializeComponent();
        List.ItemsSource = All;
    }

    async void RunClick(object sender, RoutedEventArgs e)
    {
        var tool = (Tool)((FrameworkElement)sender).DataContext;
        if (tool.Open is not null) { Shell.Start(tool.Open, tool.OpenArguments); return; }
        if (tool.RestartExplorer)
        {
            if (await window.AskAsync(tool.Name + "?", "Åpne mapper i Utforsker lukkes, og oppgavelinjen blir borte et øyeblikk. Vent til filkopiering er ferdig.", "Start på nytt"))
                await RestartExplorerAsync();
            return;
        }
        if (await window.AskAsync(tool.Name + "?", tool.Description + "\n\nDet åpnes et eget vindu der du kan følge med. Ikke slå av PC-en før det er ferdig.", "Kjør"))
            Shell.Start(Path.Combine(Environment.SystemDirectory, "cmd.exe"), tool.Arguments, admin: true);
    }

    static async Task RestartExplorerAsync()
    {
        using var self = Process.GetCurrentProcess();
        List<Process> Find() => [.. Process.GetProcessesByName("explorer").Where(p => p.SessionId == self.SessionId)];

        foreach (var p in Find())
        {
            using (p)
            {
                try { p.Kill(); }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } // alt avsluttet
            }
        }
        await Task.Delay(3000); // Windows starter normalt Utforsker igjen selv
        if (Find().Count == 0) Shell.Start("explorer.exe");
    }
}
