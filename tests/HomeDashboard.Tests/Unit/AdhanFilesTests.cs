using HomeDashboard.Configuration;
using HomeDashboard.Widgets.Prayer;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Tests.Unit;

public sealed class AdhanFilesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("homedash-adhan-").FullName;
    private readonly AdhanFiles _files;

    public AdhanFilesTests()
    {
        var options = Options.Create(new StorageOptions { DataDirectory = _folder });
        _files = new AdhanFiles(options, new HostingEnvironment { ContentRootPath = Path.GetTempPath() });
    }

    [Fact]
    public void Nothing_without_a_recording()
    {
        Assert.Null(_files.Find(fajr: false));
        Assert.Null(_files.Find(fajr: true));
    }

    [Fact]
    public void Fajr_uses_its_own_recording_when_there_is_one()
    {
        File.WriteAllBytes(Path.Combine(_folder, "adhan.m4a"), [1]);
        Assert.Equal(("adhan.m4a", "audio/mp4"), Describe(_files.Find(fajr: true)));

        File.WriteAllBytes(Path.Combine(_folder, "adhan-fajr.mp3"), [1]);
        Assert.Equal(("adhan-fajr.mp3", "audio/mpeg"), Describe(_files.Find(fajr: true)));
        Assert.Equal(("adhan.m4a", "audio/mp4"), Describe(_files.Find(fajr: false)));
    }

    private static (string, string) Describe(AdhanFile? file) => (Path.GetFileName(file!.Path), file.ContentType);

    public void Dispose() => Directory.Delete(_folder, recursive: true);
}
