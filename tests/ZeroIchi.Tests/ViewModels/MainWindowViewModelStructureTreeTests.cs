using System.Text;
using ZeroIchi.Models.FileStructure.Ksy.Model;
using ZeroIchi.ViewModels;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.ViewModels;

public sealed class MainWindowViewModelStructureTreeTests : IDisposable
{
    static MainWindowViewModelStructureTreeTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private const string MagicYaml = """
        meta:
          id: zi
        seq:
          - id: magic
            contents: ZI
          - id: len
            type: u1
        instances:
          doubled:
            value: len * 2
        """;

    private const string NestedYaml = """
        meta:
          id: zi
        seq:
          - id: magic
            contents: ZI
          - id: hdr
            type: hdr
        instances:
          doubled:
            value: hdr.a * 2
        types:
          hdr:
            seq:
              - id: a
                type: u1
              - id: b
                type: u1
        """;

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    public MainWindowViewModelStructureTreeTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private async Task<MainWindowViewModel> OpenAsync(string fileName, byte[] content, params string[] yamls)
    {
        var registry = KsyTestRegistry.Create([.. yamls.Select(yaml => KsyModelBuilder.Parse(yaml).Format!)]);

        var path = Path.Combine(_tempDir, fileName);
        File.WriteAllBytes(path, content);
        var vm = ViewModelTestFactory.CreateViewModel();
        vm.KsyFormats = registry;
        await vm.OpenFileAsync(path);
        await vm.StructureUpdate;
        return vm;
    }

    private static string Names(MainWindowViewModel vm) => string.Join(",", vm.StructureTreeItems.Select(i => i.Name));

    private static string TopNames(MainWindowViewModel vm) =>
        string.Join(",", vm.StructureTreeItems.Where(i => i.Depth == 0).Select(i => i.Name));

