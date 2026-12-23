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

/// <summary>Verktøy som følger med Windows, vist på siden de hører til.</summary>
public partial class ToolList : UserControl
{

    static readonly Tool Explorer = new("\uE72C", "Start Utforsker på nytt", "Hjelper når oppgavelinjen henger, eller når en endring ikke vises med en gang.", RestartExplorer: true);

    static readonly Dictionary<PageId, Tool[]> All = new()
    {
        [PageId.Repair] =
        [
            Explorer,
            new("\uE9D9", "Oppgavebehandling", "Se hva som bruker prosessor, minne og disk akkurat nå.", Open: "taskmgr.exe"),
            new("\uE772", "Enhetsbehandling", "Finn maskinvare med manglende eller defekte drivere.", Open: "devmgmt.msc"),
            new("\uE9D2", "Pålitelighetslogg", "Se når programmer og Windows har krasjet, dag for dag.", Open: "perfmon.exe", OpenArguments: "/rel"),
            new("\uE950", "Minnetest", "Sjekker om minnet (RAM) har feil. PC-en må starte på nytt.", Open: "mdsched.exe"),
        ],
        [PageId.Clean] =
        [
            new("\uEA99", "Rydd gamle Windows-komponenter", "Fjerner erstattede versjoner av systemfiler etter oppdateringer. Kan ta lang tid.", Commands: "dism /Online /Cleanup-Image /StartComponentCleanup"),
            new("\uEDA2", "Optimaliser systemdisken", "TRIM for SSD eller defragmentering for harddisk. Windows velger riktig metode.", Commands: "defrag %SystemDrive% /O /U"),
            new("\uE8B7", "Lagringssensor", "La Windows rydde automatisk fremover.", Open: "ms-settings:storagepolicies"),
        ],
        [PageId.Customize] = [Explorer],
        [PageId.Backup] = [new("\uE777", "Systemgjenoppretting", "Gå tilbake til et punkt, eller slå på systembeskyttelse.", Open: "SystemPropertiesProtection.exe")],
    };

    public ToolList() => InitializeComponent();

    /// <summary>Siden verktøyene hører til.</summary>
    public PageId Page { set => List.ItemsSource = All[value]; }

    async void RunClick(object sender, RoutedEventArgs e)
    {
        var tool = (Tool)((FrameworkElement)sender).DataContext;
        var window = (MainWindow)Window.GetWindow(this);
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
