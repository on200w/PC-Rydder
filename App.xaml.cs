using System.Windows;

namespace PCRydder;

public partial class App : Application
{
    /// <summary>Lar installasjonsprogrammet se at appen er åpen. Samme navn som i installer.iss.</summary>
    static Mutex? running;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is [Updater.InstallArgument, var id, var target] && int.TryParse(id, out var process))
        {
            try { Updater.Install(process, target); }
            catch (Exception error) when (Updater.IsFileError(error))
            {
                MessageBox.Show($"Den gamle versjonen er beholdt. Lukk alle vinduer med PC-Vaktmester og prøv igjen.\n\n{error.Message}",
                    "Kunne ikke oppdatere PC-Vaktmester", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            Shell.Start(target);
            Shutdown();
            return;
        }
        if (e.Args is [AdminUpdates.Argument, var pipe])
        {
            Task.Run(() => AdminUpdates.ServeAsync(pipe, Programs.InstallAsync)).Wait();
            Shutdown();
            return;
        }
        ShowRunning(true);
        Updater.RegisterVersion(Environment.ProcessPath!, Updater.Current);
        // Med høy kontrast skal Windows bestemme fargene
        if (!SystemParameters.HighContrast)
            Resources.MergedDictionaries.Add(new() { Source = new("pack://application:,,,/Colors.xaml") });
        new MainWindow().Show();
    }

    /// <summary>Slås av mens appen oppdateres, ellers ber installasjonsprogrammet brukeren om å lukke den.</summary>
    public static void ShowRunning(bool on)
    {
        running?.Dispose();
        running = null;
        if (!on) return;
        try { running = new Mutex(false, "PC-Vaktmester"); }
        catch (UnauthorizedAccessException) { } // appen er alt åpen som administrator
    }
}
