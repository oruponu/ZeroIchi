using ZeroIchi.Models.Buffers;
using ZeroIchi.Models.FileStructure;
using ZeroIchi.Models.FileStructure.Ksy;
using ZeroIchi.Models.FileTypes;
using ZeroIchi.Tests.Ksy.Model;

namespace ZeroIchi.Tests.FileStructure;

public sealed class DocumentAnalysisTests
{
    private const string Yaml = """
        meta:
          id: zi
        seq:
          - id: magic
            contents: ZI
          - id: len
            type: u1
        """;

    private static KsyFormatRegistry Registry() => KsyTestRegistry.Create(KsyTestLoader.Load(Yaml));

    private static FileTypeDetector ZiDetector(string mimeType, string extension) =>
        new([new MimeTypeEntry(mimeType, null, [extension],
            [new MimeMagic(50, new MagicMatch(MagicMatchKind.Bytes, 0, 0, "ZI"u8.ToArray(), [0xFF, 0xFF], null, 0, []))])]);

    [Fact]
    public void Analyze_MatchingFormat_ReturnsTheFileTypeTreeAndColors()
    {
        var analysis = DocumentAnalysis.Analyze(Registry(), new ArrayByteBuffer("ZI\u0005"u8.ToArray()), CancellationToken.None);

        Assert.NotNull(analysis);
        Assert.Equal("x-test/0", analysis.FileType.MimeType);
        Assert.Equal("zi", analysis.FileType.Extension);
        Assert.NotNull(analysis.Structure);
        Assert.Equal("magic,len", string.Join(",", analysis.Structure.Root.Children.Select(c => c.Name)));
        Assert.NotNull(analysis.Structure.Colors);
    }

    [Fact]
    public void Analyze_DetectedTypeWithoutFormat_ReturnsOnlyTheFileType()
    {
        var detector = ZiDetector("x-test/bare", "bare");
        var registry = new KsyFormatRegistry(() => detector);

        var analysis = DocumentAnalysis.Analyze(registry, new ArrayByteBuffer("ZI\u0005"u8.ToArray()), CancellationToken.None);

        Assert.NotNull(analysis);
        Assert.Equal("bare", analysis.FileType.Extension);
        Assert.Null(analysis.Structure);
    }

    [Fact]
    public void Analyze_UndetectedType_ReturnsNull()
    {
        Assert.Null(DocumentAnalysis.Analyze(Registry(), new ArrayByteBuffer([1, 2, 3]), CancellationToken.None));
    }

    [Fact]
    public void Analyze_Cancelled_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            DocumentAnalysis.Analyze(Registry(), new ArrayByteBuffer("ZI\u0005"u8.ToArray()), cts.Token));
    }

    [Fact]
    public void Analyze_DetectsTheFileTypeOnce()
    {
        var detector = ZiDetector("x-test/0", "zi");
        var calls = 0;
        var registry = new KsyFormatRegistry(() =>
        {
            calls++;
            return detector;
        });
        registry.Register(KsyTestLoader.Load(Yaml), "x-test/0");

        var analysis = DocumentAnalysis.Analyze(registry, new ArrayByteBuffer("ZI\u0005"u8.ToArray()), CancellationToken.None);

        Assert.Equal(1, calls);
        Assert.NotNull(analysis?.Structure);
    }
}
