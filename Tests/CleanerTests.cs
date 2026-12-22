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
}
