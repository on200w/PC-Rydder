using System.Windows;
using System.Windows.Controls;

namespace PCRydder.Pages;

public record Suggestion(string Icon, string Title, string Text, string Button = "", PageId? Page = null, Func<Task>? Action = null)
{
    public Visibility ButtonVisibility => Page is null && Action is null ? Visibility.Collapsed : Visibility.Visible;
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
                return (SystemInfo.GetDisks(), SystemInfo.GetTopMemory(6), Startup.GetEntries().Count(e => e.Enabled && !e.IsImportant),
                    usable.Where(c => c.OnByDefault).Sum(c => Cleaner.Analyze(c).Bytes),
                    usable.Where(c => c.IsRecycleBin).Sum(c => Cleaner.Analyze(c).Bytes));
            });
            Disks.ItemsSource = disks;
            TopMemory.ItemsSource = top;
            CleanValue.Text = Cleaner.FormatSize(junk);
            CleanText.Text = $"I tillegg {Cleaner.FormatSize(bin)} i papirkurven";
            var suggestions = Suggest(disks, percent, up, startup, junk, bin);
            Suggestions.ItemsSource = suggestions;
            var count = suggestions.Count(s => s.ButtonVisibility == Visibility.Visible);
            Summary.Text = count switch { 0 => "Ingenting du trenger å gjøre nå.", 1 => "Ett forslag til hva du kan gjøre.", _ => $"{count} forslag til hva du kan gjøre." };
        }
        finally { loading = false; }
    }

    List<Suggestion> Suggest(List<DiskInfo> disks, double memory, TimeSpan up, int startup, long junk, long bin)
    {
        const long GB = 1L << 30;
        var list = new List<Suggestion>();
        var changed = TweakStore.Default.GetChanged(Tweaks.All);
        if (changed.Count > 0)
            list.Add(new("\uE7BA", $"Innstillinger som er endret siden du valgte dem: {changed.Count}", "Windows-oppdateringer kan sette ting tilbake.", "Se endringer", Action: ReviewChangedAsync));
        var scan = ScanHistory.Default.Load().FirstOrDefault();
        if (scan is null || scan.Time < DateTime.Now.AddDays(-30))
            list.Add(new("\uE9D9", "Ta en helsesjekk", "Finner krasj, feil på disker og problemer med oppdateringer og nettverk. Tar under et minutt.", "Åpne diagnose", PageId.Diagnose));
        else if (scan.Critical + scan.Warnings > 0)
            list.Add(new("\uE9D9", $"Siste helsesjekk: {scan.Summary}", "Se hva som ble funnet, og hva du kan gjøre.", "Se funn", PageId.Diagnose));
        foreach (var d in disks.Where(d => d.NearlyFull))
            list.Add(new("\uEDA2", $"{d.Name} er nesten full", "Lite ledig plass kan gjøre Windows tregere. Se hva som tar mest.", "Se lagring", Action: OpenStorage));
        if (startup > 6)
            list.Add(new("\uE7E8", $"{startup} programmer du kan slå av, starter sammen med PC-en", "Slå av dem du ikke trenger med en gang. Det gir ofte størst effekt.", "Se oppstart", PageId.Startup));
        if (junk >= GB / 2)
            list.Add(new("\uEA99", $"{Cleaner.FormatSize(junk)} med midlertidige filer", "Kan trygt ryddes bort.", "Rydd opp", PageId.Clean));
        if (bin >= GB)
            list.Add(new("\uE74D", $"{Cleaner.FormatSize(bin)} i papirkurven", "Se gjennom innholdet før du tømmer den.", "Rydd opp", PageId.Clean));
        AddRecommended(TweakGroup.Privacy, "\uE72E", "personvern", "Gir mindre sporing og reklame.", PageId.Privacy);
        AddRecommended(TweakGroup.Performance, "\uEC4A", "ytelse", "Gir bedre flyt i spill.", PageId.Performance);
        AddRecommended(TweakGroup.Customize, "\uE771", "tilpasning", "Gjør det lettere å oppdage falske filer, og stopper deling av oppdateringer.", PageId.Customize);
        if (memory >= 85)
            list.Add(new("\uE950", "Lite ledig minne", "Lukk programmer du ikke bruker. Listen nederst viser hva som bruker mest."));
        if (up.TotalDays >= 7)
            list.Add(new("\uE823", $"PC-en har ikke startet på nytt på {(int)up.TotalDays} dager", "Velg «Start på nytt» i Start-menyen. «Slå av» er ofte ikke en full omstart."));
        if (list.Count == 0) list.Add(new("\uE73E", "Alt ser bra ut", "Ingen forslag akkurat nå."));
        return list;

        void AddRecommended(TweakGroup group, string icon, string name, string text, PageId page)
        {
            var count = Tweaks.Recommended(Tweaks.In(group)).Count;
            if (count > 0) list.Add(new(icon, $"Anbefalte valg for {name} du ikke bruker: {count}", text, "Se innstillinger", page));
        }
    }

    void GuideClick(object sender, RoutedEventArgs e) => window.ShowGuide();

    static Task OpenStorage()
    {
        Shell.Start("ms-settings:storagesense");
        return Task.CompletedTask;
    }

    async Task ReviewChangedAsync()
    {
        var changed = TweakStore.Default.GetChanged(Tweaks.All);
        var text = "Dette valgte du i PC-Vaktmester, men det er endret etterpå:\n\n" +
            string.Join("\n", changed.Select(c => $"•  {c.Tweak.Name}: du valgte {(c.Wanted ? "på" : "av")}" + (c.Tweak.Usable ? "" : " (krever administrator)")));
        if (await window.AskAsync("Bruke valgene dine igjen?", text, "Bruk mine valg", "Behold som nå"))
            await window.ApplyAsync(changed.Where(c => c.Tweak.Usable));
        else
        {
            try { TweakStore.Default.Forget(changed.Select(c => c.Tweak)); }
            catch (Exception e) when (TweakStore.IsExpected(e)) { await window.TellAsync("Kunne ikke lagre valget", e.Message); }
        }
        await RefreshAsync();
    }

    async void SuggestionClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not Suggestion suggestion) return;
        if (suggestion.Action is not null) await suggestion.Action();
        else if (suggestion.Page is { } page) window.GoTo(page);
    }
}
