using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace PCRydder.Pages;

public class ProgramItem(ProgramUpdate program) : INotifyPropertyChanged
{
    bool isChecked;
    public event PropertyChangedEventHandler? PropertyChanged;
    public ProgramUpdate Program => program;
    public bool Checked
    {
        get => isChecked;
        set { isChecked = value; PropertyChanged?.Invoke(this, new(nameof(Checked))); }
    }
    // winget skriver «< 1.2» når den bare vet at versjonen er eldre
    public string Versions => $"{(program.Installed.StartsWith('<') ? "Eldre enn " + program.Installed.TrimStart('<', ' ') : program.Installed)}  →  {program.Available}";
}

public partial class ProgramsPage : UserControl
{
    readonly MainWindow window;
    List<ProgramItem> items = [];
    bool updating, stop;

    public ProgramsPage(MainWindow window)
    {
        this.window = window;
        InitializeComponent();
        _ = LoadAsync();
    }

    async Task LoadAsync()
    {
        items = [];
        List.ItemsSource = items;
        SetBusy(true, "Ser etter nye versjoner...");
        string? problem = null;
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            items = [.. (await Task.Run(() => Programs.FindAsync(limit.Token))).Select(p => new ProgramItem(p))];
            foreach (var item in items) item.PropertyChanged += (_, _) => UpdateStatus(); // virker også når skjermlesere krysser av
            List.ItemsSource = items;
        }
        catch (OperationCanceledException) { problem = "Søket tok for lang tid. Sjekk nettet og prøv igjen."; }
        catch (IOException e) { problem = "Kunne ikke søke: " + e.Message; }
        SetBusy(false);
        if (problem is not null) Status.Text = problem;
    }

    void SetBusy(bool busy, string text = "")
    {
        Busy.Visibility = busy ? Visibility.Visible : Visibility.Hidden;
        List.IsEnabled = SearchButton.IsEnabled = !busy;
        UpdateStatus();
        if (!busy) return;
        AllButton.IsEnabled = false;
        UpdateButton.IsEnabled = updating && !stop;
        Status.Text = text;
    }

    void UpdateStatus()
    {
        var count = items.Count(i => i.Checked);
        UpdateButton.Content = updating ? "Stopp etter denne" : "Oppdater valgte";
        UpdateButton.IsEnabled = count > 0;
        AllButton.IsEnabled = items.Count > 0;
        AllButton.Content = items.Count > 0 && count == items.Count ? "Velg ingen" : "Velg alle";
        Status.Text = items.Count == 0 ? "Fant ingen nye versjoner" : $"{count} av {items.Count} valgt";
    }

    async void SearchClick(object sender, RoutedEventArgs e) => await LoadAsync();

    void AllClick(object sender, RoutedEventArgs e)
    {
        var on = items.Any(i => !i.Checked);
        foreach (var item in items) item.Checked = on;
        UpdateStatus();
    }

    async void UpdateClick(object sender, RoutedEventArgs e)
    {
        if (updating) { stop = true; UpdateButton.IsEnabled = false; return; }

        var chosen = items.Where(i => i.Checked).Select(i => i.Program).ToList();
        if (MainWindow.Running is { } other) { await window.TellAsync("Vent litt", $"«{other}» er ikke ferdig ennå."); return; }
        var text = "Lagre arbeidet ditt og lukk programmene først. Noen installasjoner lukker programmet selv." +
            (MainWindow.IsAdmin ? "" : " Trenger noen av dem administrator, spør Windows én gang for alle.") +
            " Du godtar lisensvilkårene til programmene, og en oppdatering kan ikke angres her.\n\n" +
            string.Join("\n", chosen.Select(p => $"•  {p.Name}: {p.Available}"));
        if (!await window.AskAsync(chosen.Count == 1 ? "Oppdatere programmet?" : $"Oppdatere {chosen.Count} programmer?", text, "Oppdater")) return;

        (updating, stop) = (true, false);
        var (done, restart, failed) = (0, new List<string>(), new List<string>());
        try
        {
            SetBusy(true, "Klargjør oppdateringen...");
            var (needAdmin, admin) = MainWindow.IsAdmin ? ([], null) : await Programs.PrepareAsync(chosen);
            using var _ = admin;
            for (var i = 0; i < chosen.Count && !stop; i++)
            {
                var elevate = needAdmin.Contains(chosen[i].Id);
                if (elevate && admin is null) { failed.Add($"•  {chosen[i].Name}: Trenger tillatelse som administrator."); continue; }
                SetBusy(true, $"Oppdaterer {chosen[i].Name}" + (chosen.Count > 1 ? $" ({i + 1} av {chosen.Count})..." : "..."));
                try
                {
                    var (outcome, why) = await Programs.UpdateAsync(chosen[i], elevate ? admin : null);
                    if (outcome == UpdateOutcome.Failed) { failed.Add($"•  {chosen[i].Name}: {why}"); continue; }
                    done++;
                    if (outcome == UpdateOutcome.NeedsRestart) restart.Add($"•  {chosen[i].Name}");
                }
                catch (IOException error) { failed.Add($"•  {chosen[i].Name}: {error.Message}"); }
            }
        }
        catch (IOException error) { failed.AddRange(chosen.Select(p => $"•  {p.Name}: {error.Message}")); } // winget mangler
        finally { updating = false; }

        var skipped = chosen.Count - done - failed.Count;
        var parts = new List<string>();
        if (failed.Count > 0) parts.Add("Disse ble ikke oppdatert:\n" + string.Join("\n", failed));
        if (restart.Count > 0) parts.Add("Start PC-en på nytt for å fullføre:\n" + string.Join("\n", restart));
        if (skipped > 0) parts.Add($"{(skipped == 1 ? "1 program" : $"{skipped} programmer")} ble ikke startet fordi du stoppet.");
        await LoadAsync();
        await window.TellAsync(chosen.Count == 1 ? (done == 1 ? "Programmet er oppdatert" : "Programmet ble ikke oppdatert") : $"{done} av {chosen.Count} programmer ble oppdatert",
            parts.Count > 0 ? string.Join("\n\n", parts) : "Åpne programmene på nytt for å bruke den nye versjonen.");
    }

    void WindowsUpdateClick(object sender, RoutedEventArgs e) => Shell.Start("ms-settings:windowsupdate");
    void StoreClick(object sender, RoutedEventArgs e) => Shell.Start("ms-windows-store://downloadsandupdates");
}
