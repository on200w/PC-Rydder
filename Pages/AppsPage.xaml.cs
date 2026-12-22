using System.Windows;
using System.Windows.Controls;

namespace PCRydder.Pages;

public class AppItem(InstalledApp app)
{
    public InstalledApp App => app;
    public bool Checked { get; set; }
}

public partial class AppsPage : UserControl
{
    readonly MainWindow window;
    List<AppItem> items = [];

    public AppsPage(MainWindow window)
    {
        this.window = window;
        InitializeComponent();
        _ = LoadAsync();
    }

    async Task LoadAsync()
    {
        SetBusy(true, "Leter etter apper...");
        try
        {
            items = [.. (await Task.Run(Apps.GetInstalled)).Select(a => new AppItem(a))];
            List.ItemsSource = items;
            SetBusy(false);
        }
        catch (Exception e) when (e is System.Text.Json.JsonException || TweakStore.IsExpected(e))
        {
            SetBusy(false);
            Status.Text = "Kunne ikke hente listen over apper: " + e.Message;
        }
    }

    void SetBusy(bool busy, string text = "")
    {
        Busy.Visibility = busy ? Visibility.Visible : Visibility.Hidden;
        List.IsEnabled = !busy;
        UpdateStatus();
        if (busy) { RemoveButton.IsEnabled = false; Status.Text = text; }
    }

    void UpdateStatus()
    {
        var count = items.Count(i => i.Checked);
        RemoveButton.IsEnabled = count > 0;
        Status.Text = items.Count == 0 ? "Fant ingen apper å fjerne" : $"{count} av {items.Count} valgt";
    }

    void CheckClick(object sender, RoutedEventArgs e) => UpdateStatus();
    void OpenSettings(object sender, RoutedEventArgs e) => Shell.Start("ms-settings:appsfeatures");

    async void RemoveClick(object sender, RoutedEventArgs e)
    {
        var chosen = items.Where(i => i.Checked).Select(i => i.App).ToList();
        var text = string.Join("\n", chosen.Select(a => $"•  {a.Name}: {a.Description}")) +
            "\n\nAppene fjernes bare for deg. Innhold som bare er lagret i en app, blir også borte.";
        if (!await window.AskAsync(chosen.Count == 1 ? "Fjerne appen?" : $"Fjerne {chosen.Count} apper?", text, "Fjern")) return;

        var failed = new List<string>();
        foreach (var app in chosen)
        {
            SetBusy(true, $"Fjerner {app.Name}...");
            if (await Task.Run(() => Apps.Remove(app)) is { } error) failed.Add($"•  {app.Name}: {error}");
        }
        await LoadAsync();
        if (failed.Count > 0)
            await window.TellAsync($"{chosen.Count - failed.Count} av {chosen.Count} apper ble fjernet", "Disse kunne ikke fjernes:\n" + string.Join("\n", failed));
    }
}
