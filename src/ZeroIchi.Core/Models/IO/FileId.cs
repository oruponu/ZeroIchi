using System;

namespace ZeroIchi.Models.IO;

internal readonly record struct FileId(ulong Device, UInt128 Index);
