using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace PCRydder.Pages;

public class CleanItem(CleanCategory category, bool usable) : INotifyPropertyChanged
{
    bool isChecked = category.OnByDefault && usable;
    string sizeText = usable ? "" : "Krever administrator";

    public event PropertyChangedEventHandler? PropertyChanged;
    public CleanCategory Category => category;
    public bool Usable => usable;
    public CleanResult? Result { get; set; }

    public bool Checked
    {
        get => isChecked;
        set { isChecked = value; PropertyChanged?.Invoke(this, new(nameof(Checked))); }
    }

    public string SizeText
    {
        get => sizeText;
        set { sizeText = value; PropertyChanged?.Invoke(this, new(nameof(SizeText))); }
    }
}

public partial class CleanPage : UserControl
{
    readonly MainWindow window;
    readonly List<CleanItem> items;

    public CleanPage(MainWindow window)
    {
        this.window = window;
        InitializeComponent();
        items = [.. Cleaner.GetCategories().Select(c => new CleanItem(c, MainWindow.IsAdmin || !c.NeedsAdmin))];
        foreach (var i in items)
            i.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(CleanItem.Checked)) UpdateStatus(); };
        List.ItemsSource = items;
        _ = ScanAsync();
    }

    async void ScanClick(object sender, RoutedEventArgs e) => await ScanAsync();
    async void CleanClick(object sender, RoutedEventArgs e) => await CleanAsync();

    async Task ScanAsync()
    {
        SetBusy(true);
        foreach (var i in items.Where(i => i.Usable))
        {
            Status.Text = $"Søker: {i.Category.Name}...";
            i.Result = await Task.Run(() => Cleaner.Analyze(i.Category));
            i.SizeText = Cleaner.FormatSize(i.Result.Bytes) + (i.Result.Bytes > 0 && i.Category.IsBlocked() ? " (lukk først)" : "");
        }
        SetBusy(false);
        UpdateStatus();
    }

    async Task CleanAsync()
    {
        var chosen = items.Where(i => i.Checked && i.Result is { Files: > 0 }).ToList();
        var blocked = chosen.Where(i => i.Category.IsBlocked()).ToList();
        chosen = [.. chosen.Except(blocked)];
        var blockedText = blocked.Count == 0 ? "" :
            "\n\nHoppes over fordi programmet er åpent (også i bakgrunnen):\n" + string.Join("\n", blocked.Select(i => "•  " + i.Category.Name));
        if (chosen.Count == 0)
        {
            await window.TellAsync("Ingenting å rydde", "Det er ingenting å rydde akkurat nå." + blockedText);
            return;
        }
        var text = string.Join("\n", chosen.Select(i => $"•  {i.Category.Name} ({Cleaner.FormatSize(i.Result!.Bytes)})")) + blockedText;
        if (!await window.AskAsync("Slette dette for godt?", text, "Slett")) return;

        SetBusy(true);
        long bytes = 0;
        int files = 0, skipped = 0;
        foreach (var i in chosen)
        {
            Status.Text = $"Rydder: {i.Category.Name}...";
            var r = await Task.Run(() => Cleaner.Clean(i.Category));
            bytes += r.Bytes; files += r.Files; skipped += r.Skipped;
        }
        await ScanAsync();
        await window.TellAsync($"Frigjorde {Cleaner.FormatSize(bytes)}", $"{files} filer ble slettet." +
            (skipped > 0 ? $"\n{skipped} filer eller mapper var i bruk eller låst og ble hoppet over." : ""));
    }

    void SetBusy(bool busy)
    {
        ScanButton.IsEnabled = CleanButton.IsEnabled = List.IsEnabled = !busy;
        Busy.Visibility = busy ? Visibility.Visible : Visibility.Hidden;
    }

    void UpdateStatus()
    {
        if (List.IsEnabled) Status.Text = $"Valgt: {Cleaner.FormatSize(items.Where(i => i.Checked).Sum(i => i.Result?.Bytes ?? 0))}";
    }
}
