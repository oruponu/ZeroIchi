using ZeroIchi.Models;
using ZeroIchi.Services;

namespace ZeroIchi.Tests;

internal sealed class InMemoryRecentFilesStore : IRecentFilesStore
{
    public IReadOnlyList<string> Files { get; set; } = [];
    public Exception? SaveException { get; set; }

    public IReadOnlyList<string> Load() => Files;

    public void Save(IReadOnlyList<string> files)
    {
        if (SaveException is not null) throw SaveException;
        Files = files;
    }
}

internal sealed class InMemoryWindowPlacementStore : IWindowPlacementStore
{
    public WindowPlacement? Placement { get; set; }
    public Exception? SaveException { get; set; }

    public WindowPlacement? Load() => Placement;

    public void Save(WindowPlacement placement)
    {
        if (SaveException is not null) throw SaveException;
        Placement = placement;
    }
}

internal sealed class StubDialogService : IDialogService
{
    public List<(string Message, string Detail)> Errors { get; } = [];

    public Task<string?> PickOpenFileAsync(string title) => Task.FromResult<string?>(null);
    public Task<string?> PickSaveFileAsync(string title, string? suggestedFileName) => Task.FromResult<string?>(null);
    public Task<SaveChangesResult> ShowSaveChangesDialogAsync(string fileName) => Task.FromResult(SaveChangesResult.Discard);

    public Task ShowErrorAsync(string message, string detail)
    {
        Errors.Add((message, detail));
        return Task.CompletedTask;
    }

    public Task ShowSettingsAsync() => Task.CompletedTask;
    public Task ShowAboutAsync() => Task.CompletedTask;
}

internal sealed class StubClipboardService : IClipboardService
{
    public string? Text { get; private set; }
    public Queue<Task> SetTextResults { get; } = new();

    public Task SetBytesAsync(byte[] bytes, string? text) => Task.CompletedTask;

    public async Task SetTextAsync(string text)
    {
        if (SetTextResults.TryDequeue(out var result)) await result;
        Text = text;
    }

    public Task<byte[]?> TryGetBytesAsync() => Task.FromResult<byte[]?>(null);
    public Task<string?> GetTextAsync() => Task.FromResult<string?>(null);
}

internal sealed class StubWindowService : IWindowService
{
    public void Close() { }
}

internal sealed class StubSettingsStore : ISettingsStore
{
    public AppSettings Loaded { get; init; } = AppSettings.Default;
    public AppSettings? Saved { get; private set; }
    public int SaveCount { get; private set; }
    public bool FailSave { get; set; }

    public AppSettings Load() => Loaded;

    public void Save(AppSettings settings)
    {
        SaveCount++;
        if (FailSave)
            throw new IOException("The settings file is locked.");
        Saved = settings;
    }
}
