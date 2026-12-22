using System.Windows;
using System.Windows.Controls;

namespace PCRydder.Pages;

/// <summary>Commands kjøres som administrator i et synlig vindu. Open åpner et program eller en innstillingsside.</summary>
public record Tool(string Icon, string Name, string Description, string? Commands = null, string? Open = null)
{
    public string Button => Commands is null ? "Åpne" : "Kjør";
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
        if (tool.Open is not null) { Shell.Start(tool.Open); return; }
        if (await window.AskAsync(tool.Name + "?", tool.Description + "\n\nDet åpnes et eget vindu der du kan følge med. Ikke slå av PC-en før det er ferdig.", "Kjør"))
            Shell.Start(Path.Combine(Environment.SystemDirectory, "cmd.exe"), tool.Arguments, admin: true);
    }
}
