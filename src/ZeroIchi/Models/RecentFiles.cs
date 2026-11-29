using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ZeroIchi.Services;

namespace ZeroIchi.Models;

public sealed class RecentFiles
{
    public const int MaxCount = 10;

    private static readonly StringComparer PathComparer =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private readonly IRecentFilesStore _store;

    public RecentFiles(IRecentFilesStore store)
    {
        _store = store;
        Items = store.Load();
    }

    public IReadOnlyList<string> Items { get; private set; }

    public void Reload() => Items = _store.Load();

    public void Add(string path) =>
        Update(files => [path, .. files.Where(file => !PathComparer.Equals(file, path)).Take(MaxCount - 1)]);

    public void Remove(string path) =>
        Update(files => [.. files.Where(file => !PathComparer.Equals(file, path))]);

    public void Clear() => Update(_ => []);

    private void Update(Func<IReadOnlyList<string>, string[]> change)
    {
        Items = change(_store.Load());
        try
        {
            _store.Save(Items);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
