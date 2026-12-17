using System.Threading;
using ZeroIchi.Models.Buffers;
using ZeroIchi.Models.FileStructure.Ksy;
using ZeroIchi.Models.FileStructure.Ksy.Runtime;
using ZeroIchi.Models.FileTypes;

namespace ZeroIchi.Models.FileStructure;

public sealed record DocumentAnalysis(DetectedFileType FileType, StructureAnalysis? Structure)
{
    public static DocumentAnalysis? Analyze(
        KsyFormatRegistry formats, ByteBuffer buffer, CancellationToken cancellationToken)
    {
        if (formats.Match(buffer) is not { } match) return null;
        if (match.Format is not { } format) return new DocumentAnalysis(match.FileType, null);

        var root = KsyInterpreter.Parse(format, buffer, cancellationToken: cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var colors = StructureColorMap.Build(root);
        cancellationToken.ThrowIfCancellationRequested();
        return new DocumentAnalysis(match.FileType, new StructureAnalysis(root, colors));
    }
}
