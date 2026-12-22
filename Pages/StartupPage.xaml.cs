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
        List.ItemsSource = entries;
        Status.Text = $"{entries.Count(e => e.Enabled)} av {entries.Count} er på. La sikkerhet, lyd og drivere stå på.";
    }

    async void ToggleClick(object sender, RoutedEventArgs e)
    {
        var entry = (StartupEntry)((FrameworkElement)sender).DataContext;
        var denied = false;
        try { Startup.SetEnabled(entry, !entry.Enabled); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException) { denied = true; }
        Reload();
        if (denied)
            await window.TellAsync("Krever administrator", $"{entry.Name} gjelder alle brukere på PC-en. Trykk «Start som administrator» nede til venstre for å endre det.");
    }

    void OpenSettings(object sender, RoutedEventArgs e) => Shell.Start("ms-settings:startupapps");
}
