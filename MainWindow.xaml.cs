using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;
using PCRydder.Pages;

namespace PCRydder;

public enum PageId { Overview, Clean, Startup, Tweaks, BigFiles, Tools }

public record NavEntry(PageId Id, string Icon, string Title, Func<UserControl> Create);

public partial class MainWindow : Window
{
    public static bool IsAdmin { get; } =
        new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    readonly Dictionary<PageId, UserControl> pages = [];
    TaskCompletionSource<bool>? dialog;

    public MainWindow()
    {
        InitializeComponent();
        AdminButton.Visibility = IsAdmin ? Visibility.Collapsed : Visibility.Visible;
        AdminText.Visibility = IsAdmin ? Visibility.Visible : Visibility.Collapsed;
        Nav.ItemsSource = new NavEntry[]
        {
            new(PageId.Overview, "\uE80F", "Oversikt", () => new OverviewPage(this)),
            new(PageId.Clean, "\uEA99", "Rydd opp", () => new CleanPage(this)),
            new(PageId.Startup, "\uE7E8", "Oppstart", () => new StartupPage(this)),
            new(PageId.Tweaks, "\uEC4A", "Optimalisering", () => new TweaksPage(this)),
            new(PageId.BigFiles, "\uE8B7", "Store filer", () => new BigFilesPage()),
            new(PageId.Tools, "\uE90F", "Verktøy", () => new ToolsPage(this)),
        };
        Nav.SelectedIndex = 0;
    }

    public void GoTo(PageId id) => Nav.SelectedItem = Nav.Items.Cast<NavEntry>().First(n => n.Id == id);

    void NavChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedItem is not NavEntry entry) return;
        if (!pages.TryGetValue(entry.Id, out var page)) pages[entry.Id] = page = entry.Create();
        Host.Content = page;
    }

    /// <summary>Viser en dialog. Returnerer true bare hvis brukeren trykker på hovedknappen.</summary>
    public Task<bool> AskAsync(string title, string text, string yes)
    {
        DialogYes.Content = yes;
        DialogYes.Visibility = Visibility.Visible;
        return ShowDialogAsync(title, text, "Avbryt");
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

    void RestartAsAdmin(object sender, RoutedEventArgs e)
    {
        if (Shell.Start(Environment.ProcessPath!, admin: true)) Close();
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
