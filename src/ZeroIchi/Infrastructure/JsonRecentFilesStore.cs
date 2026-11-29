using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using ZeroIchi.Services;

namespace ZeroIchi.Infrastructure;

public sealed class JsonRecentFilesStore(string path) : IRecentFilesStore
{
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZeroIchi", "recent-files.json");

    public IReadOnlyList<string> Load()
    {
        try
        {
            var json = File.ReadAllText(path);
            var data = JsonSerializer.Deserialize(json, RecentFilesJsonContext.Default.RecentFilesData);
            return data?.Files?.OfType<string>().Where(file => !string.IsNullOrWhiteSpace(file)).ToArray() ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return [];
        }
    }

    public void Save(IReadOnlyList<string> files) =>
        AtomicFile.WriteAllText(path, JsonSerializer.Serialize(new RecentFilesData([.. files]), RecentFilesJsonContext.Default.RecentFilesData));
}

internal sealed record RecentFilesData(string?[]? Files);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(RecentFilesData))]
internal sealed partial class RecentFilesJsonContext : JsonSerializerContext;
