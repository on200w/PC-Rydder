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
    public void Krever_riktig_fil_med_kontrollsum()
    {
        Assert.Null(Updater.Parse(Json("v9.0.0", asset: "annet.zip"), new Version(3, 2, 0)));
        Assert.Null(Updater.Parse(Json("v9.0.0", digest: "null"), new Version(3, 2, 0)));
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
