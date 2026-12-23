using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace PCRydder.Pages;

public partial class BackupPage : UserControl
{
    const string FileFilter = "PC-Vaktmester-profil (*.json)|*.json";
    readonly MainWindow window;

    public BackupPage(MainWindow window)
    {
        this.window = window;
        InitializeComponent();
        PointButton.IsEnabled = MainWindow.IsAdmin;
        if (!MainWindow.IsAdmin) PointText.Text += " Krever administrator.";
        Loaded += (_, _) => Reload();
    }

    void Reload() => RestoreButton.IsEnabled = TweakStore.Default.CanRestore(Tweaks.All);

    async void PointClick(object sender, RoutedEventArgs e)
    {
        Busy.Visibility = Visibility.Visible;
        Cards.IsEnabled = false;
        var (result, error) = await Task.Run(RestorePoint.Create);
        Busy.Visibility = Visibility.Hidden;
        Cards.IsEnabled = true;
        await (result switch
        {
            RestorePointResult.Created => window.TellAsync("Gjenopprettingspunktet er laget", "Du finner det i Windows under Systemgjenoppretting."),
            RestorePointResult.TooRecent => window.TellAsync("Ikke laget nå", "Windows lager normalt bare ett punkt per døgn, og det finnes trolig et fra det siste døgnet."),
            _ => window.TellAsync("Kunne ikke lage gjenopprettingspunkt", error + "\n\nSjekk at systembeskyttelse er slått på. Åpne Systemgjenoppretting på denne siden."),
        });
    }

    async void ExportClick(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Title = "Lagre profil", Filter = FileFilter, FileName = "PC-Vaktmester-profil.json" };
        if (dialog.ShowDialog(window) != true) return;
        try { Profile.Export(dialog.FileName, Tweaks.All); }
        catch (Exception ex) when (TweakStore.IsExpected(ex)) { await window.TellAsync("Kunne ikke lagre profilen", ex.Message); return; }
        await window.TellAsync("Profilen er lagret", dialog.FileName);
    }

    async void ImportClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Åpne profil", Filter = FileFilter };
        if (dialog.ShowDialog(window) != true) return;
        List<(Tweak Tweak, bool On)> all;
        try { all = Profile.Compare(dialog.FileName, Tweaks.All); }
        catch (System.Text.Json.JsonException) { await window.TellAsync("Kunne ikke lese profilen", "Filen er ikke en gyldig PC-Vaktmester-profil."); return; }
        catch (Exception ex) when (TweakStore.IsExpected(ex)) { await window.TellAsync("Kunne ikke lese profilen", ex.Message); return; }

        var changes = all.Where(c => c.Tweak.Usable).ToList();
        var locked = all.Count - changes.Count;
        var note = locked == 0 ? "" : $"\n\nStart appen som administrator for å bruke {locked} til.";
        if (changes.Count == 0)
        {
            await window.TellAsync("Ingenting å endre", "Innstillingene du kan endre nå, er allerede som i profilen." + note);
            return;
        }
        if (await window.AskAsync("Bruke profilen?", MainWindow.Describe(changes) + note, "Bruk"))
            await window.ApplyAsync(changes);
        Reload();
    }

    async void RestoreClick(object sender, RoutedEventArgs e)
    {
        if (await window.AskAsync("Tilbakestille alle brytere?", "Alt under Ytelse, Personvern og Tilpasning settes slik det var før du endret det i PC-Vaktmester. Strømmodus påvirkes ikke.", "Tilbakestill"))
            await window.RestoreAsync(Tweaks.All);
        Reload();
    }
}
