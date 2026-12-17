using ZeroIchi.Models.FileStructure.Ksy.Model;
using ZeroIchi.Models.FileTypes;

namespace ZeroIchi.Models.FileStructure.Ksy;

public sealed record KsyFormatMatch(DetectedFileType FileType, KsyFormat? Format);
