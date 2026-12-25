using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace PCRydder.Pages;

public record FindingRow(Finding Finding)
{
    public string Icon => Finding.Severity switch
    {
        Severity.Critical => "\uEA39", Severity.Warning => "\uE7BA", Severity.Unknown => "\uE9CE", Severity.Info => "\uE946", _ => "\uE73E",
    };
    public string SeverityName => Report.Name(Finding.Severity);
    public string DetailsName => "Detaljer om " + Finding.Title;
    public string FixText => Finding.Fix switch
    {
        Fix.RepairSystem or Fix.RepairDisk or Fix.FlushDns or Fix.ResetWinsock or Fix.ClearUpdateCache
            or Fix.ClearPrintQueue or Fix.RestartAudio or Fix.RestartBluetooth => "Reparer",
        Fix.Admin => "Start som administrator",
        Fix.FreeSpace => "Rydd opp",
        Fix.MemoryTest => "Ta minnetest",
        Fix.StoreUpdates => "Åpne Store",
        Fix.Devices => "Åpne enheter",
        Fix.Reliability => "Se logg",
        Fix.Services => "Åpne tjenester",
        Fix.Network => "Åpne nettverk",
        Fix.WindowsUpdate => "Åpne oppdatering",
        Fix.Activation => "Åpne aktivering",
        Fix.Antivirus or Fix.Firewall or Fix.DeviceSecurity => "Åpne sikkerhet",
        Fix.Encryption => "Åpne kryptering",
        Fix.InstalledApps => "Åpne apper",
        _ => "",
    };
    public Visibility DetailsVisibility => Finding.Details is null ? Visibility.Collapsed : Visibility.Visible;
    public Visibility FixVisibility => FixText == "" ? Visibility.Collapsed : Visibility.Visible;
}

public record HistoryRow(Scan Scan)
{
    public string Time => Scan.Time.ToString("d. MMMM yyyy HH:mm", Report.Norwegian);
    public string ShowName => "Vis helsesjekk fra " + Time;
}

public partial class DiagnosePage : UserControl
{
    readonly MainWindow window;
    CancellationTokenSource? running;
    Scan? shown;

