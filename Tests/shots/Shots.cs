using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PCRydder;

static class Shots
{
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr w, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll", EntryPoint = "ChangeDisplaySettingsW")]
    static extern int ChangeDisplaySettings(byte[] mode, uint flags);

    static int BigScreen()
    {
        var mode = new byte[220]; // DEVMODEW
        BitConverter.TryWriteBytes(mode.AsSpan(68), (ushort)220);
        BitConverter.TryWriteBytes(mode.AsSpan(72), 0x180000); // bredde og høyde
        BitConverter.TryWriteBytes(mode.AsSpan(172), 1920);
        BitConverter.TryWriteBytes(mode.AsSpan(176), 1080);
        return ChangeDisplaySettings(mode, 0);
    }

    [STAThread]
    static void Main(string[] args)
    {
        System.Reflection.Assembly.SetEntryAssembly(typeof(App).Assembly); // pack://application gjelder appen, ikke dette verktøyet
        var dir = args[0];
        Directory.CreateDirectory(dir);
        try
        {
            if (args.Length > 1) { Seed(); return; }
            File.WriteAllText(Path.Combine(dir, "skjerm.txt"), "ChangeDisplaySettings: " + BigScreen());
            var app = new App();
            app.InitializeComponent();
            app.Startup += (_, _) => app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, async () =>
            {
                try { await TakeAsync((MainWindow)app.MainWindow, dir); }
                catch (Exception e) { File.WriteAllText(Path.Combine(dir, "error.txt"), e.ToString()); }
                File.WriteAllText(Path.Combine(dir, "done.txt"), "");
                Environment.Exit(0);
            });
            app.Run();
        }
        catch (Exception e) { File.WriteAllText(Path.Combine(dir, "error.txt"), e.ToString()); File.WriteAllText(Path.Combine(dir, "done.txt"), ""); }
    }

    // Eksempelfunn med appens egne tekster, og samme brytere som på de forrige bildene
    static void Seed()
    {
        ScanHistory.Default.Add(new(DateTime.Now, false,
        [
            new("oppdatering:x", "Oppdatering feilet 3 ganger: Kumulativ oppdatering for Windows 11", "Filer Windows trenger, mangler eller er skadet. Reparer systemfilene og prøv igjen.", Severity.Warning, "Eksempel", Fix.RepairSystem),
            new("systemfiler-skadet", "Systemfiler er skadet", "Windows har registrert skader som kan repareres.", Severity.Warning, null, Fix.RepairSystem),
            .. Checks.RemoteControl([], []),
            new("plass", "God diskplass", "Det er nok ledig plass på diskene.", Severity.Ok, "Eksempel"),
            new("versjon", "Windows 11 25H2 er støttet", "Du får sikkerhetsoppdateringer til 12. oktober 2027.", Severity.Ok, "Eksempel"),
            new("enheter", "Ingen driverfeil", "Alle enheter som er slått på, virker ifølge Windows.", Severity.Ok),
            new("nett", "Internett virker", "Nettverkskort, DNS og nettsider svarer.", Severity.Ok, "Eksempel"),
        ]));
        foreach (var t in Tweaks.In(TweakGroup.Privacy)) TweakStore.Default.Apply(t, false);
        foreach (var t in Tweaks.In(TweakGroup.Customize).Take(6)) TweakStore.Default.Apply(t, t.Id != "gallery");
    }

    static async Task TakeAsync(MainWindow window, string dir)
    {
        var root = (FrameworkElement)window.Content;
        var handle = new WindowInteropHelper(window).Handle;
        // NOSENDCHANGING, så en liten skjerm ikke begrenser vinduet
        for (var i = 0; i < 3; i++)
        {
            SetWindowPos(handle, 0, 0, 0, (int)(window.ActualWidth + 1064 - root.ActualWidth), (int)(window.ActualHeight + 681 - root.ActualHeight), 0x0400 | 0x0004);
            await Task.Delay(500);
        }
        File.WriteAllText(Path.Combine(dir, "info.txt"), $"{root.ActualWidth}x{root.ActualHeight} admin={MainWindow.IsAdmin} {Environment.OSVersion} skjerm={SystemParameters.PrimaryScreenWidth}x{SystemParameters.PrimaryScreenHeight}");
        if (root.ActualWidth != 1064 || root.ActualHeight != 681) throw new InvalidOperationException("Feil størrelse");
        await Task.Delay(6000); // versjonssjekken
        foreach (var (page, file) in new[] { (PageId.Diagnose, "diagnose"), (PageId.Repair, "reparasjon"), (PageId.Customize, "tilpasning"), (PageId.Privacy, "personvern") })
        {
            window.GoTo(page);
            await Task.Delay(2500);
            if (page == PageId.Repair)
            {
                var list = (ItemsControl)window.CurrentPage.FindName("List");
                DependencyObject d = list;
                while (d is not ScrollViewer) d = VisualTreeHelper.GetParent(d);
                var scroll = (ScrollViewer)d;
                var item = (UIElement)list.ItemContainerGenerator.ContainerFromIndex(3);
                scroll.ScrollToVerticalOffset(item.TranslatePoint(new(0, 0), list).Y);
                await Task.Delay(1000);
            }
            var bitmap = new RenderTargetBitmap(1064, 681, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(window);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var output = File.Create(Path.Combine(dir, file + ".png"));
            png.Save(output);
        }
    }
}
