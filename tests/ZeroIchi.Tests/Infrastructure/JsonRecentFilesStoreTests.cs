using ZeroIchi.Infrastructure;

namespace ZeroIchi.Tests.Infrastructure;

public sealed class JsonRecentFilesStoreTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    private string StorePath => Path.Combine(_tempDir, "recent-files.json");

    public JsonRecentFilesStoreTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private IReadOnlyList<string> LoadFrom(string json)
    {
        File.WriteAllText(StorePath, json);
        return new JsonRecentFilesStore(StorePath).Load();
    }

    [Fact]
    public void Save_ThenLoad_RoundTrips()
    {
        new JsonRecentFilesStore(StorePath).Save([@"C:\a.bin", @"C:\b.bin"]);

        Assert.Equal([@"C:\a.bin", @"C:\b.bin"], new JsonRecentFilesStore(StorePath).Load());
    }

    [Fact]
    public void Save_WritesTheFilesUnderACamelCaseKey()
    {
        new JsonRecentFilesStore(StorePath).Save(["a.bin"]);

        Assert.Contains("\"files\": [", File.ReadAllText(StorePath));
    }

    [Fact]
    public void Save_CreatesTheFolder()
    {
        var path = Path.Combine(_tempDir, "ZeroIchi", "recent-files.json");

        new JsonRecentFilesStore(path).Save(["a.bin"]);

        Assert.Equal(["a.bin"], new JsonRecentFilesStore(path).Load());
    }

    [Fact]
    public void Load_MissingFile_ReturnsAnEmptyList()
    {
        Assert.Empty(new JsonRecentFilesStore(StorePath).Load());
    }

    [Fact]
    public void Load_CorruptJson_ReturnsAnEmptyList()
    {
        Assert.Empty(LoadFrom("{ not json"));
    }

    [Fact]
    public void Load_NullFiles_ReturnsAnEmptyList()
    {
        Assert.Empty(LoadFrom("""{ "files": null }"""));
    }

    [Fact]
    public void Load_SkipsNullAndBlankEntries()
    {
        Assert.Equal(["a.bin"], LoadFrom("""{ "files": [null, "", "  ", "a.bin"] }"""));
    }
}
