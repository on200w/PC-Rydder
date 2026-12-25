using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using PCRydder;

namespace Tests;

public class UpdaterTests
{
    static string Json(string tag, string asset = "PC-Vaktmester.exe", string digest = "\"sha256:abc\"") =>
        $$"""{"tag_name":"{{tag}}","assets":[{"name":"{{asset}}","size":5,"digest":{{digest}},"browser_download_url":"https://example.com/a.exe"}]}""";

    [Theory]
    [InlineData("v3.2.1", true)]
    [InlineData("v3.10.0", true)]
    [InlineData("4.0", true)]
    [InlineData("v3.2.0", false)]
    [InlineData("v3.2", false)]
    [InlineData("v3.1.9", false)]
    [InlineData("tull", false)]
    public void Tilbyr_bare_nyere_versjoner(string tag, bool expected) =>
        Assert.Equal(expected, Updater.Parse(Json(tag), new Version(3, 2, 0)) is not null);

    [Fact]
    public void Viser_bare_det_som_er_nytt_for_brukeren()
    {
        const string text = "# Nytt\r\n\r\nForklaring\r\n\r\n## 3.3.0\r\n- C\r\n\r\n## 3.2.1\r\n- B\r\n- Bb\r\n\r\n## 3.2.0\r\n- A\r\n";
        Assert.Equal("•  C\n•  B\n•  Bb", Updater.ChangesSince(text, new(3, 2, 0)));
        Assert.Equal("", Updater.ChangesSince(text, new(3, 3, 0)));
        var json = Json("v3.3.0").Replace("{\"tag_name\"", $"{{\"changes\":{System.Text.Json.JsonSerializer.Serialize(text)},\"tag_name\"");
        Assert.Equal("•  C", Updater.Parse(json, new(3, 2, 1))!.Changes);
        Assert.Equal("", Updater.Parse(Json("v3.3.0"), new(3, 2, 1))!.Changes);
    }

    [Fact]
    public void Denne_versjonen_er_beskrevet_i_Nytt()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Nytt.md"));
        Assert.Contains($"\n## {Updater.Current}\n- ", text.Replace("\r\n", "\n"));
    }

    [Fact]
    public void Versjonen_i_Windows_rettes_bare_for_den_installerte_appen()
    {
        const string key = @"Software\PC-Vaktmester-test";
        try
        {
            using var app = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(key);
            app.SetValue("InstallLocation", @"C:\Apper\PC-Vaktmester\");
            Updater.RegisterVersion(@"D:\Nedlastinger\PC-Vaktmester.exe", new(3, 12, 0), key);
            Assert.Null(app.GetValue("DisplayVersion"));
            Updater.RegisterVersion(@"c:\apper\PC-Vaktmester\PC-Vaktmester.exe", new(3, 12, 0), key);
            Assert.Equal("3.12.0", app.GetValue("DisplayVersion"));
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(key, false); }
        Updater.RegisterVersion(@"C:\x.exe", new(3, 12, 0), key); // ikke installert
    }

    [Fact]
    public void Krever_riktig_fil_med_kontrollsum()
    {
        Assert.Null(Updater.Parse(Json("v9.0.0", asset: "annet.zip"), new Version(3, 2, 0)));
        Assert.Null(Updater.Parse(Json("v9.0.0", digest: "null"), new Version(3, 2, 0)));
    }

    [Fact]
    public void Installert_app_far_installasjonsprogrammet_og_de_andre_far_programfilen()
    {
        Assert.NotNull(Updater.Parse(Json("v9.0.0", asset: "PC-Vaktmester-Setup.exe"), new(3, 2, 0), setup: true));
        Assert.Null(Updater.Parse(Json("v9.0.0"), new(3, 2, 0), setup: true));
        Assert.Null(Updater.Parse(Json("v9.0.0", asset: "PC-Vaktmester-Setup.exe"), new(3, 2, 0)));

        var folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var exe = Path.Combine(folder, "PC-Vaktmester.exe");
            Assert.False(Updater.IsLooseInstall(exe, folder)); // bygget selv
            File.WriteAllText(Path.Combine(folder, "unins000.exe"), "");
            Assert.True(Updater.IsLooseInstall(exe, folder + Path.DirectorySeparatorChar));
            Assert.False(Updater.IsLooseInstall(exe, Path.GetTempPath())); // installert som én fil av en eldre versjon
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task Kontrollert_fil_kan_ikke_byttes_ut()
    {
        var file = Path.GetTempFileName();
        try
        {
            var sha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
            using (await Updater.OpenVerifiedAsync(file, sha))
            {
                Assert.Throws<IOException>(() => File.WriteAllText(file, "skadevare"));
                Assert.Throws<IOException>(() => File.Delete(file));
                Assert.Throws<IOException>(() => File.Move(file, file + ".flyttet"));
            }
            File.WriteAllText(file, "skadevare");
            await Assert.ThrowsAsync<InvalidDataException>(() => Updater.OpenVerifiedAsync(file, sha));
        }
        finally { File.Delete(file); }
    }

    sealed class Fake(byte[] body, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(body) });
    }

    [Theory]
    [InlineData("v99.0.0", HttpStatusCode.OK, true, true)]
    [InlineData("v1.0.0", HttpStatusCode.OK, true, false)]
    [InlineData("v99.0.0", HttpStatusCode.Forbidden, false, false)]
    public async Task Skiller_mellom_nyeste_versjon_og_manglende_svar(string tag, HttpStatusCode status, bool ok, bool newer)
    {
        var result = await Updater.CheckAsync(Updater.CreateClient(new Fake(System.Text.Encoding.UTF8.GetBytes(Json(tag)), status)));
        Assert.Equal((ok, newer), (result.Ok, result.Newer is not null));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Fil_med_feil_kontrollsum_slettes(bool valid)
    {
        byte[] body = [1, 2, 3, 4, 5];
        var file = Path.GetTempFileName();
        try
        {
            var release = new Release(new(9, 0, 0), "https://example.com/a.exe", body.Length, Convert.ToHexString(SHA256.HashData(valid ? body : [0])).ToLowerInvariant());
            var download = Updater.DownloadAsync(Updater.CreateClient(new Fake(body)), release, file, new Progress<int>());
            if (valid)
            {
                await download;
                Assert.Equal(body, File.ReadAllBytes(file));
            }
            else
            {
                await Assert.ThrowsAsync<InvalidDataException>(() => download);
                Assert.False(File.Exists(file));
            }
        }
        finally { File.Delete(file); }
    }
}
