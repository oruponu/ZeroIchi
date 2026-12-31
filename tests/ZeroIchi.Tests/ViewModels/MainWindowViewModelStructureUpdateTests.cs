using System.Text;
using ZeroIchi.Models.Buffers;
using ZeroIchi.Models.Commands;
using ZeroIchi.Models.FileStructure.Ksy;
using ZeroIchi.Models.FileStructure.Ksy.Expressions;
using ZeroIchi.Models.FileStructure.Ksy.Model;
using ZeroIchi.Models.FileStructure.Ksy.Runtime;
using ZeroIchi.Models.FileTypes;
using ZeroIchi.Services;
using ZeroIchi.ViewModels;

namespace ZeroIchi.Tests.ViewModels;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowViewModelStructureUpdateTests : IDisposable
{
    static MainWindowViewModelStructureUpdateTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    internal sealed class GateNative(bool honorsCancellation = true) : IKsyNativeType
    {
        private int _calls;

        public string Name => "gate";
        public ManualResetEventSlim Release { get; } = new(initialState: false);
        public ManualResetEventSlim Entered { get; } = new(initialState: false);
        public int Calls => Volatile.Read(ref _calls);

        public KsyNativeResult Read(KsStream stream, IReadOnlyList<KsValue> arguments)
        {
            Interlocked.Increment(ref _calls);
            Entered.Set();
            var start = stream.Position;
            if (honorsCancellation)
            {
                while (!Release.Wait(5))
                {
                    stream.ReadInteger(1, false, true);
                    stream.Seek(start);
                }
            }
            else
            {
                Release.Wait();
            }
            stream.ReadInteger(1, false, true);
            stream.Seek(start);
            return new KsyNativeResult(0, []);
        }
    }

    internal const string GateYaml = """
        meta:
          id: zi
          ks-opaque-types: true
        seq:
          - id: magic
            contents: ZI
          - id: wait
            type: gate
          - id: len
            type: u1
        """;

    private const string NestedYaml = """
        meta:
          id: zi
        seq:
          - id: magic
            contents: ZI
          - id: hdr
            type: hdr
        types:
          hdr:
            seq:
              - id: len
                type: u1
        """;

    private const string OtherYaml = """
        meta:
          id: zj
        seq:
          - id: magic
            contents: ZJ
          - id: other
            type: u1
        """;

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    public MainWindowViewModelStructureUpdateTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    internal static KsyFormatRegistry Registry(GateNative? gate, params string[] yamls)
    {
        var natives = new KsyNativeTypeRegistry();
        if (gate is not null) natives.Register(gate);
        return KsyTestRegistry.Create([.. yamls.Select(yaml => KsyModelBuilder.Parse(yaml, "main", null, natives).Format!)]);
    }

    internal string Write(string name, byte[] content)
    {
        var path = Path.Combine(_tempDir, name);
        File.WriteAllBytes(path, content);
        return path;
    }

    internal static MainWindowViewModel Create(KsyFormatRegistry registry, TimeSpan? debounce = null,
        StubDialogService? dialog = null)
    {
        var vm = ViewModelTestFactory.CreateViewModel(dialog ?? new StubDialogService());
        vm.KsyFormats = registry;
        if (debounce is { } structureDebounce) vm.StructureDebounce = structureDebounce;
        return vm;
    }

    internal static string Names(MainWindowViewModel vm) => string.Join(",", vm.StructureTreeItems.Select(i => i.Name));

    internal static string Len(MainWindowViewModel vm) => vm.StructureTreeItems.Single(i => i.Name == "len").Description;

