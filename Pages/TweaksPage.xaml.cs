using System.ComponentModel;
using System.Security;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace PCRydder.Pages;

public record TweakRow(Tweak Tweak, bool On)
{
    public string Badge => Tweak.Recommended switch { true => "Anbefalt: på", false => "Anbefalt: av", null => "Valgfritt" };
}

public partial class TweaksPage : UserControl
{
    readonly MainWindow window;
    bool updating;

    public TweaksPage(MainWindow window)
    {
        this.window = window;
        InitializeComponent();
        Power.ItemsSource = PowerMode.Modes.Select(m => m.Name).ToList();
        Reload();
    }

    void Reload()
    {
        updating = true;
        List.ItemsSource = Tweaks.All.Select(t => new TweakRow(t, t.Get())).ToList();
        RestoreButton.IsEnabled = File.Exists(Tweaks.BackupFile);
        var mode = PowerMode.Get();
        PowerCard.Visibility = mode is null ? Visibility.Collapsed : Visibility.Visible;
        Power.SelectedIndex = Array.FindIndex(PowerMode.Modes, m => m.Id == mode);
        updating = false;
    }

    async Task TryAsync(Action change)
    {
        string? error = null;
        try { change(); }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException or IOException or Win32Exception or JsonException) { error = e.Message; }
        Reload();
        if (error is not null) await window.TellAsync("Kunne ikke endre innstillingen", error);
    }

    async void ToggleClick(object sender, RoutedEventArgs e)
    {
        var row = (TweakRow)((FrameworkElement)sender).DataContext;
        await TryAsync(() => Tweaks.Apply(row.Tweak, !row.On));
    }

    async void RecommendClick(object sender, RoutedEventArgs e)
    {
        var changes = Tweaks.All.Where(t => t.Recommended is { } r && t.Get() != r).ToList();
        if (changes.Count == 0)
        {
            await window.TellAsync("Alt er i orden", "Alle anbefalte innstillinger er allerede i bruk.");
            return;
        }
        var text = string.Join("\n", changes.Select(t => $"•  {t.Name}: {(t.Recommended!.Value ? "slås på" : "slås av")}")) +
            "\n\nDu kan angre med «Tilbakestill».";
        if (await window.AskAsync("Bruke anbefalte innstillinger?", text, "Bruk"))
            await TryAsync(() => changes.ForEach(t => Tweaks.Apply(t, t.Recommended!.Value)));
    }

    async void RestoreClick(object sender, RoutedEventArgs e)
    {
        if (await window.AskAsync("Tilbakestille?", "Bryterne settes slik de var før du endret noe i PC-Rydder. Strømmodus påvirkes ikke.", "Tilbakestill"))
            await TryAsync(Tweaks.Restore);
    }

    async void PowerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updating || Power.SelectedIndex < 0) return;
        var ok = PowerMode.Set(PowerMode.Modes[Power.SelectedIndex].Id);
        Reload();
        if (!ok) await window.TellAsync("Kunne ikke endre strømmodus", "Strømplanen du bruker, støtter kanskje ikke dette valget.");
    }
}
