using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace PCRydder.Pages;

public class TweakRow(Tweak tweak) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public Tweak Tweak => tweak;
    public bool On { get; private set; } = tweak.IsOn();
    public string Badge => tweak.Recommended switch { true => "Anbefalt: på", false => "Anbefalt: av", null => "Valgfritt" };
    public Visibility AdminVisibility => tweak.Usable ? Visibility.Collapsed : Visibility.Visible;

    public void Refresh()
    {
        On = tweak.IsOn();
        PropertyChanged?.Invoke(this, new(nameof(On)));
    }

    public bool Matches(string text) =>
        $"{tweak.Name} {tweak.Description} {tweak.Category}".Contains(text, StringComparison.CurrentCultureIgnoreCase);
}

public record TweakSection(string Name, List<TweakRow> Rows);

/// <summary>Viser alle innstillingene i en gruppe. Brukes av Ytelse, Personvern og Tilpasning.</summary>
public partial class TweaksPage : UserControl
{
    readonly MainWindow window;
    readonly List<Tweak> tweaks;
    readonly List<TweakRow> rows;
    readonly bool showPower, showExplorer;
    bool updating;

    public TweaksPage(MainWindow window, TweakGroup group, string title, string subtitle)
    {
        this.window = window;
        InitializeComponent();
        Heading.Text = title;
        Subtitle.Text = subtitle;
        tweaks = Tweaks.In(group);
        rows = [.. tweaks.Select(t => new TweakRow(t))];
        showPower = group == TweakGroup.Performance && PowerMode.Get() is not null;
        showExplorer = group == TweakGroup.Customize;
        Power.ItemsSource = PowerMode.Modes.Select(m => m.Name).ToList();
        ShowRows();
        Loaded += (_, _) => Reload(); // kan være endret fra en annen side eller i Windows
    }

    void ShowRows()
    {
        var text = Filter.Text.Trim();
        var sections = rows.Where(r => r.Matches(text)).GroupBy(r => r.Tweak.Category)
            .Select(g => new TweakSection(g.Key, [.. g])).ToList();
        List.ItemsSource = sections;
        FilterHint.Visibility = Filter.Text == "" ? Visibility.Visible : Visibility.Collapsed;
        PowerCard.Visibility = showPower && (text == "" || "Strømmodus".Contains(text, StringComparison.CurrentCultureIgnoreCase))
            ? Visibility.Visible : Visibility.Collapsed;
        ExplorerCard.Visibility = showExplorer && text == "" ? Visibility.Visible : Visibility.Collapsed;
        Empty.Visibility = sections.Count == 0 && PowerCard.Visibility != Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
    }

    void FilterChanged(object sender, TextChangedEventArgs e) => ShowRows();

    void Reload()
    {
        updating = true;
        rows.ForEach(r => r.Refresh());
        RestoreButton.IsEnabled = TweakStore.Default.CanRestore(tweaks);
        var mode = PowerMode.Get();
        Power.SelectedIndex = Array.FindIndex(PowerMode.Modes, m => m.Id == mode);
        updating = false;
    }

    async void ToggleClick(object sender, RoutedEventArgs e)
    {
        var row = (TweakRow)((FrameworkElement)sender).DataContext;
        await window.ApplyAsync([(row.Tweak, !row.On)]);
        Reload();
    }

    async void RecommendClick(object sender, RoutedEventArgs e)
    {
        var changes = Tweaks.Recommended(tweaks);
        var locked = tweaks.Count(t => !t.Usable && t.Recommended is { } r && t.IsOn() != r);
        var note = locked == 0 ? "" : $"\n\nStart appen som administrator for å bruke {locked} til.";
        if (changes.Count == 0)
        {
            await window.TellAsync(locked == 0 ? "Alt er i orden" : "Ingen flere å bruke nå",
                (locked == 0 ? "Alle anbefalte innstillinger er allerede i bruk." : "Resten av de anbefalte innstillingene krever administrator.") + note);
            return;
        }
        if (await window.AskAsync("Bruke anbefalte innstillinger?", MainWindow.Describe(changes) + "\n\nDu kan angre med «Tilbakestill»." + note, "Bruk"))
        {
            await window.ApplyAsync(changes);
            Reload();
        }
    }

    async void RestoreClick(object sender, RoutedEventArgs e)
    {
        if (!await window.AskAsync("Tilbakestille?", $"Bryterne på denne siden settes slik de var før du endret dem i PC-Vaktmester.{(showPower ? " Strømmodus påvirkes ikke." : "")}", "Tilbakestill")) return;
        await window.RestoreAsync(tweaks);
        Reload();
    }

    async void PowerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updating || Power.SelectedIndex < 0) return;
        var ok = PowerMode.Set(PowerMode.Modes[Power.SelectedIndex].Id);
        Reload();
        if (!ok) await window.TellAsync("Kunne ikke endre strømmodus", "Strømplanen du bruker, støtter kanskje ikke dette valget.");
    }
}
