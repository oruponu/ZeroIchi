using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ZeroIchi.Models;
using ZeroIchi.Services;

namespace ZeroIchi.Infrastructure;

public sealed class JsonWindowPlacementStore(string path) : IWindowPlacementStore
{
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZeroIchi", "window-state.json");

    public WindowPlacement? Load()
    {
        try
        {
            var json = File.ReadAllText(path);
            var placement = JsonSerializer.Deserialize(json, WindowPlacementJsonContext.Default.WindowPlacement);
            return placement is { Width: > 0, Height: > 0 } ? placement : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return null;
        }
    }

    public void Save(WindowPlacement placement) =>
        AtomicFile.WriteAllText(path, JsonSerializer.Serialize(placement, WindowPlacementJsonContext.Default.WindowPlacement));
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(WindowPlacement))]
internal sealed partial class WindowPlacementJsonContext : JsonSerializerContext;
