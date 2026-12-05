using System.Collections.Generic;

namespace ZeroIchi.Models.FileStructure;

public sealed class FileStructureNodeInfo
{
    public required string Name { get; init; }
    public string? FieldId { get; init; }
    public required long Offset { get; init; }
    public required long Length { get; init; }
    public string Description { get; init; } = "";
    public ValueKind ValueKind { get; init; }
    public IReadOnlyList<FileStructureNodeInfo> Children { get; init; } = [];
    public bool HasRange { get; init; } = true;
    public FileStructureError? Error { get; init; }
    public bool IsIncomplete { get; init; }
    public bool IsUnparsed { get; init; }
}