    internal static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out");
            await Task.Delay(5);
        }
    }

    [Fact]
    public Task Parse_ReleasesTheSnapshotWhenItEnds() => HeadlessTestApp.RunAsync(async () =>
    {
        var gate = new GateNative();
        var vm = Create(Registry(gate, GateYaml), TimeSpan.Zero);
        await vm.OpenFileAsync(Write("a.bin", "ZI\u0005"u8.ToArray()));
        try
        {
            await WaitUntil(() => gate.Entered.IsSet);
            Assert.Equal(1, vm.Document!.LiveSnapshotCount);

            gate.Release.Set();
            await vm.StructureUpdate;

            Assert.Equal(0, vm.Document.LiveSnapshotCount);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    });

    [Fact]
    public Task Edit_WhileParsing_ReleasesTheSnapshotsOfBothParses() => HeadlessTestApp.RunAsync(async () =>
    {
        var gate = new GateNative(honorsCancellation: false);
        var vm = Create(Registry(gate, GateYaml), TimeSpan.Zero);
        await vm.OpenFileAsync(Write("a.bin", "ZI\u0005"u8.ToArray()));
        try
        {
            await WaitUntil(() => gate.Entered.IsSet);

            vm.OnByteModified(2, 9, cursorPositionAfter: 2);
            await WaitUntil(() => vm.Document!.LiveSnapshotCount == 2);
            gate.Release.Set();
            await vm.StructureUpdate;

            Assert.Equal(0, vm.Document!.LiveSnapshotCount);
        }
        finally
        {
            gate.Release.Set();
            await vm.DisposeDocumentAsync();
        }
    });

    [Fact]
    public Task Edits_InQuickSuccession_ParseOnlyOnce() => HeadlessTestApp.RunAsync(async () =>
    {
        var gate = new GateNative();
        gate.Release.Set();
        var vm = Create(Registry(gate, GateYaml), TimeSpan.FromMilliseconds(200));
        await vm.OpenFileAsync(Write("a.bin", "ZI\u0005"u8.ToArray()));
        await vm.StructureUpdate;
        try
        {
            vm.OnByteModified(2, 6, cursorPositionAfter: 2);
            vm.OnByteModified(2, 7, cursorPositionAfter: 2);
            vm.OnByteModified(2, 8, cursorPositionAfter: 2);
            await vm.StructureUpdate;

            Assert.Equal(2, gate.Calls);
            Assert.Equal("8", Len(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    });

    [Fact]
    public Task Edit_WhileParsing_DoesNotApplyTheStaleResult() => HeadlessTestApp.RunAsync(async () =>
    {
        var gate = new GateNative();
        var vm = Create(Registry(gate, GateYaml), TimeSpan.Zero);
        await vm.OpenFileAsync(Write("a.bin", "ZI\u0005"u8.ToArray()));
        try
        {
            await WaitUntil(() => gate.Entered.IsSet);
            Assert.Empty(vm.StructureTreeItems);

            vm.OnByteModified(2, 9, cursorPositionAfter: 2);
            gate.Release.Set();
            await vm.StructureUpdate;

            Assert.Equal("9", Len(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    });

    [Fact]
    public Task OpenAnotherFile_WhileParsing_ShowsOnlyTheNewFile() => HeadlessTestApp.RunAsync(async () =>
    {
        var gate = new GateNative();
        var vm = Create(Registry(gate, GateYaml, OtherYaml));
        await vm.OpenFileAsync(Write("a.bin", "ZI\u0005"u8.ToArray()));
        try
        {
            await WaitUntil(() => gate.Entered.IsSet);

            await vm.OpenFileAsync(Write("b.bin", "ZJ\u0001"u8.ToArray()));
            await vm.StructureUpdate;

            Assert.Equal("magic,other", Names(vm));
            Assert.False(gate.Release.IsSet);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    });

    [Fact]
    public Task Reparse_ResyncsTheSelectionToTheCursor() => HeadlessTestApp.RunAsync(async () =>
    {
        var gate = new GateNative();
        gate.Release.Set();
        var vm = Create(Registry(gate, GateYaml), TimeSpan.Zero);
        await vm.OpenFileAsync(Write("a.bin", "ZI\u0005"u8.ToArray()));
        await vm.StructureUpdate;
        try
        {
            vm.CursorPosition = 2;
            vm.OnByteModified(2, 9, cursorPositionAfter: 2);
            await vm.StructureUpdate;

            Assert.Equal("len", vm.SelectedStructureItem?.Name);
            Assert.Contains(vm.SelectedStructureItem!, vm.StructureTreeItems);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    });

    [Fact]
    public Task SelectingAStaleNodePastTheEnd_ClampsTheSelection() => HeadlessTestApp.RunAsync(async () =>
    {
        var gate = new GateNative();
        gate.Release.Set();
        var vm = Create(Registry(gate, GateYaml), TimeSpan.FromSeconds(30));
        await vm.OpenFileAsync(Write("a.bin", "ZI\u0005"u8.ToArray()));
        await vm.StructureUpdate;
        try
        {
            vm.OnBytesDeleted(0, 2, cursorPositionAfter: 0);

            vm.SelectedStructureItem = vm.StructureTreeItems.Single(i => i.Name == "len");

            Assert.Equal((1L, 1L, 0L), (vm.CursorPosition, vm.SelectionStart, vm.SelectionLength));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    });

    [Fact]
    public Task DeletingEverything_ClearsTheTreeWithoutWaiting() => HeadlessTestApp.RunAsync(async () =>
    {
        var gate = new GateNative();
        gate.Release.Set();
        var vm = Create(Registry(gate, GateYaml), TimeSpan.FromSeconds(30));
        await vm.OpenFileAsync(Write("a.bin", "ZI\u0005"u8.ToArray()));
        await vm.StructureUpdate;
        try
        {
            vm.OnBytesDeleted(0, 3, cursorPositionAfter: 0);

            Assert.Empty(vm.StructureTreeItems);
            Assert.Null(vm.StructureColors);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    });

    [Fact]
    public Task Reparse_KeepsExpandedNodes() => HeadlessTestApp.RunAsync(async () =>
    {
        var vm = Create(Registry(null, NestedYaml), TimeSpan.Zero);
        await vm.OpenFileAsync(Write("a.bin", "ZI\u0005"u8.ToArray()));
        await vm.StructureUpdate;
        try
        {
            vm.CollapseStructureTreeCommand.Execute(null);
            vm.ToggleExpandCommand.Execute(vm.StructureTreeItems.Single(i => i.Name == "hdr"));
            vm.OnByteModified(2, 9, cursorPositionAfter: 2);
            await vm.StructureUpdate;
            Assert.Equal("magic,hdr,len", Names(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    });

    [Fact]
    public Task Reparse_KeepsOnlyTheExpandedNodeAmongNodesWithTheSameName() => HeadlessTestApp.RunAsync(async () =>
    {
        const string yaml = """
            meta:
              id: zi
            seq:
              - id: magic
                contents: ZI
              - id: a
                type: pair
              - id: b
                type: pair
            types:
              pair:
                seq:
                  - id: inner
                    type: leaf
              leaf:
                seq:
                  - id: v
                    type: u1
            """;
        var vm = Create(Registry(null, yaml), TimeSpan.Zero);
        await vm.OpenFileAsync(Write("a.bin", "ZI\u0001\u0002"u8.ToArray()));
        await vm.StructureUpdate;
        try
        {
            vm.CollapseStructureTreeCommand.Execute(null);
            vm.ToggleExpandCommand.Execute(vm.StructureTreeItems.Single(i => i.Name == "a"));
            vm.ToggleExpandCommand.Execute(vm.StructureTreeItems.Single(i => i.Name == "b"));
            vm.ToggleExpandCommand.Execute(vm.StructureTreeItems.First(i => i.Name == "inner"));
            Assert.Equal("magic,a,inner,v,b,inner", Names(vm));

            vm.OnByteModified(2, 9, cursorPositionAfter: 2);
            await vm.StructureUpdate;

            Assert.Equal("magic,a,inner,v,b,inner", Names(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    });

    [Fact]
    public Task UnexpectedFailure_ClearsTheTreeWithoutThrowing() => HeadlessTestApp.RunAsync(async () =>
    {
        var vm = ViewModelTestFactory.CreateViewModel();
        vm.KsyFormats = new KsyFormatRegistry(() => throw new InvalidOperationException("broken"));
        await vm.OpenFileAsync(Write("a.bin", PngGateContent));
        try
        {
            await vm.StructureUpdate;

            Assert.Empty(vm.StructureTreeItems);
            Assert.Null(vm.StructureColors);
            Assert.Equal("", vm.StatusBarFileTypeText);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    });

    [Fact]
    public Task UnexpectedFailureAfterASuccessfulParse_ClearsAllThree() => HeadlessTestApp.RunAsync(async () =>
    {
        var detections = 0;
        var format = KsyModelBuilder.Parse(NestedYaml, "main", null, new KsyNativeTypeRegistry()).Format!;
        var registry = KsyTestRegistry.Create(
            detector => () => ++detections == 1 ? detector : throw new InvalidOperationException("broken"), format);
        var vm = Create(registry, TimeSpan.Zero);
        await vm.OpenFileAsync(Write("a.bin", "ZI\u0005"u8.ToArray()));
        try
        {
            await vm.StructureUpdate;
            Assert.Equal("zi", vm.StatusBarFileTypeText);
            Assert.NotEmpty(vm.StructureTreeItems);
            Assert.NotNull(vm.StructureColors);

            vm.OnByteModified(2, 9, cursorPositionAfter: 2);
            await vm.StructureUpdate;

            Assert.Equal(2, detections);
            Assert.Equal("", vm.StatusBarFileTypeText);
            Assert.Empty(vm.StructureTreeItems);
            Assert.Null(vm.StructureColors);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    });

    private const string PngGateYaml = """
        meta:
          id: zp
          ks-opaque-types: true
        seq:
          - id: magic
            contents: [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]
          - id: wait
            type: gate
          - id: len
            type: u1
        """;

    private const string ZjGateYaml = """
        meta:
          id: zj
          ks-opaque-types: true
        seq:
          - id: magic
            contents: ZJ
          - id: wait
            type: gate
          - id: other
            type: u1
        """;

    private static readonly byte[] PngGateContent = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x05];

    [Fact]
    public Task OpeningAnotherFile_ShowsNoFileTypeUntilItsParseEnds() => HeadlessTestApp.RunAsync(async () =>
    {
        Assert.Equal("png", FileTypeDetector.Default.Detect(new ArrayByteBuffer(PngGateContent))?.Extension);
        var gate = new GateNative();
        var vm = Create(Registry(gate, PngGateYaml), TimeSpan.Zero);
        try
        {
            gate.Release.Set();
            await vm.OpenFileAsync(Write("a.png", PngGateContent));
            await vm.StructureUpdate;
            Assert.Equal("zp", vm.StatusBarFileTypeText);

            gate.Release.Reset();
            gate.Entered.Reset();
            await vm.OpenFileAsync(Write("b.png", PngGateContent));

            Assert.Equal("", vm.StatusBarFileTypeText);
            Assert.Empty(vm.StructureTreeItems);
            Assert.Null(vm.StructureColors);

            await WaitUntil(() => gate.Entered.IsSet);

            Assert.Equal("", vm.StatusBarFileTypeText);
            Assert.Empty(vm.StructureTreeItems);
            Assert.Null(vm.StructureColors);

            gate.Release.Set();
            await vm.StructureUpdate;

            Assert.Equal("zp", vm.StatusBarFileTypeText);
        }
        finally
        {
            gate.Release.Set();
            await vm.DisposeDocumentAsync();
        }
    });

    [Fact]
    public Task EditingTheMagic_KeepsThePreviousResultUntilTheParseEnds() => HeadlessTestApp.RunAsync(async () =>
    {
        var gate = new GateNative();
        var vm = Create(Registry(gate, GateYaml, ZjGateYaml), TimeSpan.Zero);
        try
        {
            gate.Release.Set();
            await vm.OpenFileAsync(Write("a.bin", "ZI\u0005"u8.ToArray()));
            await vm.StructureUpdate;
            Assert.Equal("zi", vm.StatusBarFileTypeText);
            Assert.Equal("magic,wait,len", Names(vm));
            var colors = vm.StructureColors;
            var document = vm.Document!;

            gate.Release.Reset();
            gate.Entered.Reset();
            document.ExecuteCommand(new WriteByteCommand(document, 1, (byte)'J', cursorPositionBefore: 1, cursorPositionAfter: 1));
            await WaitUntil(() => gate.Entered.IsSet);

            Assert.Equal("zi", vm.StatusBarFileTypeText);
            Assert.Same(colors, vm.StructureColors);
            Assert.Equal("magic,wait,len", Names(vm));

            gate.Release.Set();
            await vm.StructureUpdate;

            Assert.Equal("zj", vm.StatusBarFileTypeText);
            Assert.NotSame(colors, vm.StructureColors);
            Assert.Equal("magic,wait,other", Names(vm));
        }
        finally
        {
            gate.Release.Set();
            await vm.DisposeDocumentAsync();
        }
    });

    [Fact]
    public Task SlowParse_ShowsTheBusyIndicatorUntilItEnds() => HeadlessTestApp.RunAsync(async () =>
    {
        var gate = new GateNative();
        var vm = ViewModelTestFactory.CreateViewModel();
        vm.KsyFormats = Registry(gate, GateYaml);
        vm.StructureBusyDelay = TimeSpan.Zero;
        await vm.OpenFileAsync(Write("a.bin", "ZI\u0005"u8.ToArray()));
        try
        {
            await WaitUntil(() => vm.IsStructureParsing);

            gate.Release.Set();
            await vm.StructureUpdate;

            Assert.False(vm.IsStructureParsing);
        }
        finally
        {
            gate.Release.Set();
            await vm.DisposeDocumentAsync();
        }
    });

    [Fact]
    public Task FastParse_NeverShowsTheBusyIndicator() => HeadlessTestApp.RunAsync(async () =>
    {
        var gate = new GateNative();
        gate.Release.Set();
        var vm = Create(Registry(gate, GateYaml), TimeSpan.Zero);
        var shown = false;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.IsStructureParsing) && vm.IsStructureParsing) shown = true;
        };
        await vm.OpenFileAsync(Write("a.bin", "ZI\u0005"u8.ToArray()));
        try
        {
            await vm.StructureUpdate;
            vm.OnByteModified(2, 9, cursorPositionAfter: 2);
            await vm.StructureUpdate;

            Assert.False(shown);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    });

    internal sealed class StubDialogService : IDialogService
    {
        public string? SavePath { get; set; }
        public int ErrorCount { get; private set; }
        public Task<string?> PickOpenFileAsync(string title) => Task.FromResult<string?>(null);
        public Task<string?> PickSaveFileAsync(string title, string? suggestedFileName) => Task.FromResult(SavePath);
        public Task<SaveChangesResult> ShowSaveChangesDialogAsync(string fileName) => Task.FromResult(SaveChangesResult.Discard);
        public Task ShowErrorAsync(string message, string detail) { ErrorCount++; return Task.CompletedTask; }
        public Task ShowSettingsAsync() => Task.CompletedTask;
        public Task ShowAboutAsync() => Task.CompletedTask;
    }

    private const string ItemsYaml = """
        meta:
          id: zi
          encoding: ASCII
        seq:
          - id: magic
            contents: ZI
          - id: items
            type: item
            repeat: until
            repeat-until: 1 / _.n == 0
        types:
          item:
            -webide-representation: '{tag}'
            seq:
              - id: tag
                type: str
                size: 1
              - id: n
                type: u1
        """;

    private static StructureTreeItem Item(MainWindowViewModel vm, string key) =>
        vm.StructureTreeItems.Single(i => i.Key == key);

    [Fact]
    public Task Reparse_KeepsOnlyTheExpandedElementAmongTheSameHeadings() => HeadlessTestApp.RunAsync(async () =>
    {
        var vm = Create(Registry(null, ItemsYaml), TimeSpan.Zero);
        await vm.OpenFileAsync(Write("a.bin", "ZIa\u0001a\u0001a\u0002"u8.ToArray()));
        await vm.StructureUpdate;
        try
        {
            vm.CollapseStructureTreeCommand.Execute(null);
            vm.ToggleExpandCommand.Execute(Item(vm, "/items/items[1]"));
            Assert.Equal("magic,a,a,tag,n,a", Names(vm));

            vm.OnByteModified(7, 9, cursorPositionAfter: 7);
            await vm.StructureUpdate;

            Assert.Equal("magic,a,a,tag,n,a", Names(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    });

    [Fact]
    public Task Reparse_OpensTheListWhenItCanNoLongerBeOmitted() => HeadlessTestApp.RunAsync(async () =>
    {
        var vm = Create(Registry(null, ItemsYaml), TimeSpan.Zero);
        await vm.OpenFileAsync(Write("a.bin", "ZIa\u0001b\u0002"u8.ToArray()));
        await vm.StructureUpdate;
        try
        {
            vm.CollapseStructureTreeCommand.Execute(null);
            vm.ToggleExpandCommand.Execute(Item(vm, "/items/items[1]"));

            vm.OnByteModified(5, 0, cursorPositionAfter: 5);
            await vm.StructureUpdate;

            Assert.Equal("magic,items,a,b,tag,n,未解析", Names(vm));

            vm.OnByteModified(5, 2, cursorPositionAfter: 5);
            await vm.StructureUpdate;

            Assert.Equal("magic,a,b,tag,n", Names(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    });

    [Fact]
    public Task Reparse_KeepsNodesCollapsedByTheUser() => HeadlessTestApp.RunAsync(async () =>
    {
        var vm = Create(Registry(null, NestedYaml), TimeSpan.Zero);
        await vm.OpenFileAsync(Write("a.bin", "ZI\u0005"u8.ToArray()));
        await vm.StructureUpdate;
        try
        {
            vm.CollapseStructureTreeCommand.Execute(null);

            vm.OnByteModified(2, 9, cursorPositionAfter: 2);
            await vm.StructureUpdate;

            Assert.Equal("magic,hdr", Names(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    });

    [Fact]
    public Task RestoringTheSignature_RestoresTheExpansion() => HeadlessTestApp.RunAsync(async () =>
    {
        var vm = Create(Registry(null, ItemsYaml), TimeSpan.Zero);
        await vm.OpenFileAsync(Write("a.bin", "ZIa\u0001b\u0002"u8.ToArray()));
        await vm.StructureUpdate;
        try
        {
            vm.ToggleExpandCommand.Execute(Item(vm, "/items/items[0]"));
            Assert.Equal("magic,a,b,tag,n", Names(vm));

            vm.OnByteModified(0, 0, cursorPositionAfter: 0);
            await vm.StructureUpdate;
            Assert.Empty(vm.StructureTreeItems);

            vm.OnByteModified(0, (byte)'Z', cursorPositionAfter: 0);
            await vm.StructureUpdate;
            Assert.Equal("magic,a,b,tag,n", Names(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    });

    [Fact]
    public Task EditingBeforeTheFirstTree_StillUsesTheInitialExpansion() => HeadlessTestApp.RunAsync(async () =>
    {
        const string yaml = """
            meta:
              id: zi
              ks-opaque-types: true
            seq:
              - id: magic
                contents: ZI
              - id: wait
                type: gate
              - id: hdr
                type: hdr
            types:
              hdr:
                seq:
                  - id: len
                    type: u1
            """;
        var gate = new GateNative();
        var vm = Create(Registry(gate, yaml), TimeSpan.Zero);
        await vm.OpenFileAsync(Write("a.bin", "ZI\u0005"u8.ToArray()));
        try
        {
            await WaitUntil(() => gate.Entered.IsSet);

            vm.OnByteModified(2, 9, cursorPositionAfter: 2);
            gate.Release.Set();
            await vm.StructureUpdate;

            Assert.Equal("magic,wait,hdr,len", Names(vm));
        }
        finally
        {
            gate.Release.Set();
            await vm.DisposeDocumentAsync();
        }
    });
}
