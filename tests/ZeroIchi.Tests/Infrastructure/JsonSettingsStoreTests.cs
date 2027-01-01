using ZeroIchi.Infrastructure;
using ZeroIchi.Models;
using ZeroIchi.Models.Text;

namespace ZeroIchi.Tests.Infrastructure;

public sealed class JsonSettingsStoreTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    private string SettingsPath => Path.Combine(_tempDir, "settings.json");

    public JsonSettingsStoreTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private AppSettings LoadFrom(string json)
    {
        File.WriteAllText(SettingsPath, json);
        return new JsonSettingsStore(SettingsPath).Load();
    }

    [Fact]
    public void Save_ThenLoad_RoundTrips()
    {
        new JsonSettingsStore(SettingsPath).Save(new AppSettings { Language = "en" });

        Assert.Equal(new AppSettings { Language = "en" }, new JsonSettingsStore(SettingsPath).Load());
    }

    [Fact]
    public void Save_WritesCamelCaseJson()
    {
        new JsonSettingsStore(SettingsPath).Save(new AppSettings { Language = "en" });

        Assert.Contains("\"language\": \"en\"", File.ReadAllText(SettingsPath));
    }

    [Theory]
    [InlineData(TextColumnEncoding.Utf8)]
    [InlineData(TextColumnEncoding.ShiftJis)]
    [InlineData(TextColumnEncoding.Utf16Le)]
    [InlineData(TextColumnEncoding.Utf16Be)]
    public void SaveAndLoad_RoundTripsTextEncoding(TextColumnEncoding encoding)
    {
        var settings = new AppSettings { Language = "ja", TextEncoding = encoding };

        new JsonSettingsStore(SettingsPath).Save(settings);

        Assert.Equal(settings, new JsonSettingsStore(SettingsPath).Load());
    }

    [Fact]
    public void Save_WritesTextEncodingAsAName()
    {
        new JsonSettingsStore(SettingsPath).Save(new AppSettings { TextEncoding = TextColumnEncoding.Utf8 });

        Assert.Contains("\"textEncoding\": \"Utf8\"", File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void Load_WithoutTextEncoding_IsAscii()
    {
        var settings = LoadFrom("""{ "language": "en" }""");

        Assert.Equal(TextColumnEncoding.Ascii, settings.TextEncoding);
        Assert.Equal("en", settings.Language);
    }

    [Fact]
    public void Save_WritesBytesPerLineAsANumber()
    {
        var settings = new AppSettings { BytesPerLine = 32 };

        new JsonSettingsStore(SettingsPath).Save(settings);

        Assert.Contains("\"bytesPerLine\": 32", File.ReadAllText(SettingsPath));
        Assert.Equal(settings, new JsonSettingsStore(SettingsPath).Load());
    }

    [Fact]
    public void Load_WithoutBytesPerLine_Is16()
    {
        var settings = LoadFrom("""{ "language": "en" }""");

        Assert.Equal(16, settings.BytesPerLine);
        Assert.Equal("en", settings.Language);
    }

    [Fact]
    public void Save_CreatesTheFolder()
    {
        var path = Path.Combine(_tempDir, "ZeroIchi", "settings.json");

        new JsonSettingsStore(path).Save(new AppSettings { Language = "ja" });

        Assert.Equal("ja", new JsonSettingsStore(path).Load().Language);
    }

    [Fact]
    public void Load_MissingFile_ReturnsDefault()
    {
        Assert.Equal(AppSettings.Default, new JsonSettingsStore(SettingsPath).Load());
    }

    [Fact]
    public void Load_CorruptJson_ReturnsDefaultAndKeepsTheFile()
    {
        var settings = LoadFrom("{ not json");

        Assert.Equal(AppSettings.Default, settings);
        Assert.Equal("{ not json", File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void Load_JsonNull_ReturnsDefault()
    {
        Assert.Equal(AppSettings.Default, LoadFrom("null"));
    }

    [Fact]
    public void Load_LanguageOfTheWrongType_ReturnsDefault()
    {
        Assert.Equal(AppSettings.Default, LoadFrom("{ \"language\": 1 }"));
    }

    [Fact]
    public void Load_UnknownProperty_IsIgnored()
    {
        Assert.Equal("ja", LoadFrom("{ \"language\": \"ja\", \"theme\": \"dark\" }").Language);
    }

    [Fact]
    public void Save_WhenThePathIsADirectory_ThrowsAndLeavesNoTempFile()
    {
        Directory.CreateDirectory(SettingsPath);
        var store = new JsonSettingsStore(SettingsPath);

        var ex = Record.Exception(() => store.Save(new AppSettings { Language = "en" }));

        Assert.True(ex is IOException or UnauthorizedAccessException, $"Unexpected exception: {ex}");
        Assert.Empty(Directory.EnumerateFiles(_tempDir, "*.tmp"));
    }
}
