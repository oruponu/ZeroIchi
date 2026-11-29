using System.Collections.Generic;

namespace ZeroIchi.Services;

public interface IRecentFilesStore
{
    IReadOnlyList<string> Load();
    void Save(IReadOnlyList<string> files);
}