    [Fact]
    public async Task OpenFile_MatchingKsyDefinition_BuildsTheTreeWithTheInterpreter()
    {
        var vm = await OpenAsync("a.bin", "ZI\u0005"u8.ToArray(), MagicYaml);
        try
        {
            Assert.Equal("magic,len,doubled", Names(vm));
            Assert.NotNull(vm.StructureColors);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task OpenFile_NoKsyMatch_LeavesTheTreeEmpty()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

        var vm = await OpenAsync("a.png", png, MagicYaml);
        try
        {
            Assert.Empty(vm.StructureTreeItems);
            Assert.Null(vm.StructureColors);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    private static readonly byte[] Png =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0, 0, 0, 13, .. "IHDR"u8, 0, 0, 0, 1, 0, 0, 0, 1, 8, 2, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, .. "IEND"u8, 0, 0, 0, 0,
    ];

    private async Task<MainWindowViewModel> OpenWithTheBuiltinFormatsAsync(string fileName, byte[] content)
    {
        var path = Path.Combine(_tempDir, fileName);
        File.WriteAllBytes(path, content);
        var vm = CreateViewModel();
        await vm.OpenFileAsync(path);
        await vm.StructureUpdate;
        return vm;
    }

    [Fact]
    public async Task OpenFile_PngUsesTheBuiltinDefinitionByDefault()
    {
        var vm = await OpenWithTheBuiltinFormatsAsync("a.png", Png);
        try
        {
            Assert.Equal("magic,ihdr_len,ihdr_type,ihdr,ihdr_crc,IEND", TopNames(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task OpenFile_IgnoresTheFileExtension()
    {
        var png = await OpenWithTheBuiltinFormatsAsync("a.txt", Png);
        var unknown = await OpenWithTheBuiltinFormatsAsync("b.png", new byte[16]);
        try
        {
            Assert.Equal("magic,ihdr_len,ihdr_type,ihdr,ihdr_crc,IEND", TopNames(png));
            Assert.Empty(unknown.StructureTreeItems);
        }
        finally
        {
            await png.DisposeDocumentAsync();
            await unknown.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task SelectingANodeWithoutRange_KeepsTheCursorAndSelection()
    {
        var vm = await OpenAsync("a.bin", "ZI\u0005"u8.ToArray(), MagicYaml);
        try
        {
            vm.SelectedStructureItem = vm.StructureTreeItems.Single(i => i.Name == "len");

            vm.SelectedStructureItem = vm.StructureTreeItems.Single(i => i.Name == "doubled");

            Assert.Equal((2L, 2L, 1L), (vm.CursorPosition, vm.SelectionStart, vm.SelectionLength));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    private static StructureTreeItem Item(MainWindowViewModel vm, string name) =>
        vm.StructureTreeItems.Single(i => i.Name == name);

    [Fact]
    public async Task CollapsingAndExpandingANode_SelectsTheVisibleNodeAtTheCursor()
    {
        var vm = await OpenAsync("a.bin", "ZI\u0005\u0006"u8.ToArray(), NestedYaml);
        try
        {
            vm.CollapseStructureTreeCommand.Execute(null);
            vm.ToggleExpandCommand.Execute(Item(vm, "hdr"));
            vm.CursorPosition = 3;
            Assert.Same(Item(vm, "b"), vm.SelectedStructureItem);

            vm.ToggleExpandCommand.Execute(Item(vm, "hdr"));
            Assert.Same(Item(vm, "hdr"), vm.SelectedStructureItem);

            vm.ToggleExpandCommand.Execute(Item(vm, "hdr"));
            Assert.Same(Item(vm, "b"), vm.SelectedStructureItem);
            Assert.Equal(3, vm.CursorPosition);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Theory]
    [InlineData("hdr")]
    [InlineData("doubled")]
    public async Task ExpandingANode_KeepsTheNodeSelectedByTheUser(string selected)
    {
        var vm = await OpenAsync("a.bin", "ZI\u0005\u0006"u8.ToArray(), NestedYaml);
        try
        {
            vm.CollapseStructureTreeCommand.Execute(null);
            vm.SelectedStructureItem = Item(vm, selected);

            vm.ToggleExpandCommand.Execute(Item(vm, "hdr"));

            Assert.Same(Item(vm, selected), vm.SelectedStructureItem);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    private static void ThrowOnceWhenChanged(MainWindowViewModel vm, string propertyName)
    {
        var thrown = false;
        vm.PropertyChanged += (_, e) =>
        {
            if (thrown || e.PropertyName != propertyName) return;
            thrown = true;
            throw new InvalidOperationException();
        };
    }

    [Fact]
    public async Task MovingTheCursor_AfterSelectingANodeThrows_SelectsTheNodeAtTheCursor()
    {
        var vm = await OpenAsync("a.bin", "ZI\u0005"u8.ToArray(), MagicYaml);
        try
        {
            ThrowOnceWhenChanged(vm, nameof(MainWindowViewModel.CursorPosition));
            Assert.Throws<InvalidOperationException>(() =>
                vm.SelectedStructureItem = vm.StructureTreeItems.Single(i => i.Name == "len"));

            vm.CursorPosition = 0;

            Assert.Equal("magic", vm.SelectedStructureItem?.Name);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task SelectingANode_AfterMovingTheCursorThrows_MovesTheCursorToTheNode()
    {
        var vm = await OpenAsync("a.bin", "ZI\u0005"u8.ToArray(), MagicYaml);
        try
        {
            ThrowOnceWhenChanged(vm, nameof(MainWindowViewModel.SelectedStructureItem));
            Assert.Throws<InvalidOperationException>(() => vm.CursorPosition = 2);

            vm.SelectedStructureItem = vm.StructureTreeItems.Single(i => i.Name == "magic");

            Assert.Equal((0L, 0L, 2L), (vm.CursorPosition, vm.SelectionStart, vm.SelectionLength));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    private static readonly byte[] Wav =
    [
        .. "RIFF"u8, 40, 0, 0, 0, .. "WAVE"u8,
        .. "fmt "u8, 16, 0, 0, 0, 1, 0, 1, 0, 0x40, 0x1F, 0, 0, 0x40, 0x1F, 0, 0, 1, 0, 8, 0,
        .. "data"u8, 4, 0, 0, 0, 1, 2, 3, 4,
    ];

    [Fact]
    public async Task OpenFile_Wav_ListsTheChunksByName()
    {
        var vm = await OpenWithTheBuiltinFormatsAsync("a.wav", Wav);
        try
        {
            Assert.Equal("magic,len_data,form_type,fmt,data", TopNames(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task MovingTheCursor_SelectsTheDeepestNodeInsideAnOmittedList()
    {
        var vm = await OpenWithTheBuiltinFormatsAsync("a.wav", Wav);
        try
        {
            vm.CursorPosition = 16;

            Assert.Equal("/chunks/chunks[0]/len_data", vm.SelectedStructureItem?.Key);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    private const string DeepYaml = """
        meta:
          id: zi
        seq:
          - id: magic
            contents: ZI
          - id: outer
            type: outer
        types:
          outer:
            seq:
              - id: inner
                type: inner
          inner:
            seq:
              - id: a
                type: u1
        """;

    [Fact]
    public async Task CollapseAll_LeavesOnlyTheTopRows()
    {
        var vm = await OpenAsync("a.bin", "ZI\u0005"u8.ToArray(), DeepYaml);
        try
        {
            Assert.Equal("magic,outer,inner,a", Names(vm));

            vm.CollapseStructureTreeCommand.Execute(null);
            Assert.Equal("magic,outer", Names(vm));

            vm.ToggleExpandCommand.Execute(Item(vm, "outer"));
            Assert.Equal("magic,outer,inner", Names(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task CollapseAll_SelectsTheVisibleNodeAtTheCursor()
    {
        var vm = await OpenAsync("a.bin", "ZI\u0005\u0006"u8.ToArray(), NestedYaml);
        try
        {
            vm.SelectedStructureItem = Item(vm, "b");

            vm.CollapseStructureTreeCommand.Execute(null);

            Assert.Same(Item(vm, "hdr"), vm.SelectedStructureItem);
            Assert.Equal((3L, 3L, 1L), (vm.CursorPosition, vm.SelectionStart, vm.SelectionLength));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task CollapseAll_KeepsAPickedTopNode()
    {
        var vm = await OpenAsync("a.bin", "ZI\u0005\u0006"u8.ToArray(), NestedYaml);
        try
        {
            vm.SelectedStructureItem = Item(vm, "doubled");

            vm.CollapseStructureTreeCommand.Execute(null);

            Assert.Same(Item(vm, "doubled"), vm.SelectedStructureItem);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task CollapseAll_IsDisabledWhenNothingIsExpanded()
    {
        var vm = await OpenAsync("a.bin", "ZI\u0005\u0006"u8.ToArray(), NestedYaml);
        var states = new List<bool>();
        vm.CollapseStructureTreeCommand.CanExecuteChanged += (_, _) => states.Add(vm.CollapseStructureTreeCommand.CanExecute(null));
        try
        {
            vm.CollapseStructureTreeCommand.Execute(null);
            Assert.False(vm.CollapseStructureTreeCommand.CanExecute(null));

            vm.ToggleExpandCommand.Execute(Item(vm, "hdr"));
            Assert.True(states[^1]);

            vm.ToggleExpandCommand.Execute(Item(vm, "hdr"));
            Assert.False(states[^1]);

            vm.ToggleExpandCommand.Execute(Item(vm, "hdr"));
            vm.CollapseStructureTreeCommand.Execute(null);
            Assert.False(states[^1]);

            vm.ToggleExpandCommand.Execute(Item(vm, "hdr"));
            await vm.NewFileCommand.ExecuteAsync(null);
            Assert.False(states[^1]);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task OpenFile_ExpandsASmallTree()
    {
        var vm = await OpenAsync("a.bin", "ZI\u0005\u0006"u8.ToArray(), NestedYaml);
        try
        {
            Assert.Equal("magic,hdr,a,b,doubled", Names(vm));
            Assert.True(vm.CollapseStructureTreeCommand.CanExecute(null));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task OpeningAnotherFile_ResetsTheExpansion()
    {
        var vm = await OpenAsync("a.bin", "ZI\u0005\u0006"u8.ToArray(), NestedYaml);
        try
        {
            vm.CollapseStructureTreeCommand.Execute(null);
            var path = Path.Combine(_tempDir, "b.bin");
            File.WriteAllBytes(path, "ZI\u0007\u0008"u8.ToArray());

            await vm.OpenFileAsync(path);
            await vm.StructureUpdate;

            Assert.Equal("magic,hdr,a,b,doubled", Names(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }
}
