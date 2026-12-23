using System.Security;
using System.Windows;
using System.Windows.Controls;

namespace PCRydder.Pages;

public partial class StartupPage : UserControl
{
    readonly MainWindow window;

    public StartupPage(MainWindow window)
    {
        this.window = window;
        InitializeComponent();
        Reload();
    }

    void Reload()
    {
        var entries = Startup.GetEntries();
        var normal = entries.Where(e => !e.IsImportant).ToList();
        var important = entries.Where(e => e.IsImportant).ToList();
        List.ItemsSource = normal;
        ImportantList.ItemsSource = important;
        Status.Text = $"{normal.Count(e => e.Enabled)} av {normal.Count} er på. Slå av dem du ikke trenger med en gang."
            + (important.Count > 0 ? " Drivere og annet viktig ligger nederst." : "");

        var off = important.Count(e => !e.Enabled);
        ImportantPanel.Visibility = important.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ImportantTitle.Text = $"Drivere, sikkerhet og Windows: {important.Count}"
            + (off > 0 ? $", {off} er av" : "");
    }

    void ShowClick(object sender, RoutedEventArgs e)
    {
        var show = ImportantList.Visibility != Visibility.Visible;
        ImportantList.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ShowButton.Content = show ? "Skjul" : "Vis";
    }

    async void ToggleClick(object sender, RoutedEventArgs e)
    {
        var entry = (StartupEntry)((FrameworkElement)sender).DataContext;
        if (entry is { IsImportant: true, Enabled: true })
        {
            Reload(); // bryteren skal stå på til brukeren har bekreftet
            if (!await window.AskAsync($"Slå av {entry.Name}?", Warning(entry), "Slå av likevel", "La stå på")) return;
        }
        var denied = false;
        try { Startup.SetEnabled(entry, !entry.Enabled); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException) { denied = true; }
        Reload();
        if (denied)
            await window.TellAsync("Krever administrator", $"{entry.Name} gjelder alle brukere på PC-en. Trykk «Start som administrator» nede til venstre for å endre det.");
    }

    static string Warning(StartupEntry entry) => entry.Important switch
    {
        "Sikkerhet" => "Dette ser ut til å være et sikkerhetsprogram. Slår du det av, kan PC-en bli dårligere beskyttet mot virus.",
        "Driver" => "Dette ser ut til å høre til en driver. Slår du det av, kan lyd, skjerm, styreflate eller hurtigtaster slutte å virke som de skal.",
        _ => "Dette er en del av Windows. Slår du det av, kan noe i Windows slutte å virke som det skal.",
    } + "\n\nEr du usikker, la det stå på. Du kan slå det på igjen her.";

    void OpenSettings(object sender, RoutedEventArgs e) => Shell.Start("ms-settings:startupapps");
}