    public DiagnosePage(MainWindow window)
    {
        this.window = window;
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (running is not null) return;
            var history = ScanHistory.Default.Load();
            if (history.Count > 0 && (shown is null || history[0].Time > shown.Time)) Show(history, history[0]);
            else if (shown is null) Status.Text = "Trykk «Start helsesjekk» for å se hvordan PC-en har det.";
        };
    }

    async void ScanClick(object sender, RoutedEventArgs e)
    {
        if (running is not null) { running.Cancel(); ScanButton.IsEnabled = false; return; }
        using var cancel = running = new CancellationTokenSource();
        ScanButton.Content = "Avbryt";
        ReportButton.IsEnabled = HistoryPanel.IsEnabled = false;
        var before = Status.Text;
        Status.Text = "Sjekker PC-en...";
        Busy.Maximum = Checks.All.Length;
        Busy.Value = 0;
        Busy.Visibility = Visibility.Visible;
        var progress = new Progress<string>(name =>
        {
            Busy.Value++;
            if (running == cancel) Status.Text = $"Sjekket {Busy.Value} av {Busy.Maximum}: {name}";
        });
        Scan? scan = null;
        try { scan = await Diagnosis.RunAsync(Checks.All, progress, cancel.Token); }
        catch (OperationCanceledException) { Status.Text = shown is null ? "Helsesjekken ble avbrutt." : before; }
        finally
        {
            running = null;
            Busy.Visibility = Visibility.Hidden;
            ScanButton.Content = "Start helsesjekk";
            ScanButton.IsEnabled = HistoryPanel.IsEnabled = true;
            ReportButton.IsEnabled = shown is not null;
        }
        if (scan is null) return;
        var history = ScanHistory.Default.Load();
        history.Insert(0, scan);
        Show(history, scan);
        try { ScanHistory.Default.Add(scan); }
        catch (Exception ex) when (TweakStore.IsExpected(ex)) { Status.Text += " Resultatet kunne ikke lagres i historikken."; }
    }

    void Show(List<Scan> history, Scan scan)
    {
        shown = scan;
        CriticalCount.Text = scan.Critical.ToString();
        WarningCount.Text = scan.Warnings.ToString();
        UnknownCount.Text = scan.Unknown.ToString();
        OkCount.Text = scan.Findings.Count(f => f.Severity == Severity.Ok).ToString();
        List.ItemsSource = scan.Findings.Select(f => new FindingRow(f)).ToList();
        ReportButton.IsEnabled = true;
        Status.Text = $"{new HistoryRow(scan).Time}: {scan.Summary}.";

        var previous = history.SkipWhile(s => s != scan).Skip(1).FirstOrDefault();
        var solved = previous is null ? [] : scan.SolvedSince(previous);
        Solved.Visibility = solved.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SolvedText.Text = string.Join("\n", solved.Select(f => f.Title));

        History.ItemsSource = history.Where(s => s != scan).Select(s => new HistoryRow(s)).ToList();
        HistoryPanel.Visibility = history.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        Scroller.ScrollToTop();
    }

    void ShowClick(object sender, RoutedEventArgs e)
    {
        var history = ScanHistory.Default.Load();
        var time = ((HistoryRow)((FrameworkElement)sender).DataContext).Scan.Time;
        if (history.FirstOrDefault(s => s.Time == time) is { } scan) Show(history, scan);
    }

    async void ClearClick(object sender, RoutedEventArgs e)
    {
        if (!await window.AskAsync("Slette historikken?", "Alle lagrede helsesjekker slettes. Det kan ikke angres.", "Slett")) return;
        try { ScanHistory.Default.Clear(); HistoryPanel.Visibility = Solved.Visibility = Visibility.Collapsed; }
        catch (Exception ex) when (TweakStore.IsExpected(ex)) { await window.TellAsync("Kunne ikke slette historikken", ex.Message); }
    }

    async void ReportClick(object sender, RoutedEventArgs e)
    {
        if (shown is null) return;
        var clean = await window.AskAsync("Fjerne personlige opplysninger?",
            "Rapporten kan inneholde brukernavn, PC-navn og mapper. Fjern dem hvis du skal dele rapporten med noen, og les gjerne gjennom den først.", "Fjern dem", "Behold alt");
        var dialog = new SaveFileDialog { Title = "Lagre rapport", Filter = "Tekst (*.txt)|*.txt|JSON (*.json)|*.json", FileName = $"Helsesjekk {shown.Time:yyyy-MM-dd}.txt" };
        if (dialog.ShowDialog(window) != true) return;
        var scan = clean ? Report.WithoutPersonalInfo(shown) : shown;
        try { File.WriteAllText(dialog.FileName, dialog.FilterIndex == 2 ? Report.ToJson(scan) : Report.ToText(scan)); }
        catch (Exception ex) when (TweakStore.IsExpected(ex)) { await window.TellAsync("Kunne ikke lagre rapporten", ex.Message); return; }
        await window.TellAsync("Rapporten er lagret", dialog.FileName);
    }

    async void FixClick(object sender, RoutedEventArgs e)
    {
        var fix = ((FindingRow)((FrameworkElement)sender).DataContext).Finding.Fix;
        switch (fix)
        {
            case Fix.Admin: window.RestartAsAdmin(PageId.Diagnose); break;
            case Fix.FreeSpace: window.GoTo(PageId.Clean); break;
            case Fix.MemoryTest: Shell.Start("mdsched.exe"); break;
            case Fix.StoreUpdates: Shell.Start("ms-windows-store://downloadsandupdates"); break;
            case Fix.Devices: Shell.Start("devmgmt.msc"); break;
            case Fix.Reliability: Shell.Start("perfmon.exe", "/rel"); break;
            case Fix.Services: Shell.Start("services.msc"); break;
            case Fix.Network: Shell.Start("ms-settings:network"); break;
            case Fix.WindowsUpdate: Shell.Start("ms-settings:windowsupdate"); break;
            case Fix.Activation: Shell.Start("ms-settings:activation"); break;
            case Fix.Antivirus: Shell.Start("windowsdefender://threat"); break;
            case Fix.Firewall: Shell.Start("windowsdefender://network"); break;
            case Fix.DeviceSecurity: Shell.Start("windowsdefender://devicesecurity"); break;
            case Fix.Encryption: Shell.Start("ms-settings:deviceencryption"); break;
            case Fix.InstalledApps: Shell.Start("ms-settings:appsfeatures"); break;
            default:
                if (Repairs.All.FirstOrDefault(r => r.Id == fix) is not { } repair) break;
                window.GoTo(PageId.Repair);
                await ((RepairPage)window.CurrentPage).StartAsync(repair);
                break;
        }
    }
}
