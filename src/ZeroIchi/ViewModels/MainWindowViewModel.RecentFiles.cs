using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace ZeroIchi.ViewModels;

public partial class MainWindowViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRecentFiles))]
    public partial IReadOnlyList<string> RecentFilePaths { get; private set; }

    public bool HasRecentFiles => RecentFilePaths.Count > 0;

    public void RefreshRecentFiles()
    {
        _recentFiles.Reload();
        RecentFilePaths = _recentFiles.Items;
    }

    [RelayCommand(CanExecute = nameof(IsNotSaving))]
    private async Task OpenRecentFileAsync(string path)
    {
        await OpenFileAsync(path);
        if (!File.Exists(path))
        {
            _recentFiles.Remove(path);
            RecentFilePaths = _recentFiles.Items;
        }
    }

    [RelayCommand]
    private void ClearRecentFiles()
    {
        _recentFiles.Clear();
        RecentFilePaths = _recentFiles.Items;
    }

    private void AddRecentFile(string path)
    {
        _recentFiles.Add(path);
        RecentFilePaths = _recentFiles.Items;
    }
}
