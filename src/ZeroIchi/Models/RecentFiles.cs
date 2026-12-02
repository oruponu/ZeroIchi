using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ZeroIchi.Models.IO;
using ZeroIchi.Services;

namespace ZeroIchi.Models;

public sealed class RecentFiles
{
    public const int MaxCount = 10;

    private readonly IRecentFilesStore _store;

    public RecentFiles(IRecentFilesStore store)
    {
        _store = store;
        Items = store.Load();
    }

    public IReadOnlyList<string> Items { get; private set; }

    public void Reload() => Items = _store.Load();

    public void Add(string path) =>
        Update(files => [path, .. files.Where(file => !IsSameEntry(file, path)).Take(MaxCount - 1)]);

    public void Remove(string path) =>
        Update(files => [.. files.Where(file => !IsSameEntry(file, path))]);

    public void Clear() => Update(_ => []);

    internal static bool IsSameEntry(string a, string b)
    {
        if (OperatingSystem.IsWindows())
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        if (string.Equals(a, b, StringComparison.Ordinal))
            return true;

        try
        {
            return FileIdentity.Get(a) == FileIdentity.Get(b);
        }
        catch (Exception)
        {
            return false;
        }
    }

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
