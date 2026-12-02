using ZeroIchi.Models;

namespace ZeroIchi.Tests.Models;

public sealed class RecentFilesTests
{
    private readonly InMemoryRecentFilesStore _store = new();

    [Fact]
    public void Add_PutsThePathFirst()
    {
        _store.Files = [@"C:\a.bin"];
        var recent = new RecentFiles(_store);

        recent.Add(@"C:\b.bin");

        Assert.Equal([@"C:\b.bin", @"C:\a.bin"], recent.Items);
        Assert.Equal([@"C:\b.bin", @"C:\a.bin"], _store.Files);
    }

    [Fact]
    public void Add_ExistingPath_MovesItFirstWithoutDuplicating()
    {
        _store.Files = [@"C:\a.bin", @"C:\b.bin", @"C:\c.bin"];
        var recent = new RecentFiles(_store);

        recent.Add(@"C:\c.bin");

        Assert.Equal([@"C:\c.bin", @"C:\a.bin", @"C:\b.bin"], recent.Items);
    }

    [Fact]
    public void Add_PathDifferingOnlyInCase_IsTheSameFileOnlyOnWindows()
    {
        _store.Files = ["/Data/A.bin", "/b.bin"];
        var recent = new RecentFiles(_store);

        recent.Add("/data/a.bin");

        string[] expected = OperatingSystem.IsWindows()
            ? ["/data/a.bin", "/b.bin"]
            : ["/data/a.bin", "/Data/A.bin", "/b.bin"];
        Assert.Equal(expected, recent.Items);
    }

    [Fact]
    public void Add_KeepsAtMostTheMaximumCount()
    {
        _store.Files = Enumerable.Range(0, RecentFiles.MaxCount).Select(i => $@"C:\{i}.bin").ToArray();
        var recent = new RecentFiles(_store);

        recent.Add(@"C:\new.bin");

        Assert.Equal(RecentFiles.MaxCount, recent.Items.Count);
        Assert.Equal(@"C:\new.bin", recent.Items[0]);
        Assert.DoesNotContain($@"C:\{RecentFiles.MaxCount - 1}.bin", recent.Items);
    }

    [Fact]
    public void Add_KeepsEntriesAnotherWindowSavedAfterLoading()
    {
        _store.Files = [@"C:\a.bin"];
        var recent = new RecentFiles(_store);
        _store.Files = [@"C:\other.bin", @"C:\a.bin"];

        recent.Add(@"C:\b.bin");

        Assert.Equal([@"C:\b.bin", @"C:\other.bin", @"C:\a.bin"], recent.Items);
    }

    [Fact]
    public void Remove_DropsThePath()
    {
        _store.Files = [@"C:\a.bin", @"C:\b.bin"];
        var recent = new RecentFiles(_store);

        recent.Remove(@"C:\a.bin");

        Assert.Equal([@"C:\b.bin"], recent.Items);
        Assert.Equal([@"C:\b.bin"], _store.Files);
    }

    [Fact]
    public void Clear_EmptiesTheList()
    {
        _store.Files = [@"C:\a.bin", @"C:\b.bin"];
        var recent = new RecentFiles(_store);

        recent.Clear();

        Assert.Empty(recent.Items);
        Assert.Empty(_store.Files);
    }

    [Fact]
    public void Reload_PicksUpEntriesSavedByAnotherWindow()
    {
        var recent = new RecentFiles(_store);
        _store.Files = [@"C:\other.bin"];

        recent.Reload();

        Assert.Equal([@"C:\other.bin"], recent.Items);
    }

    [Fact]
    public void Add_SaveFails_KeepsTheChangeInMemory()
    {
        var recent = new RecentFiles(_store);
        _store.SaveException = new IOException("The file is locked.");

        recent.Add(@"C:\a.bin");

        Assert.Equal([@"C:\a.bin"], recent.Items);
    }

    [Fact]
    public void Add_SameFileDifferingOnlyInCase_ReplacesExistingEntry()
    {
        if (OperatingSystem.IsWindows())
            return;
        using var dir = new TempDirectory();
        var lower = Path.Combine(dir.Path, "foo.bin");
        var upper = Path.Combine(dir.Path, "Foo.bin");
        File.WriteAllBytes(lower, [1]);
        if (!File.Exists(upper))
            return;
        var recent = new RecentFiles(_store);

        recent.Add(lower);
        recent.Add(upper);

        Assert.Equal([upper], recent.Items);
    }

    [Fact]
    public void Add_DistinctFilesDifferingOnlyInCase_KeepsBoth()
    {
        using var dir = new TempDirectory();
        var lower = Path.Combine(dir.Path, "foo.bin");
        var upper = Path.Combine(dir.Path, "Foo.bin");
        File.WriteAllBytes(lower, [1]);
        if (File.Exists(upper))
            return;
        File.WriteAllBytes(upper, [2]);
        var recent = new RecentFiles(_store);

        recent.Add(lower);
        recent.Add(upper);

        Assert.Equal([upper, lower], recent.Items);
    }

    [Fact]
    public void Add_HardLinkToExistingEntry_ReplacesExistingEntry()
    {
        if (OperatingSystem.IsWindows())
            return;
        using var dir = new TempDirectory();
        var target = Path.Combine(dir.Path, "target.bin");
        var link = Path.Combine(dir.Path, "link.bin");
        File.WriteAllBytes(target, [1]);
        TestLinks.CreateHardLink(link, target);
        var recent = new RecentFiles(_store);

        recent.Add(target);
        recent.Add(link);

        Assert.Equal([link], recent.Items);
    }

    [Fact]
    public void Add_MissingFiles_ComparesByPath()
    {
        using var dir = new TempDirectory();
        var a = Path.Combine(dir.Path, "missing-a.bin");
        var b = Path.Combine(dir.Path, "missing-b.bin");
        var recent = new RecentFiles(_store);

        recent.Add(a);
        recent.Add(b);
        recent.Add(a);

        Assert.Equal([a, b], recent.Items);
    }

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        public TempDirectory() => Directory.CreateDirectory(Path);

        public void Dispose() => Directory.Delete(Path, true);
    }
}
