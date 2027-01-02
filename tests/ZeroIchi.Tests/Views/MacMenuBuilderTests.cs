using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using System.Globalization;
using System.Reflection;
using System.Windows.Input;
using ZeroIchi.Localization;
using ZeroIchi.Models;
using ZeroIchi.Models.Text;
using ZeroIchi.ViewModels;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MacMenuBuilderTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo Japanese = CultureInfo.GetCultureInfo("ja");

    private static (MainWindow Window, MainWindowViewModel Vm, InMemoryRecentFilesStore Store) Create(
        params string[] recentFiles)
    {
        var store = new InMemoryRecentFilesStore { Files = recentFiles };
        var vm = CreateViewModel(recentFiles: new RecentFiles(store));
        return (new MainWindow(isMacOS: true) { DataContext = vm }, vm, store);
    }

    private static IEnumerable<NativeMenuItem> ItemsOf(NativeMenu menu) =>
        menu.Items.OfType<NativeMenuItem>().Where(item => item is not NativeMenuItemSeparator);

    private static IEnumerable<NativeMenuItem> Flatten(NativeMenu menu) =>
        ItemsOf(menu).SelectMany(item => item.Menu is { } submenu ? Flatten(submenu).Prepend(item) : [item]);

    private static NativeMenu AppMenu(MainWindowViewModel vm)
    {
        var menu = new NativeMenu();
        MacMenuBuilder.AddAppMenuItems(menu, vm);
        return menu;
    }

    private static IEnumerable<NativeMenuItem> AllItems(MainWindow window, MainWindowViewModel vm) =>
        Flatten(AppMenu(vm)).Concat(Flatten(MacMenuBuilder.BuildWindowMenu(window, vm)));

    private static bool IsApplicationCommand(ICommand? command) =>
        command == MacApplication.HideCommand || command == MacApplication.HideOthersCommand
        || command == MacApplication.ShowAllCommand || command == MacApplication.QuitCommand;

    private static List<string?> TopLevelHeaders(NativeMenu menu) => ItemsOf(menu).Select(item => item.Header).ToList();

    private static List<NativeMenuItem> RecentFileEntries(NativeMenu menu, MainWindowViewModel vm) =>
        Flatten(menu).Where(item => item.Command == vm.OpenRecentFileCommand).ToList();

    private static NativeMenu FileMenu(NativeMenu windowMenu) =>
        ItemsOf(windowMenu).First().Menu!;

    // The platform raises Opening through an interface whose members are not public.
    private static void RaiseOpening(NativeMenu menu) =>
        typeof(INativeMenuExporterEventsImplBridge)
            .GetMethod("RaiseOpening", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
            .Invoke(menu, null);

    [Fact]
    public Task WindowMenu_HasFileEditViewWindow() => HeadlessTestApp.RunAsync(() =>
    {
        var (window, vm, _) = Create();

        var menu = MacMenuBuilder.BuildWindowMenu(window, vm);

        Assert.Equal(["ファイル", "編集", "表示", "ウインドウ"], TopLevelHeaders(menu));
        return Task.CompletedTask;
    });

    [Fact]
    public Task AppMenu_HasAboutSettingsAndTheStandardItems() => HeadlessTestApp.RunAsync(() =>
    {
        var (_, vm, _) = Create();

        var menu = AppMenu(vm);

        Assert.Equal(
            ["ZeroIchi について", "-", "設定…", "-", "ZeroIchi を隠す", "ほかを隠す", "すべてを表示", "-", "ZeroIchi を終了"],
            menu.Items.Select(item => item is NativeMenuItemSeparator ? "-" : ((NativeMenuItem)item).Header));
        Assert.Equal(
            [vm.ShowAboutCommand, vm.ShowSettingsCommand, MacApplication.HideCommand,
                MacApplication.HideOthersCommand, MacApplication.ShowAllCommand, MacApplication.QuitCommand],
            ItemsOf(menu).Select(item => item.Command));
        Assert.Equal(
            [null, ShortcutMap.Primary(ShellCommand.ShowSettings, isMacOS: true), new KeyGesture(Key.H, KeyModifiers.Meta),
                new KeyGesture(Key.H, KeyModifiers.Meta | KeyModifiers.Alt), null, new KeyGesture(Key.Q, KeyModifiers.Meta)],
            ItemsOf(menu).Select(item => item.Gesture));
        return Task.CompletedTask;
    });

    [Fact]
    public Task LocalizedHeaders_HaveNoAccessKeyMarkers() => HeadlessTestApp.RunAsync(() =>
    {
        var (window, vm, _) = Create("/tmp/my_file.bin");
        try
        {
            foreach (var culture in (CultureInfo[])[Japanese, English])
            {
                Localizer.Instance.SetCulture(culture);

                var headers = AllItems(window, vm)
                    .Where(item => item.Command != vm.OpenRecentFileCommand && item.Command != vm.SetTextEncodingCommand)
                    .Select(item => item.Header)
                    .ToList();

                Assert.NotEmpty(headers);
                Assert.All(headers, header =>
                {
                    Assert.False(string.IsNullOrEmpty(header));
                    Assert.DoesNotContain("_", header);
                    Assert.DoesNotContain("...", header);
                    Assert.DoesNotContain("(_", header);
                });
            }
        }
        finally
        {
            Localizer.Instance.SetCulture(Japanese);
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task Headers_FollowLanguageChange() => HeadlessTestApp.RunAsync(() =>
    {
        var (window, vm, _) = Create();
        var windowMenu = MacMenuBuilder.BuildWindowMenu(window, vm);
        var appMenu = AppMenu(vm);
        try
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            Localizer.Instance.SetCulture(English);

            Assert.Equal(["File", "Edit", "View", "Window"], TopLevelHeaders(windowMenu));
            Assert.Equal(
                ["About ZeroIchi", "Settings…", "Hide ZeroIchi", "Hide Others", "Show All", "Quit ZeroIchi"],
                TopLevelHeaders(appMenu));
        }
        finally
        {
            Localizer.Instance.SetCulture(Japanese);
        }

        Assert.Equal(["ファイル", "編集", "表示", "ウインドウ"], TopLevelHeaders(windowMenu));
        Assert.Equal(
            ["ZeroIchi について", "設定…", "ZeroIchi を隠す", "ほかを隠す", "すべてを表示", "ZeroIchi を終了"],
            TopLevelHeaders(appMenu));
        return Task.CompletedTask;
    });

    // The macOS menu bar keeps showing the title a submenu had when it was first exported
    [Fact]
    public Task LanguageChange_ReplacesMenuBarItemsKeepingTheirEntries() => HeadlessTestApp.RunAsync(() =>
    {
        var (window, vm, store) = Create("/tmp/a.bin");
        var menu = MacMenuBuilder.BuildWindowMenu(window, vm);
        var japaneseItems = ItemsOf(menu).ToList();
        var entries = japaneseItems.Select(item => item.Menu!.Items.ToList()).ToList();
        List<NativeMenuItem> englishItems;
        List<string?> englishHeaders;
        try
        {
            Localizer.Instance.SetCulture(English);

            englishItems = ItemsOf(menu).ToList();
            englishHeaders = TopLevelHeaders(menu);
        }
        finally
        {
            Localizer.Instance.SetCulture(Japanese);
        }

        var items = ItemsOf(menu).ToList();
        Assert.All(japaneseItems.Zip(englishItems, items), triple =>
        {
            Assert.NotSame(triple.First, triple.Second);
            Assert.NotSame(triple.First.Menu, triple.Second.Menu);
            Assert.NotSame(triple.Second, triple.Third);
            Assert.NotSame(triple.Second.Menu, triple.Third.Menu);
        });
        Assert.Equal(entries, items.Select(item => item.Menu!.Items.ToList()));
        Assert.Equal(["File", "Edit", "View", "Window"], englishHeaders);
        Assert.Equal(["ファイル", "編集", "表示", "ウインドウ"], items.Select(item => item.Header));

        store.Files = ["/tmp/other.bin"];
        RaiseOpening(FileMenu(menu));
        Assert.Equal(["/tmp/other.bin"], RecentFileEntries(menu, vm).Select(entry => entry.CommandParameter));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ReplacedMenuBarItems_ReleaseTheirHeaderBinding() => HeadlessTestApp.RunAsync(() =>
    {
        var (window, vm, _) = Create();
        var menu = MacMenuBuilder.BuildWindowMenu(window, vm);
        var replaced = new List<NativeMenuItem>();
        try
        {
            foreach (var culture in (CultureInfo[])[English, Japanese, English])
            {
                replaced.AddRange(ItemsOf(menu));
                Localizer.Instance.SetCulture(culture);
            }
        }
        finally
        {
            Localizer.Instance.SetCulture(Japanese);
        }

        Assert.Equal(12, replaced.Count);
        Assert.All(replaced, item => Assert.Null(item.Header));
        return Task.CompletedTask;
    });


    [Fact]
    public Task Gestures_MatchShortcutMap() => HeadlessTestApp.RunAsync(() =>
    {
        var (window, vm, _) = Create("/tmp/a.bin");
        var shellCommands = Enum.GetValues<ShellCommand>()
            .ToDictionary(command => window.ResolveCommand(command), command => command);

        var items = AllItems(window, vm).Where(item => !IsApplicationCommand(item.Command)).ToList();

        Assert.Contains(items, item => item.Gesture is not null);
        Assert.All(items, item =>
        {
            var expected = item.Command is { } command && shellCommands.TryGetValue(command, out var shellCommand)
                ? ShortcutMap.Primary(shellCommand, isMacOS: true)
                : null;
            Assert.Equal(expected, item.Gesture);
        });
        return Task.CompletedTask;
    });

    [Fact]
    public Task RecentFiles_ShowUnderscoresLiterally() => HeadlessTestApp.RunAsync(() =>
    {
        var (window, vm, _) = Create("/tmp/my_file.bin");

        var entry = Assert.Single(RecentFileEntries(MacMenuBuilder.BuildWindowMenu(window, vm), vm));

        Assert.Equal("/tmp/my_file.bin", entry.Header);
        Assert.DoesNotContain("__", entry.Header);
        Assert.DoesNotContain("_1", entry.Header);
        Assert.Equal("/tmp/my_file.bin", entry.CommandParameter);
        Assert.Equal("/tmp/my_file.bin", entry.ToolTip);
        return Task.CompletedTask;
    });

    [Fact]
    public Task RecentFiles_ShortenLongPaths() => HeadlessTestApp.RunAsync(() =>
    {
        const string path = "/Users/takumi/Library/Application Support/ZeroIchi/some/deep/folder/sample.png";
        var (window, vm, _) = Create(path);

        var entry = Assert.Single(RecentFileEntries(MacMenuBuilder.BuildWindowMenu(window, vm), vm));

        Assert.Equal(PathAbbreviation.Shorten(path, 50), entry.Header);
        Assert.NotEqual(path, entry.Header);
        Assert.Equal(path, entry.ToolTip);
        return Task.CompletedTask;
    });

    [Fact]
    public Task RecentFiles_FollowTheList() => HeadlessTestApp.RunAsync(() =>
    {
        var (window, vm, _) = Create("/tmp/a.bin", "/tmp/b.bin");
        var menu = MacMenuBuilder.BuildWindowMenu(window, vm);
        var recentMenuItem = FileMenu(menu).Items.OfType<NativeMenuItem>().Single(item => item.Menu is not null);
        Assert.Equal("最近使ったファイル", recentMenuItem.Header);
        Assert.Equal(2, RecentFileEntries(menu, vm).Count);
        Assert.True(recentMenuItem.IsEnabled);

        vm.ClearRecentFilesCommand.Execute(null);

        Assert.Empty(RecentFileEntries(menu, vm));
        Assert.False(recentMenuItem.IsEnabled);
        Assert.Equal(
            [typeof(NativeMenuItemSeparator), typeof(NativeMenuItem)],
            recentMenuItem.Menu!.Items.Select(item => item.GetType()));
        Assert.Same(vm.ClearRecentFilesCommand, ((NativeMenuItem)recentMenuItem.Menu.Items[^1]).Command);
        return Task.CompletedTask;
    });

    [Fact]
    public Task OpeningTheFileMenu_ReloadsRecentFiles() => HeadlessTestApp.RunAsync(() =>
    {
        var (window, vm, store) = Create("/tmp/a.bin");
        var menu = MacMenuBuilder.BuildWindowMenu(window, vm);
        store.Files = ["/tmp/other.bin", "/tmp/a.bin"];

        RaiseOpening(FileMenu(menu));

        Assert.Equal(["/tmp/other.bin", "/tmp/a.bin"], RecentFileEntries(menu, vm).Select(entry => entry.CommandParameter));
        return Task.CompletedTask;
    });

    [Fact]
    public Task CheckItems_FollowTheViewModel() => HeadlessTestApp.RunAsync(() =>
    {
        var (window, vm, _) = Create();
        var items = Flatten(MacMenuBuilder.BuildWindowMenu(window, vm)).ToList();
        NativeMenuItem ItemFor(ShellCommand command) => items.Single(item => item.Command == window.ResolveCommand(command));
        var insertMode = ItemFor(ShellCommand.ToggleInsertMode);
        var structureTree = ItemFor(ShellCommand.ToggleStructureTree);
        var inspector = ItemFor(ShellCommand.ToggleInspector);

        Assert.All((NativeMenuItem[])[insertMode, structureTree, inspector],
            item => Assert.Equal(MenuItemToggleType.CheckBox, item.ToggleType));
        Assert.False(insertMode.IsChecked);
        Assert.True(structureTree.IsChecked);
        Assert.True(inspector.IsChecked);

        vm.IsInsertMode = true;
        vm.IsStructureTreeVisible = false;
        vm.IsInspectorVisible = false;

        Assert.True(insertMode.IsChecked);
        Assert.False(structureTree.IsChecked);
        Assert.False(inspector.IsChecked);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ViewMenu_HasTextEncodingRadioItems() => HeadlessTestApp.RunAsync(() =>
    {
        var (window, vm, _) = Create();
        var view = ItemsOf(MacMenuBuilder.BuildWindowMenu(window, vm)).Single(item => item.Header == "表示").Menu!;
        var menu = ItemsOf(view).Single(item => item.Header == "文字コード").Menu!;
        var items = ItemsOf(menu).SkipLast(1).ToList();

        Assert.Equal(["ASCII", "UTF-8", "Shift_JIS", "UTF-16 LE", "UTF-16 BE"], items.Select(item => item.Header));
        Assert.All(items, item => Assert.Equal(MenuItemToggleType.Radio, item.ToggleType));
        Assert.Equal([true, false, false, false, false], items.Select(item => item.IsChecked));

        foreach (var encoding in Enum.GetValues<TextColumnEncoding>().Reverse())
        {
            var item = items[(int)encoding];
            item.Command!.Execute(item.CommandParameter);

            Assert.Equal(encoding, vm.TextEncoding);
            Assert.Equal([item], items.Where(i => i.IsChecked));
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task Utf16ShiftItem_FollowsTheViewModel() => HeadlessTestApp.RunAsync(async () =>
    {
        var (window, vm, _) = Create();
        var view = ItemsOf(MacMenuBuilder.BuildWindowMenu(window, vm)).Single(item => item.Header == "表示").Menu!;
        var item = ItemsOf(ItemsOf(view).Single(item => item.Header == "文字コード").Menu!).Last();
        Assert.Equal("UTF-16 を奇数アドレスから読み取る", item.Header);
        Assert.Equal(MenuItemToggleType.CheckBox, item.ToggleType);
        Assert.False(item.IsEnabled);

        await vm.SetTextEncodingCommand.ExecuteAsync(TextColumnEncoding.Utf16Be);
        Assert.True(item.IsEnabled);
        Assert.False(item.IsChecked);

        item.Command!.Execute(item.CommandParameter);

        Assert.True(item.IsChecked);
    });

    [Fact]
    public Task ViewMenu_HasFontSizeItems() => HeadlessTestApp.RunAsync(() =>
    {
        var (window, vm, _) = Create();
        var view = ItemsOf(MacMenuBuilder.BuildWindowMenu(window, vm)).Single(item => item.Header == "表示").Menu!;
        var items = ItemsOf(ItemsOf(view).Single(item => item.Header == "フォントサイズ").Menu!).ToList();

        Assert.Equal(["拡大", "縮小", "リセット"], items.Select(item => item.Header));
        Assert.Equal(
            [new KeyGesture(Key.Add, KeyModifiers.Meta), new KeyGesture(Key.OemMinus, KeyModifiers.Meta),
                new KeyGesture(Key.D0, KeyModifiers.Meta)],
            items.Select(item => item.Gesture));

        window.HexView.FontSize = 20;
        items[0].Command!.Execute(null);
        Assert.Equal(21, window.HexView.FontSize);
        items[1].Command!.Execute(null);
        Assert.Equal(20, window.HexView.FontSize);
        items[2].Command!.Execute(null);
        Assert.Equal(13, window.HexView.FontSize);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ViewMenu_HasBytesPerLineRadioItemsAboveTextEncoding() => HeadlessTestApp.RunAsync(() =>
    {
        var (window, vm, _) = Create();
        var view = ItemsOf(MacMenuBuilder.BuildWindowMenu(window, vm)).Single(item => item.Header == "表示").Menu!;
        var submenus = ItemsOf(view).Where(item => item.Menu is not null).ToList();
        Assert.Equal(["フォントサイズ", "1 行のバイト数", "文字コード"], submenus.Select(item => item.Header));
        var items = ItemsOf(submenus[1].Menu!).ToList();

        Assert.Equal(["8", "16", "32"], items.Select(item => item.Header));
        Assert.All(items, item => Assert.Equal(MenuItemToggleType.Radio, item.ToggleType));
        Assert.Equal([false, true, false], items.Select(item => item.IsChecked));

        items[2].Command!.Execute(items[2].CommandParameter);

        Assert.Equal(32, vm.BytesPerLine);
        Assert.Equal([false, false, true], items.Select(item => item.IsChecked));
        return Task.CompletedTask;
    });

    [Fact]
    public Task CommandsMatchWindowsMenu_ExceptDocumentedDifferences() => HeadlessTestApp.RunAsync(() =>
    {
        var vm = CreateViewModel(recentFiles: new RecentFiles(new InMemoryRecentFilesStore { Files = ["/tmp/a.bin"] }));
        var windows = new MainWindow(isMacOS: false) { DataContext = vm };
        var macOS = new MainWindow(isMacOS: true) { DataContext = vm };

        static ICommand Unwrap(ICommand command) =>
            command is EditCommandRouter router ? router.DocumentCommand! : command;

        var names = new Dictionary<ICommand, string>
        {
            [vm.ExitCommand] = "Exit",
            [vm.ShowAboutCommand] = "ShowAbout",
            [vm.ClearRecentFilesCommand] = "ClearRecentFiles",
            [vm.OpenRecentFileCommand] = "OpenRecentFile",
            [MacApplication.HideCommand] = "Hide",
            [MacApplication.HideOthersCommand] = "HideOthers",
            [MacApplication.ShowAllCommand] = "ShowAll",
            [MacApplication.QuitCommand] = "Quit",
        };
        foreach (var command in Enum.GetValues<ShellCommand>())
        {
            names[Unwrap(macOS.ResolveCommand(command))] = command.ToString();
            names[windows.ResolveCommand(command)] = command.ToString();
        }
        string NameOf(ICommand command) => names.GetValueOrDefault(command, command.GetType().FullName!);

        var windowsNames = windows.GetLogicalDescendants().OfType<MenuItem>()
            .Select(item => item.Command).OfType<ICommand>()
            .Select(NameOf).ToHashSet();
        var macNames = AllItems(macOS, vm)
            .Select(item => item.Command).OfType<ICommand>()
            .Select(command => NameOf(Unwrap(command))).ToHashSet();

        Assert.Equal(
            new HashSet<string>
            {
                "CloseWindow", "FindNext", "FindPrevious", "Minimize", "Zoom", "Hide", "HideOthers", "ShowAll", "Quit",
            },
            macNames.Except(windowsNames).ToHashSet());
        Assert.Equal(new HashSet<string> { "Exit" }, windowsNames.Except(macNames).ToHashSet());
        Assert.Contains("OpenRecentFile", macNames);
        return Task.CompletedTask;
    });
}
