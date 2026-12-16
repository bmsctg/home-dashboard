namespace HomeDashboard.Tests.Fakes;

/// <summary>Fixture files in TestData/, captured for 2026-12-15 07:00 Stockholm time.</summary>
internal static class TestData
{
    public static string PathOf(string name) => Path.Combine(AppContext.BaseDirectory, "TestData", name);

    public static string Text(string name) => File.ReadAllText(PathOf(name));

    public static Stream Open(string name) => File.OpenRead(PathOf(name));
}
