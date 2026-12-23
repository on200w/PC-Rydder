using System.Windows;
using System.Windows.Controls;

namespace PCRydder.Pages;

/// <summary>Noe appen kan gjøre for brukeren. Run returnerer hva som ble gjort.</summary>
public record GuideChoice(string Title, string Text, Func<Task<string>> Run)
{
    public bool Checked { get; set; } = true;
}

/// <summary>«Kom i gang»: sjekker PC-en, og gjør det brukeren krysser av for. Vises første gang appen åpnes.</summary>
public partial class GuidePage : UserControl
{
    readonly MainWindow window;
    List<GuideChoice> choices = [];
    Func<Task> next;

    public GuidePage(MainWindow window)
    {
        this.window = window;
        InitializeComponent();
        next = CheckAsync;
        Steps.ItemsSource = new Suggestion[]
        {
            new("\uE9D9", "1. Appen sjekker PC-en", "Den ser etter feil, søppelfiler og innstillinger som kan bli bedre. Tar vanligvis under et minutt."),
            new("\uE73A", "2. Du velger", "Du får en liste, og fjerner krysset ved det du ikke vil ha gjort."),
            new("\uE777", "3. Du kan angre", "Innstillinger kan settes tilbake under Sikkerhetskopi. Filer som ryddes bort, slettes for godt."),
        };
    }

    async void NextClick(object sender, RoutedEventArgs e) => await next();
    void FindingsClick(object sender, RoutedEventArgs e) => window.GoTo(PageId.Diagnose);
    void ChoiceChanged(object sender, RoutedEventArgs e) => UpdateButton();

    void SkipClick(object sender, RoutedEventArgs e) => Finish();

    void Finish()
    {
        // Veiledningen vises av seg selv bare så lenge denne mappen mangler
        try { Directory.CreateDirectory(AppData.Folder); }
        catch (Exception e) when (TweakStore.IsExpected(e)) { }
        window.GoTo(PageId.Overview);
    }

    void SetBusy(bool busy)
    {
        Next.IsEnabled = Skip.IsEnabled = Choices.IsEnabled = !busy;
        Busy.Visibility = busy ? Visibility.Visible : Visibility.Hidden;
    }

    async Task CheckAsync()
    {
        SetBusy(true);
        Heading.Text = "Sjekker PC-en";
        Busy.Maximum = Checks.All.Length;
        Busy.Value = 0;
        var checking = true;
        var progress = new Progress<string>(name =>
        {
            Busy.Value++;
            if (checking) Intro.Text = $"Sjekket {Busy.Value} av {Busy.Maximum}: {name}";
        });
        var junk = Task.Run(() => Cleaner.GetCategories()
            .Where(c => c.OnByDefault && (MainWindow.IsAdmin || !c.NeedsAdmin))
            .Select(c => (Category: c, Cleaner.Analyze(c).Bytes)).Where(c => c.Bytes > 0).ToLookup(c => c.Category.IsBlocked()));
        var scan = await Diagnosis.RunAsync(Checks.All, progress, default);
        try { ScanHistory.Default.Add(scan); }
        catch (Exception e) when (TweakStore.IsExpected(e)) { } // vises her uansett
        choices = Suggest(await junk);
        checking = false;

        var problems = scan.Findings.Where(f => f.Severity >= Severity.Warning).ToList();
        Heading.Text = choices.Count + problems.Count == 0 ? "PC-en ser bra ut" : "Dette fant vi";
        Intro.Text = choices.Count > 0 ? "Fjern krysset ved det du ikke vil ha gjort."
            : problems.Count > 0 ? "Appen har ingenting den kan gjøre med en gang, men se på punktene under."
            : "Det er ingenting du trenger å gjøre nå.";
        Steps.Visibility = Visibility.Collapsed;
        Choices.ItemsSource = choices;
        ChoicesPanel.Visibility = choices.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Findings.ItemsSource = problems;
        FindingsPanel.Visibility = problems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SetBusy(false);
        if (choices.Count > 0)
        {
            next = RunAsync;
            Skip.Content = "Ikke gjør noe";
            UpdateButton();
        }
        else ShowFinish();
    }

    void UpdateButton()
    {
        var count = choices.Count(c => c.Checked);
        Next.Content = $"Gjør det jeg har valgt ({count})";
        Next.IsEnabled = count > 0;
    }

    void ShowFinish()
    {
        next = () => { Finish(); return Task.CompletedTask; };
        Next.Content = "Gå til oversikten";
        Skip.Visibility = Visibility.Collapsed;
    }

    List<GuideChoice> Suggest(ILookup<bool, (CleanCategory Category, long Bytes)> found)
    {
        var list = new List<GuideChoice>();
        var junk = found[false].ToList();
        var open = string.Join(", ", found[true].Select(j => j.Category.Name));
        if (junk.Count > 0)
            list.Add(new($"Rydd bort {Cleaner.FormatSize(junk.Sum(j => j.Bytes))} med midlertidige filer",
                string.Join(", ", junk.Select(j => j.Category.Name)) + ". Slettes for godt." +
                (open == "" ? "" : $"\nHoppes over fordi programmet er åpent: {open}."),
                async () =>
                {
                    long bytes = 0;
                    foreach (var (category, _) in junk) bytes += (await Task.Run(() => Cleaner.Clean(category))).Bytes;
                    return $"Frigjorde {Cleaner.FormatSize(bytes)}.";
                }));
        AddTweaks(TweakGroup.Privacy, "personvern");
        AddTweaks(TweakGroup.Performance, "ytelse");
        AddTweaks(TweakGroup.Customize, "tilpasning");
        return list;

        void AddTweaks(TweakGroup group, string name)
        {
            var changes = Tweaks.Recommended(Tweaks.In(group));
            if (changes.Count == 0) return;
            list.Add(new($"Bruk anbefalte valg for {name}", MainWindow.Describe(changes), async () =>
            {
                await window.ApplyAsync(changes);
                var done = changes.Count(c => c.Tweak.IsOn() == c.On);
                return $"Endret {(done == 1 ? "én innstilling" : $"{done} innstillinger")} for {name}.";
            }));
        }
    }

    async Task RunAsync()
    {
        SetBusy(true);
        var chosen = choices.Where(c => c.Checked).ToList();
        var done = new List<Suggestion>();
        Busy.Maximum = chosen.Count;
        Busy.Value = 0;
        foreach (var choice in chosen)
        {
            Intro.Text = choice.Title + "...";
            done.Add(new("\uE73E", choice.Title, await choice.Run()));
            Busy.Value++;
        }
        Heading.Text = "Ferdig";
        Intro.Text = "Innstillinger kan settes tilbake under Sikkerhetskopi. Noen virker først når du logger på igjen eller starter PC-en på nytt.";
        ChoicesPanel.Visibility = Visibility.Collapsed;
        Steps.ItemsSource = done;
        Steps.Visibility = Visibility.Visible;
        SetBusy(false);
        ShowFinish();
    }
}
