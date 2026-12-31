using ZeroIchi.Infrastructure;
using ZeroIchi.Models;

namespace ZeroIchi.Tests.Infrastructure;

public sealed class JsonWindowPlacementStoreTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    private string StorePath => Path.Combine(_tempDir, "window-state.json");

    public JsonWindowPlacementStoreTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private WindowPlacement? LoadFrom(string json)
    {
        File.WriteAllText(StorePath, json);
        return new JsonWindowPlacementStore(StorePath).Load();
    }

    [Fact]
    public void Save_ThenLoad_RoundTrips()
    {
        var placement = new WindowPlacement(-1200, 80, 1024.5, 640, IsMaximized: true);

        new JsonWindowPlacementStore(StorePath).Save(placement);

        Assert.Equal(placement, new JsonWindowPlacementStore(StorePath).Load());
    }

    [Fact]
    public void Save_ThenLoad_RoundTripsThePanelWidths()
    {
        var placement = new WindowPlacement(10, 20, 800, 600, IsMaximized: false, StructureWidth: 360, InspectorWidth: 300);

        new JsonWindowPlacementStore(StorePath).Save(placement);

        Assert.Equal(placement, new JsonWindowPlacementStore(StorePath).Load());
    }

    [Fact]
    public void Load_WithoutPanelWidths_KeepsTheRest()
    {
        var placement = LoadFrom("""{ "x": 10, "y": 20, "width": 800, "height": 600, "isMaximized": true }""");

        Assert.Equal(new WindowPlacement(10, 20, 800, 600, IsMaximized: true), placement);
    }

    [Fact]
    public void Save_ThenLoad_RoundTripsTheFontSize()
    {
        var placement = new WindowPlacement(10, 20, 800, 600, IsMaximized: false, EditorFontSize: 20);

        new JsonWindowPlacementStore(StorePath).Save(placement);

        Assert.Equal(placement, new JsonWindowPlacementStore(StorePath).Load());
    }

    [Fact]
    public void Load_WithoutTheFontSize_KeepsTheRest()
    {
        var placement = LoadFrom(
            """{ "x": 10, "y": 20, "width": 800, "height": 600, "isMaximized": true, "structureWidth": 360, "inspectorWidth": 300 }""");

        Assert.Equal(
            new WindowPlacement(10, 20, 800, 600, IsMaximized: true, StructureWidth: 360, InspectorWidth: 300, EditorFontSize: null),
            placement);
    }

    [Fact]
    public void Save_WritesCamelCaseJson()
    {
        new JsonWindowPlacementStore(StorePath).Save(new WindowPlacement(10, 20, 800, 600, IsMaximized: false));

        var json = File.ReadAllText(StorePath);
        Assert.Contains("\"x\": 10", json);
        Assert.Contains("\"isMaximized\": false", json);
    }

    [Fact]
    public void Save_CreatesTheFolder()
    {
        var path = Path.Combine(_tempDir, "ZeroIchi", "window-state.json");
        var placement = new WindowPlacement(10, 20, 800, 600, IsMaximized: false);

        new JsonWindowPlacementStore(path).Save(placement);

        Assert.Equal(placement, new JsonWindowPlacementStore(path).Load());
    }

    [Fact]
    public void Load_MissingFile_ReturnsNull()
    {
        Assert.Null(new JsonWindowPlacementStore(StorePath).Load());
    }

    [Fact]
    public void Load_CorruptJson_ReturnsNull()
    {
        Assert.Null(LoadFrom("{ not json"));
    }

    [Theory]
    [InlineData("""{ "x": 10, "y": 20 }""")]
    [InlineData("""{ "x": 10, "y": 20, "width": 0, "height": 600 }""")]
    [InlineData("""{ "x": 10, "y": 20, "width": 800, "height": -1 }""")]
    public void Load_WithoutAPositiveSize_ReturnsNull(string json)
    {
        Assert.Null(LoadFrom(json));
    }
}
