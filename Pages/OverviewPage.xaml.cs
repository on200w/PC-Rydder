using System.Windows;
using System.Windows.Controls;

namespace PCRydder.Pages;

public record Suggestion(string Title, string Text, string Button = "", PageId? Page = null)
{
    public Visibility ButtonVisibility => Page is null ? Visibility.Collapsed : Visibility.Visible;
}

public partial class OverviewPage : UserControl
{
    readonly MainWindow window;
    bool loading;

    public OverviewPage(MainWindow window)
    {
        this.window = window;
        InitializeComponent();
        Loaded += async (_, _) => await RefreshAsync(); // oppdateres hver gang siden åpnes
    }

    async Task RefreshAsync()
    {
        if (loading) return;
        loading = true;
        try
        {
            var (total, used) = SystemInfo.GetMemory();
            var percent = total == 0 ? 0 : 100.0 * used / total;
            MemoryValue.Text = $"{percent:0} %";
            MemoryBar.Value = percent;
            MemoryText.Text = $"{Cleaner.FormatSize(used)} av {Cleaner.FormatSize(total)}";

            var up = SystemInfo.Uptime;
            UptimeValue.Text = up.TotalDays >= 1 ? $"{(int)up.TotalDays} d {up.Hours} t" : $"{up.Hours} t {up.Minutes} min";
            UptimeText.Text = up.TotalDays >= 7 ? "En omstart kan hjelpe" : "Helt fint";

            var (disks, top, startup, junk, bin) = await Task.Run(() =>
            {
                var usable = Cleaner.GetCategories().Where(c => MainWindow.IsAdmin || !c.NeedsAdmin).ToList();
                return (SystemInfo.GetDisks(), SystemInfo.GetTopMemory(6), Startup.GetEntries().Count(e => e.Enabled),
                    usable.Where(c => c.OnByDefault).Sum(c => Cleaner.Analyze(c).Bytes),
                    usable.Where(c => c.IsRecycleBin).Sum(c => Cleaner.Analyze(c).Bytes));
            });
            Disks.ItemsSource = disks;
            TopMemory.ItemsSource = top;
            CleanValue.Text = Cleaner.FormatSize(junk);
            CleanText.Text = $"I tillegg {Cleaner.FormatSize(bin)} i papirkurven";
            Suggestions.ItemsSource = Suggest(disks, percent, up, startup, junk, bin);
        }
        finally { loading = false; }
    }

    static List<Suggestion> Suggest(List<DiskInfo> disks, double memory, TimeSpan up, int startup, long junk, long bin)
    {
        const long GB = 1L << 30;
        var list = new List<Suggestion>();
        foreach (var d in disks.Where(d => d.UsedPercent >= 90))
            list.Add(new($"{d.Name} er nesten full", "Lite ledig plass kan gjøre Windows tregere. Finn filene som tar mest.", "Finn store filer", PageId.BigFiles));
        if (startup > 6)
            list.Add(new($"{startup} programmer starter sammen med PC-en", "Slå av dem du ikke trenger med en gang. Det gir ofte størst effekt.", "Se oppstart", PageId.Startup));
        if (junk >= GB / 2)
            list.Add(new($"{Cleaner.FormatSize(junk)} med midlertidige filer", "Kan trygt ryddes bort.", "Rydd opp", PageId.Clean));
        if (bin >= GB)
            list.Add(new($"{Cleaner.FormatSize(bin)} i papirkurven", "Se gjennom innholdet før du tømmer den.", "Rydd opp", PageId.Clean));
        var tweaks = Tweaks.All.Count(t => t.Recommended is { } r && t.Get() != r);
        if (tweaks > 0)
            list.Add(new($"Anbefalte innstillinger du ikke bruker: {tweaks}", "Gir mindre reklame og færre forstyrrelser.", "Se innstillinger", PageId.Tweaks));
        if (memory >= 85)
            list.Add(new("Lite ledig minne", "Lukk programmer du ikke bruker. Listen nederst viser hva som bruker mest."));
        if (up.TotalDays >= 7)
            list.Add(new($"PC-en har ikke startet på nytt på {(int)up.TotalDays} dager", "Velg «Start på nytt» i Start-menyen. «Slå av» er ofte ikke en full omstart."));
        if (list.Count == 0) list.Add(new("Alt ser bra ut", "Ingen forslag akkurat nå."));
        return list;
    }

    void SuggestionClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is Suggestion { Page: { } page }) window.GoTo(page);
    }
}
