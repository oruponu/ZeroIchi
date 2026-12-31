using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;
using ZeroIchi.Controls;
using ZeroIchi.ViewModels;
using ZeroIchi.Views;
using static ZeroIchi.Tests.HeadlessTestApp;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Controls;

public abstract class HexViewScrollTest : IDisposable
{
    protected const int FileLength = 0x10000;

    static HexViewScrollTest() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    protected HexViewScrollTest() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        Directory.Delete(_tempDir, recursive: true);
        GC.SuppressFinalize(this);
    }

    protected sealed class Editor(MainWindowViewModel vm, MainWindow window)
    {
        private readonly ILogicalScrollable _scrollable = window.HexView;

        public long Cursor
        {
            get => vm.CursorPosition;
            set
            {
                vm.CursorPosition = value;
                RunLayout();
            }
        }

        public Vector Offset
        {
            get => _scrollable.Offset;
            set
            {
                _scrollable.Offset = value;
                RunLayout();
            }
        }

        public double FontSize
        {
            get => View.FontSize;
            set
            {
                View.FontSize = value;
                RunLayout();
            }
        }

        public MainWindow Window => window;
        public HexViewControl View => window.HexView;
        public Size Extent => _scrollable.Extent;
        public Size Viewport => _scrollable.Viewport;
        public double RowHeight => _scrollable.ScrollSize.Height;
        public double CharWidth => _scrollable.ScrollSize.Width / 4;
        public double DataTop => Extent.Height - (FileLength / View.BytesPerLine + 1) * RowHeight;
        public double MaxOffsetX => Math.Max(0, Extent.Width - Viewport.Width);
        public double MaxOffsetY => Extent.Height - Viewport.Height;

        public void Switch(int bytesPerLine)
        {
            View.BytesPerLine = bytesPerLine;
            RunLayout();
        }
    }

    private static IResourceProvider LoadAppResource(string name) =>
        new ResourceInclude((Uri?)null) { Source = new Uri($"avares://ZeroIchi/Views/{name}.axaml") };

    protected Task RunAsync(int bytesPerLine, Action<Editor> test, double width = 1400, bool isMacOS = false) =>
        HeadlessTestApp.RunAsync(async () =>
        {
            var path = Path.Combine(_tempDir, "a.bin");
            File.WriteAllBytes(path, new byte[FileLength]);
            var vm = CreateViewModel();
            await vm.OpenFileAsync(path);
            // Without a theme, the ScrollViewer neither clamps the offset nor shows scroll bars
            var theme = new FluentTheme();
            Application.Current!.Styles.Add(theme);
            var resources = Application.Current.Resources.MergedDictionaries;
            var appResources = new[] { "Icons", "ScrollBarTheme" }.Select(LoadAppResource).ToList();
            appResources.ForEach(resources.Add);
            var window = new MainWindow(isMacOS) { DataContext = vm, Width = width, Height = 500 };
            window.Show();
            window.HexView.BytesPerLine = bytesPerLine;
            RunLayout();
            try
            {
                test(new Editor(vm, window));
            }
            finally
            {
                await vm.DisposeDocumentAsync();
                await CloseAsync(window);
                Application.Current!.Styles.Remove(theme);
                appResources.ForEach(resource => resources.Remove(resource));
            }
        });
}
