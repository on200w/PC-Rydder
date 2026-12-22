using System.Windows;
using System.Windows.Controls;

namespace PCRydder.Pages;

public partial class RepairPage : UserControl
{
    readonly MainWindow window;

    public RepairPage(MainWindow window)
    {
        this.window = window;
        InitializeComponent();
        List.ItemsSource = Repairs.All;
    }

    async void RunClick(object sender, RoutedEventArgs e) => await StartAsync((Repair)((FrameworkElement)sender).DataContext);

    public async Task StartAsync(Repair repair)
    {
        if (Repairs.Running is { } other) { await window.TellAsync("Vent litt", $"«{other.Name}» er ikke ferdig ennå."); return; }
        if (!Repair.Usable)
        {
            if (await window.AskAsync("Krever administrator", $"PC-Vaktmester må startes på nytt som administrator for å bruke «{repair.Name}». Trykk «Kjør» en gang til etterpå.", "Start som administrator"))
                window.RestartAsAdmin(PageId.Repair);
            return;
        }
        if (!await window.AskAsync(repair.Name + "?", $"{repair.Description}\n\n{repair.Consequence}\n\n{repair.Undo}", "Kjør")) return;

        List.IsEnabled = false;
        Busy.IsIndeterminate = true;
        Busy.Visibility = Visibility.Visible;
        string title, text;
        try
        {
            var checks = Checks.All.Where(c => repair.Checks.Contains(c.Id)).ToList();
            Status.Text = "Sjekker tilstanden før reparasjonen...";
            var before = await Diagnosis.RunAsync(checks, null, default);

            var finished = false;
            var result = await Repairs.RunAsync(repair, new Progress<(string Text, double? Percent)>(p =>
            {
                if (finished) return;
                Busy.IsIndeterminate = p.Percent is null;
                Busy.Value = p.Percent ?? 0;
                Status.Text = p.Text + (p.Percent is { } v ? $": {v:0} %" : "...");
            }));
            finished = true;

            Busy.IsIndeterminate = true;
            Status.Text = "Kontrollerer resultatet...";
            var after = await Diagnosis.RunAsync(checks, null, default);
            (title, text) = Describe(repair, result, before, after);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException) { (title, text) = ("Reparasjonen kunne ikke fullføres", e.Message); }
        finally
        {
            List.IsEnabled = true;
            Busy.Visibility = Visibility.Hidden;
        }
        Status.Text = $"{repair.Name}: {title}";
        await window.TellAsync(title, text);
    }

    public static (string Title, string Text) Describe(Repair repair, RepairResult result, Scan before, Scan after)
    {
        var problems = after.Critical + after.Warnings;
        var title = !result.Ok ? "Ikke alt gikk bra"
            : problems > 0 ? "Kommandoen er ferdig, men problemet vises fortsatt"
            : before.Critical + before.Warnings > 0 && after.Unknown == 0 ? "Problemet er løst"
            : "Reparasjonen er ferdig";
        var text = string.Join("\n\n", result.Steps.Select(s => $"{s.Step}: {(s.ExitCode == 0 ? "fullført" : $"stoppet med kode {s.ExitCode}")}" + (s.LastLine == "" ? "" : $"\n«{s.LastLine}»")));
        text += "\n\nFør: " + string.Join(", ", before.Findings.Select(f => f.Title)) + "\nEtter: " + string.Join(", ", after.Findings.Select(f => f.Title));
        if (repair.NeedsRestart) text += "\n\nStart PC-en på nytt for å fullføre.";
        if (repair.Afterwards is not null) text += "\n\n" + repair.Afterwards;
        if (result.LogFile is null) text += "\n\nLoggen kunne ikke lagres.";
        return (title, text);
    }

    async void LogsClick(object sender, RoutedEventArgs e)
    {
        var folder = Path.Combine(AppData.Folder, "logger");
        if (Directory.Exists(folder)) Shell.Start(folder);
        else await window.TellAsync("Ingen logger ennå", "Loggen lagres når du har kjørt en reparasjon.");
    }
}
