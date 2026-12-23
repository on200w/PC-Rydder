using PCRydder;

namespace Tests;

public class StartupTests
{
    static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    static readonly string Programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    static readonly string User = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    [Theory]
    [InlineData(@"System32\DriverStore\FileRepository\realtek.inf\RtkAudUService64.exe", "Realtek Semiconductor", "Driver")]
    [InlineData(@"System32\AMD\ANR\AMDNoiseSuppression.exe", "Advanced Micro Devices, Inc.", "Driver")]
    [InlineData(@"System32\SecurityHealthSystray.exe", "Microsoft Corporation", "Sikkerhet")]
    [InlineData(@"System32\ctfmon.exe", "Microsoft Corporation", "Del av Windows")]
    [InlineData(@"System32\AMD\borte.exe", Startup.Missing, "")]
    [InlineData(@"System32\rundll32.exe", "Microsoft Corporation", "")]
    [InlineData(@"SysWOW64\OneDriveSetup.exe", "Microsoft Corporation", "")]
    public void Filer_i_Windows_mappen(string file, string publisher, string expected) =>
        Assert.Equal(expected, Startup.WhyImportant(Path.Combine(Windows, file), publisher));

    [Theory]
    [InlineData("Malwarebytes", "Sikkerhet")]
    [InlineData("ESET, spol. s r.o.", "Sikkerhet")]
    [InlineData("Synaptics Incorporated", "Driver")]
    [InlineData("Valve Corporation", "")]
    [InlineData("Intelligent Apps", "")]
    [InlineData("", "")]
    public void Installerte_programmer_kjennes_på_utgiveren(string publisher, string expected) =>
        Assert.Equal(expected, Startup.WhyImportant(Path.Combine(Programs, @"X\x.exe"), publisher));

    [Fact]
    public void Program_i_brukermappen_kan_ikke_utgi_seg_for_å_være_driver() =>
        Assert.Equal("", Startup.WhyImportant(Path.Combine(User, "x.exe"), "Realtek Semiconductor"));

    [Theory]
    [InlineData("\"C:\\A b\\c.exe\" -silent", @"C:\A b\c.exe")]
    [InlineData(@"C:\A b\c.exe -x", @"C:\A b\c.exe")]
    public void Finner_programfilen(string command, string expected) => Assert.Equal(expected, Startup.GetExe(command));
}
