using PCRydder;

namespace Tests;

public class CleanerTests
{
    [Fact]
    public void Rydder_ikke_bort_appens_egne_filer()
    {
        var own = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        var root = Directory.GetParent(own)!.FullName;
        var others = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Count(f => !f.StartsWith(own + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(others, Cleaner.RunTarget(new(root, TimeSpan.Zero), delete: false).Files);
    }

    [Fact]
    public void Sletter_bare_gamle_filer_og_tomme_mapper_i_mappen()
    {
        var temp = Directory.CreateTempSubdirectory("pcrydder").FullName;
        try
        {
            var (root, outside) = (Path.Combine(temp, "rydd"), Path.Combine(temp, "utenfor"));
            var minAge = TimeSpan.FromDays(3);
            var keep = Make(Path.Combine(outside, "viktig.txt"), old: true);
            var oldFile = Make(Path.Combine(root, "gammel.txt"), old: true);
            var inFolder = Make(Path.Combine(root, "gammel", "a.txt"), old: true);
            var newFile = Make(Path.Combine(root, "ny.txt"), old: false);
            var unpacked = Make(Path.Combine(root, "utpakket.txt"), old: true);
            File.SetCreationTimeUtc(unpacked, DateTime.UtcNow); // gammel endret-dato, men nettopp laget
            var inUse = Make(Path.Combine(root, "i bruk", "b.txt"), old: true);
            foreach (var dir in new[] { "gammel", "i bruk" }) SetOld(new DirectoryInfo(Path.Combine(root, dir)));
            var link = Path.Combine(root, "kobling");
            using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{outside}\"") { CreateNoWindow = true })!) p.WaitForExit();
            Assert.True(File.Exists(Path.Combine(link, "viktig.txt")));

            using (File.Open(inUse, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var found = Cleaner.RunTarget(new(root, minAge), delete: false);
                Assert.Equal(new CleanResult(9, 3, 0), found);
                Assert.True(File.Exists(oldFile) && File.Exists(inFolder)); // søket sletter ingenting

                Assert.Equal(new CleanResult(6, 2, 1), Cleaner.RunTarget(new(root, minAge), delete: true));
            }
            Assert.False(File.Exists(oldFile));
            Assert.False(Directory.Exists(Path.GetDirectoryName(inFolder)));
            Assert.All([keep, newFile, unpacked, inUse, link + @"\viktig.txt"], f => Assert.True(File.Exists(f), f));

            // En kobling som selv er målet, følges heller ikke
            Assert.Equal(new CleanResult(0, 0, 0), Cleaner.RunTarget(new(link, TimeSpan.Zero), delete: true));
            Assert.True(File.Exists(keep));
        }
        finally { Directory.Delete(temp, true); }
    }

    [Fact]
    public void Rydder_enkeltfil_men_aldri_relativ_sti()
    {
        var name = "pcrydder-" + Guid.NewGuid();
        var dir = Path.GetFullPath(name); // en egen mappe der testene kjører, så stien kan være relativ
        try
        {
            var file = Make(Path.Combine(dir, "MEMORY.DMP"), old: true);
            Assert.Equal(new CleanResult(0, 0, 0), Cleaner.RunTarget(new(name, TimeSpan.Zero), delete: true));
            Assert.True(File.Exists(file));
            Assert.Equal(new CleanResult(3, 1, 0), Cleaner.RunTarget(new(file, TimeSpan.Zero), delete: true));
            Assert.False(File.Exists(file));
            Assert.True(Directory.Exists(dir));
        }
        finally { Directory.Delete(dir, true); }
    }

    static string Make(string path, bool old)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "abc");
        if (old) SetOld(new FileInfo(path));
        return path;
    }

    static void SetOld(FileSystemInfo i) => i.CreationTimeUtc = i.LastWriteTimeUtc = DateTime.UtcNow.AddDays(-10);
}
