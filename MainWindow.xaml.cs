using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using PCRydder.Pages;

namespace PCRydder;

public enum PageId { Overview, MyPc, Diagnose, Repair, Programs, Startup, Apps, Clean, Performance, Privacy, Customize, Backup }

public record NavEntry(string Group, PageId Id, string Icon, string Title, Func<UserControl> Create);

public partial class MainWindow : Window
{
    public static bool IsAdmin { get; } =
        new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    readonly Dictionary<PageId, UserControl> pages = [];
    TaskCompletionSource<bool>? dialog;
    bool closeAnyway, toldPrevious;
    Release? update;

    public MainWindow()
    {
        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height); // små skjermer
        AdminButton.Visibility = IsAdmin ? Visibility.Collapsed : Visibility.Visible;
        AdminText.Visibility = IsAdmin ? Visibility.Visible : Visibility.Collapsed;
        VersionText.Text = $"Versjon {Updater.Current}";
        Loaded += async (_, _) => await CheckForUpdateAsync();
        Loaded += async (_, _) => await TellIfPreviousAsync();
        const string Fix = "Feilsøking", Software = "Programmer", System = "Windows";
        var entries = new ListCollectionView(new NavEntry[]
        {
            new("", PageId.Overview, "\uE80F", "Oversikt", () => new OverviewPage(this)),
            new("", PageId.MyPc, "\uE977", "Min PC", () => new MyPcPage()),
            new(Fix, PageId.Diagnose, "\uE9D9", "Diagnose", () => new DiagnosePage(this)),
            new(Fix, PageId.Repair, "\uE90F", "Reparasjon", () => new RepairPage(this)),
            new(Software, PageId.Programs, "\uE896", "Oppdateringer", () => new ProgramsPage(this)),
            new(Software, PageId.Startup, "\uE7E8", "Oppstart", () => new StartupPage(this)),
            new(Software, PageId.Apps, "\uE74D", "Fjern apper", () => new AppsPage(this)),
            new(System, PageId.Clean, "\uEA99", "Rydd opp", () => new CleanPage(this)),
            new(System, PageId.Performance, "\uEC4A", "Ytelse", () => new TweaksPage(this, TweakGroup.Performance,
                "Ytelse", "Strøm, effekter, spill og bakgrunnskjøring. Alle brytere kan settes tilbake.")),
            new(System, PageId.Privacy, "\uE72E", "Personvern", () => new TweaksPage(this, TweakGroup.Privacy,
                "Personvern", "Bestem hva Windows samler inn og viser deg. Alle brytere kan settes tilbake.")),
            new(System, PageId.Customize, "\uE771", "Tilpasning", () => new TweaksPage(this, TweakGroup.Customize,
                "Tilpasning", "Utseende, Utforsker og Windows Update. Alle brytere kan settes tilbake.")),
            new(System, PageId.Backup, "\uE777", "Sikkerhetskopi", () => new BackupPage(this)),
        });
        entries.GroupDescriptions.Add(new PropertyGroupDescription(nameof(NavEntry.Group)));
        Nav.ItemsSource = entries;
        Nav.SelectedIndex = 0;
        // Omstart som administrator åpner siden brukeren kom fra
        if (Environment.GetCommandLineArgs() is [_, nameof(GuidePage), ..]) ShowGuide();
        else if (Environment.GetCommandLineArgs() is [_, var start, ..] && Enum.TryParse<PageId>(start, out var page) && Enum.IsDefined(page)) GoTo(page);
        else if (!Directory.Exists(AppData.Folder)) ShowGuide(); // første gang appen åpnes
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    [DllImport("uxtheme.dll")]
    static extern int SetWindowThemeAttribute(IntPtr window, int type, ref TitleBarOptions options, int size);

