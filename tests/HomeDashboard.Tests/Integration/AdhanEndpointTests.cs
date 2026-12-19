using System.Net;

namespace HomeDashboard.Tests.Integration;

public sealed class AdhanEndpointTests(DashboardFactory factory) : IClassFixture<DashboardFactory>
{
    private static readonly byte[] Regular = [0x49, 0x44, 0x33, 1, 2, 3];
    private static readonly byte[] Fajr = [0x49, 0x44, 0x33, 9, 8, 7];

    [Fact]
    public async Task Serves_the_recordings_with_range_support_and_falls_back_for_fajr()
    {
        using var client = factory.CreateClient();
        var ct = TestContext.Current.CancellationToken;
        Directory.CreateDirectory(factory.DataDirectory);
        var regular = Path.Combine(factory.DataDirectory, "adhan.mp3");
        var fajr = Path.Combine(factory.DataDirectory, "adhan-fajr.mp3");
        try
        {
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(new Uri("/api/adhan/regular", UriKind.Relative), ct)).StatusCode);

            await File.WriteAllBytesAsync(regular, Regular, ct);
            using var response = await client.GetAsync(new Uri("/api/adhan/regular", UriKind.Relative), ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("audio/mpeg", response.Content.Headers.ContentType?.MediaType);
            Assert.Equal("bytes", Assert.Single(response.Headers.AcceptRanges));
            Assert.Equal(Regular, await response.Content.ReadAsByteArrayAsync(ct));

            Assert.Equal(Regular, await client.GetByteArrayAsync(new Uri("/api/adhan/fajr", UriKind.Relative), ct));
            await File.WriteAllBytesAsync(fajr, Fajr, ct);
            Assert.Equal(Fajr, await client.GetByteArrayAsync(new Uri("/api/adhan/fajr", UriKind.Relative), ct));

            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(new Uri("/api/adhan/..%2Fadhan", UriKind.Relative), ct)).StatusCode);
        }
        finally
        {
            File.Delete(regular);
            File.Delete(fajr);
        }
    }
}
