using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace PCRydder.Pages;

public partial class MyPcPage : UserControl
{
    List<PcPart> parts = [];
    bool loading;

    public MyPcPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await LoadAsync();
    }

    async Task LoadAsync()
    {
        if (loading || parts.Count > 0) return;
        loading = true;
        Busy.Visibility = Visibility.Visible;
        Status.Text = "Leser hva PC-en består av...";
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            List.ItemsSource = parts = await Task.Run(() => MyPc.Read(limit.Token));
            Status.Text = "Kopier listen når du ber om hjelp, kjøper deler eller vil sjekke om et spill passer til PC-en.";
            CopyButton.IsEnabled = true;
        }
        catch (Exception e) when (e is IOException or JsonException or Win32Exception or OperationCanceledException)
        {
            Status.Text = "Fikk ikke svar fra Windows. Gå til en annen side og tilbake for å prøve igjen.";
        }
        finally
        {
            loading = false;
            Busy.Visibility = Visibility.Collapsed;
        }
    }

    void CopyClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(MyPc.ToText(parts));
            Status.Text = "Kopiert. Lim inn med Ctrl + V. Listen inneholder ikke navnet ditt, PC-navnet eller serienumre.";
        }
        catch (ExternalException) { Status.Text = "Utklippstavlen er opptatt. Prøv igjen."; }
    }
}
