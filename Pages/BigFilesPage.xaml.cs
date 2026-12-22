using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace PCRydder.Pages;

public record BigFileRow(string Size, string Name, string Date, string Folder, string FullName);

public partial class BigFilesPage : UserControl
{
    CancellationTokenSource? cancel;

    public BigFilesPage() => InitializeComponent();

    async void FindClick(object sender, RoutedEventArgs e)
    {
        if (cancel is not null) { cancel.Cancel(); return; }
        var dialog = new OpenFolderDialog
        {
            Title = "Velg mappe eller disk",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };
        if (dialog.ShowDialog() == true) await SearchAsync(dialog.FolderName);
    }

    public async Task SearchAsync(string folder)
    {
        using var source = cancel = new CancellationTokenSource();
        FindButton.Content = "Avbryt";
        Busy.Visibility = Visibility.Visible;
        Status.Text = $"Søker i {folder}...";
        List.ItemsSource = null;
        try
        {
            var files = await Task.Run(() => BigFiles.Find(folder, 100, source.Token));
            List.ItemsSource = files.Select(f => new BigFileRow(Cleaner.FormatSize(f.Length), f.Name,
                f.LastWriteTime.ToShortDateString(), f.DirectoryName ?? "", f.FullName)).ToList();
            Status.Text = $"Viser {files.Count} filer. Dobbeltklikk for å vise i Utforsker. Ikke slett filer du ikke kjenner igjen.";
        }
        catch (OperationCanceledException) { Status.Text = "Søket ble avbrutt."; }
        finally
        {
            cancel = null;
            FindButton.Content = "Velg mappe og søk";
            Busy.Visibility = Visibility.Hidden;
        }
    }

    void ListChanged(object sender, SelectionChangedEventArgs e) => ShowButton.IsEnabled = List.SelectedItem is not null;

    void ShowClick(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is BigFileRow row) Shell.Start("explorer.exe", $"/select,\"{row.FullName}\"");
    }
}