    [StructLayout(LayoutKind.Sequential)]
    struct TitleBarOptions { public uint Flags, Mask; }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (SystemParameters.HighContrast || Background is not SolidColorBrush { Color: var c }) return;
        var color = c.R | c.G << 8 | c.B << 16;
        DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 35, ref color, sizeof(int)); // 35 = fargen på tittellinjen
        // Logo og navn står rett under. Title og Icon beholdes, for oppgavelinjen og Alt+Tab bruker dem.
        var options = new TitleBarOptions { Flags = 3, Mask = 3 }; // 1 = skjul teksten, 2 = skjul ikonet
        SetWindowThemeAttribute(new WindowInteropHelper(this).Handle, 1, ref options, Marshal.SizeOf<TitleBarOptions>());
    }

    /// <summary>Navnet på reparasjonen eller programoppdateringen som pågår.</summary>
    public static string? Running => Repairs.Running?.Name ?? (Programs.Running is { } name ? $"Oppdatering av {name}" : null);

    public UserControl CurrentPage => (UserControl)Host.Content;

    public void GoTo(PageId id) => Nav.SelectedItem = Nav.Items.Cast<NavEntry>().First(n => n.Id == id);

    /// <summary>Veiledningen har ingen plass i menyen. Den åpnes første gang, og fra Oversikt.</summary>
    public void ShowGuide()
    {
        Nav.SelectedItem = null;
        Host.Content = new GuidePage(this);
    }

    void NavChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedItem is not NavEntry entry) return;
        if (!pages.TryGetValue(entry.Id, out var page)) pages[entry.Id] = page = entry.Create();
        Host.Content = page;
    }

    /// <summary>Viser en dialog. Returnerer true bare hvis brukeren trykker på hovedknappen.</summary>
    public Task<bool> AskAsync(string title, string text, string yes, string no = "Avbryt")
    {
        DialogYes.Content = yes;
        DialogYes.Visibility = Visibility.Visible;
        return ShowDialogAsync(title, text, no);
    }

    public Task TellAsync(string title, string text)
    {
        DialogYes.Visibility = Visibility.Collapsed;
        return ShowDialogAsync(title, text, "OK");
    }

    Task<bool> ShowDialogAsync(string title, string text, string no)
    {
        dialog?.TrySetResult(false);
        dialog = new TaskCompletionSource<bool>();
        DialogTitle.Text = title;
        DialogText.Text = text;
        DialogNo.Content = no;
        Main.IsEnabled = false;
        Overlay.Visibility = Visibility.Visible;
        DialogNo.Focus(); // det trygge valget er forhåndsvalgt
        return dialog.Task;
    }

    void DialogYesClick(object sender, RoutedEventArgs e) => CloseDialog(true);
    void DialogNoClick(object sender, RoutedEventArgs e) => CloseDialog(false);

    void CloseDialog(bool result)
    {
        Overlay.Visibility = Visibility.Collapsed;
        Main.IsEnabled = true;
        dialog?.TrySetResult(result);
    }

    public static string Describe(IEnumerable<(Tweak Tweak, bool On)> changes) =>
        string.Join("\n", changes.Select(c => $"•  {c.Tweak.Name}: {(c.On ? "slås på" : "slås av")}"));

    /// <summary>Sier fra én gang hvis en eldre sikkerhetskopi av innstillingene er tatt i bruk.</summary>
    async Task TellIfPreviousAsync()
    {
        if (toldPrevious || !TweakStore.Default.UsesPrevious()) return;
        toldPrevious = true;
        await TellAsync("Bruker en eldre sikkerhetskopi",
            "Den nyeste sikkerhetskopien av innstillingene dine var ødelagt eller borte, så appen bruker den forrige. " +
            "Det siste du endret eller tilbakestilte, kan mangle. Se over bryterne dine.");
    }

    /// <summary>Gjør endringene og sier fra om dem som ikke gikk. En feil stopper ikke resten.</summary>
    public async Task ApplyAsync(IEnumerable<(Tweak Tweak, bool On)> changes)
    {
        await TellIfPreviousAsync();
        var failed = new List<string>();
        foreach (var (tweak, on) in changes)
        {
            try { TweakStore.Default.Apply(tweak, on); }
            catch (Exception e) when (TweakStore.IsExpected(e)) { failed.Add($"•  {tweak.Name}: {e.Message}"); }
        }
        Broadcast.SettingsChanged();
        if (failed.Count > 0) await TellAsync("Noe kunne ikke endres", string.Join("\n", failed));
    }

    public async Task RestoreAsync(IEnumerable<Tweak> tweaks)
    {
        await TellIfPreviousAsync();
        try
        {
            var failed = TweakStore.Default.Restore(tweaks);
            Broadcast.SettingsChanged();
            if (failed.Count > 0)
                await TellAsync("Noe kunne ikke tilbakestilles", string.Join("\n", failed.Select(t => "•  " + t.Name)) +
                    (IsAdmin ? "" : "\n\nStart appen som administrator og prøv igjen."));
        }
        catch (Exception e) when (TweakStore.IsExpected(e)) { await TellAsync("Kunne ikke tilbakestille", e.Message); }
    }

    void RestartAsAdmin(object sender, RoutedEventArgs e) => RestartAsAdmin((Nav.SelectedItem as NavEntry)?.Id);

    /// <summary>Starter appen på nytt på samme side. Uten side åpnes veiledningen, som ikke står i menyen.</summary>
    public async void RestartAsAdmin(PageId? page)
    {
        if (Running is { } job) await TellAsync("Vent litt", $"«{job}» er ikke ferdig ennå.");
        else if (Shell.Start(Environment.ProcessPath!, page?.ToString() ?? nameof(GuidePage), admin: true)) Close();
    }

    async Task CheckForUpdateAsync()
    {
        _ = Updater.CleanUpAsync();
        CheckLink.IsEnabled = false;
        CheckText.Text = "Ser etter ny versjon …";
        (var ok, update) = await Updater.CheckAsync();
        CheckLink.IsEnabled = true;
        CheckText.Text = ok ? "Du har nyeste versjon" : "Fikk ikke sjekket. Prøv igjen";
        if (update is null) return;
        CheckLine.Visibility = Visibility.Collapsed;
        UpdateButton.Content = $"Oppdater til {update.Version}";
        UpdateButton.Visibility = Visibility.Visible;
    }

    async void CheckClick(object sender, RoutedEventArgs e) => await CheckForUpdateAsync();

    async void UpdateClick(object sender, RoutedEventArgs e)
    {
        if (update is null || !await AskAsync($"Oppdatere til versjon {update.Version}?",
            (update.Changes == "" ? "" : $"Dette er nytt:\n{update.Changes}\n\n") +
            $"Du har versjon {Updater.Current}. Den nye versjonen er på {Cleaner.FormatSize(update.Size)}. Appen starter på nytt når nedlastingen er ferdig, og innstillingene dine beholdes.",
            "Oppdater", "Ikke nå")) return;
        UpdateButton.IsEnabled = false;
        try
        {
            var file = await Updater.DownloadAsync(update, new Progress<int>(p => UpdateButton.Content = $"Laster ned {p} %"));
            if (Running is { } job) await TellAsync("Vent litt", $"«{job}» er ikke ferdig ennå. Oppdater når den er ferdig.");
            else if (Updater.UsesSetup)
            {
                UpdateButton.Content = "Installerer …";
                Main.IsEnabled = false; // ingenting nytt skal startes når appen snart lukkes
                App.ShowRunning(false);
                try { await Updater.RunSetupAsync(file, update); }
                finally
                {
                    App.ShowRunning(true);
                    Main.IsEnabled = true;
                }
                await TellAsync("Ikke oppdatert", "Installasjonen ble avbrutt. Du har fortsatt den gamle versjonen.");
            }
            else if (Updater.StartInstall(file)) { Close(); return; }
            else await TellAsync("Kunne ikke oppdatere", "Windows fikk ikke startet den nye versjonen.");
        }
        catch (UnauthorizedAccessException)
        {
            await TellAsync("Kunne ikke oppdatere", "Appen får ikke lagre i mappen den ligger i." +
                (IsAdmin ? "" : " Flytt den til for eksempel skrivebordet, eller start den som administrator."));
        }
        catch (Exception error) when (error is System.Net.Http.HttpRequestException or OperationCanceledException or IOException or InvalidDataException or Win32Exception)
        {
            await TellAsync("Kunne ikke oppdatere", error is OperationCanceledException ? "Nedlastingen stoppet opp. Sjekk nettet og prøv igjen." : error.Message);
        }
        UpdateButton.Content = $"Oppdater til {update.Version}";
        UpdateButton.IsEnabled = true;
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (Running is not { } job || closeAnyway) return;
        e.Cancel = true;
        if (!await AskAsync("Lukke mens noe pågår?", $"«{job}» er ikke ferdig. Lukker du nå, får du ikke vite om den gikk bra, og den kan bli stoppet halvveis.", "Lukk likevel", "Vent")) return;
        closeAnyway = true;
        Close();
    }
}

public static class Shell
{
    /// <summary>Starter et program eller en innstillingsside. Returnerer false hvis det feiler eller brukeren avviser UAC.</summary>
    public static bool Start(string file, string arguments = "", bool admin = false)
    {
        try
        {
            Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = true, Verb = admin ? "runas" : "" })?.Dispose();
            return true;
        }
        catch (Win32Exception) { return false; }
    }
}
