using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using System;
using System.Linq;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using ZeroIchi.Localization;
using ZeroIchi.Models;
using ZeroIchi.Models.Text;
using ZeroIchi.ViewModels;

namespace ZeroIchi.Views;

internal static class MacMenuBuilder
{
    private const int RecentFileHeaderMaxPathLength = 50;

    private static readonly ConditionalWeakTable<NativeMenuItem, Action> Renewals = new();
    private static readonly ConditionalWeakTable<NativeMenuItem, IDisposable> HeaderBindings = new();

    public static void AddAppMenuItems(NativeMenu menu, MainWindowViewModel viewModel)
    {
        menu.Add(Item("MacAppAbout", viewModel.ShowAboutCommand));
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(Item("MenuFileSettings", viewModel.ShowSettingsCommand, Gesture(ShellCommand.ShowSettings)));
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(Item("MacAppHide", MacApplication.HideCommand, new KeyGesture(Key.H, KeyModifiers.Meta)));
        menu.Add(Item("MacAppHideOthers", MacApplication.HideOthersCommand, new KeyGesture(Key.H, KeyModifiers.Meta | KeyModifiers.Alt)));
        menu.Add(Item("MacAppShowAll", MacApplication.ShowAllCommand));
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(Item("MacAppQuit", MacApplication.QuitCommand, new KeyGesture(Key.Q, KeyModifiers.Meta)));
    }

    public static NativeMenu BuildWindowMenu(MainWindow window, MainWindowViewModel viewModel)
    {
        NativeMenuItem Command(string key, ShellCommand command) =>
            Item(key, window.ResolveCommand(command), Gesture(command));

        NativeMenuItem Check(string key, ShellCommand command, Expression<Func<MainWindowViewModel, bool>> isChecked) =>
            CheckBox(Command(key, command), isChecked);

        NativeMenuItem CheckBox(NativeMenuItem item, Expression<Func<MainWindowViewModel, bool>> isChecked)
        {
            item.ToggleType = MenuItemToggleType.CheckBox;
            item.Bind(NativeMenuItem.IsCheckedProperty,
                CompiledBinding.Create(isChecked, source: viewModel, mode: BindingMode.OneWay));
            return item;
        }

        // Encoding names and numbers are not translated, so the header is given as is
        NativeMenuItem RadioItem(string header, ICommand command, object parameter,
            Expression<Func<MainWindowViewModel, bool>> isChecked)
        {
            var item = new NativeMenuItem
            {
                Header = header,
                Command = command,
                CommandParameter = parameter,
                ToggleType = MenuItemToggleType.Radio,
            };
            item.Bind(NativeMenuItem.IsCheckedProperty,
                CompiledBinding.Create(isChecked, source: viewModel, mode: BindingMode.OneWay));
            return item;
        }

        return MenuBar(
            ("MenuFile", new NativeMenu
            {
                Command("MenuFileNew", ShellCommand.NewFile),
                Command("MenuFileOpen", ShellCommand.OpenFile),
                RecentFilesItem(viewModel),
                new NativeMenuItemSeparator(),
                Command("MacFileClose", ShellCommand.CloseWindow),
                Command("MenuFileSave", ShellCommand.SaveFile),
                Command("MenuFileSaveAs", ShellCommand.SaveAsFile),
            }, viewModel.RefreshRecentFiles),
            ("MenuEdit", new NativeMenu
            {
                Command("MenuEditUndo", ShellCommand.Undo),
                Command("MenuEditRedo", ShellCommand.Redo),
                new NativeMenuItemSeparator(),
                Command("MenuEditCut", ShellCommand.Cut),
                Command("MenuEditCopy", ShellCommand.Copy),
                Command("MenuEditPaste", ShellCommand.Paste),
                new NativeMenuItemSeparator(),
                Command("MenuEditSelectAll", ShellCommand.SelectAll),
                new NativeMenuItemSeparator(),
                Check("MenuEditInsertMode", ShellCommand.ToggleInsertMode, vm => vm.IsInsertMode),
                new NativeMenuItemSeparator(),
                Command("MenuEditFind", ShellCommand.OpenSearch),
                Command("MacEditFindNext", ShellCommand.FindNext),
                Command("MacEditFindPrevious", ShellCommand.FindPrevious),
                Command("MenuEditGoTo", ShellCommand.OpenGoToOffset),
            }, null),
            ("MenuView", new NativeMenu
            {
                Check("MenuViewFileStructure", ShellCommand.ToggleStructureTree, vm => vm.IsStructureTreeVisible),
                Check("MenuViewInspector", ShellCommand.ToggleInspector, vm => vm.IsInspectorVisible),
                new NativeMenuItemSeparator(),
                Submenu("MenuViewFontSize", new NativeMenu
                {
                    Command("MenuViewFontSizeIncrease", ShellCommand.IncreaseFontSize),
                    Command("MenuViewFontSizeDecrease", ShellCommand.DecreaseFontSize),
                    Command("MenuViewFontSizeReset", ShellCommand.ResetFontSize),
                }),
                Submenu("MenuViewBytesPerLine", new NativeMenu
                {
                    RadioItem("8", viewModel.SetBytesPerLineCommand, 8, vm => vm.IsEightBytesPerLine),
                    RadioItem("16", viewModel.SetBytesPerLineCommand, 16, vm => vm.IsSixteenBytesPerLine),
                    RadioItem("32", viewModel.SetBytesPerLineCommand, 32, vm => vm.IsThirtyTwoBytesPerLine),
                }),
                Submenu("MenuViewTextEncoding", new NativeMenu
                {
                    RadioItem("ASCII", viewModel.SetTextEncodingCommand, TextColumnEncoding.Ascii, vm => vm.IsAsciiTextEncoding),
                    RadioItem("UTF-8", viewModel.SetTextEncodingCommand, TextColumnEncoding.Utf8, vm => vm.IsUtf8TextEncoding),
                    RadioItem("Shift_JIS", viewModel.SetTextEncodingCommand, TextColumnEncoding.ShiftJis, vm => vm.IsShiftJisTextEncoding),
                    RadioItem("UTF-16 LE", viewModel.SetTextEncodingCommand, TextColumnEncoding.Utf16Le, vm => vm.IsUtf16LeTextEncoding),
                    RadioItem("UTF-16 BE", viewModel.SetTextEncodingCommand, TextColumnEncoding.Utf16Be, vm => vm.IsUtf16BeTextEncoding),
                    new NativeMenuItemSeparator(),
                    CheckBox(Item("MenuViewUtf16Shift", viewModel.ToggleUtf16ShiftCommand), vm => vm.IsUtf16Shifted),
                }),
            }, null),
            ("MacWindow", new NativeMenu
            {
                Command("MacWindowMinimize", ShellCommand.Minimize),
                Command("MacWindowZoom", ShellCommand.Zoom),
            }, null));
    }

    private static NativeMenu MenuBar(params (string Key, NativeMenu Menu, Action? Opening)[] submenus)
    {
        var bar = new NativeMenu();
        foreach (var (key, menu, opening) in submenus)
            bar.Add(MenuBarItem(bar, key, menu, opening));
        return bar;
    }

    public static void RenewMenuBar(NativeMenu bar)
    {
        foreach (var item in bar.Items.OfType<NativeMenuItem>().ToList())
        {
            if (Renewals.TryGetValue(item, out var renew))
                renew();
        }
    }

    // The platform keeps a menu bar title as it was when the submenu was first exported (its text, and a highlight
    // left from a shortcut), so the item is replaced with a new item and submenu that take over the entries.
    private static NativeMenuItem MenuBarItem(NativeMenu bar, string key, NativeMenu menu, Action? opening)
    {
        if (opening is not null)
            menu.Opening += (_, _) => opening();

        var item = Submenu(key, menu);
        item.PropertyChanged += OnPropertyChanged;
        Renewals.Add(item, Renew);
        return item;

        void OnPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == NativeMenuItem.HeaderProperty)
                Renew();
        }

        void Renew()
        {
            item.PropertyChanged -= OnPropertyChanged;
            Renewals.Remove(item);
            if (HeaderBindings.TryGetValue(item, out var headerBinding))
                headerBinding.Dispose();
            var replacement = new NativeMenu();
            foreach (var entry in menu.Items.ToList())
            {
                menu.Items.Remove(entry);
                replacement.Add(entry);
            }
            bar.Items[bar.Items.IndexOf(item)] = MenuBarItem(bar, key, replacement, opening);
        }
    }

    private static KeyGesture? Gesture(ShellCommand command) => ShortcutMap.Primary(command, isMacOS: true);

    private static NativeMenuItem Item(string key, ICommand? command = null, KeyGesture? gesture = null)
    {
        var item = new NativeMenuItem { Command = command, Gesture = gesture };
        HeaderBindings.Add(item, item.Bind(NativeMenuItem.HeaderProperty, new MenuHeaderObservable(key)));
        return item;
    }

    private static NativeMenuItem Submenu(string key, NativeMenu menu)
    {
        var item = Item(key);
        item.Menu = menu;
        return item;
    }

    private static NativeMenuItem RecentFilesItem(MainWindowViewModel viewModel)
    {
        var menu = new NativeMenu
        {
            new NativeMenuItemSeparator(),
            Item("MenuFileRecentClear", viewModel.ClearRecentFilesCommand),
        };
        const int fixedItemCount = 2;

        void Rebuild()
        {
            while (menu.Items.Count > fixedItemCount)
                menu.Items.RemoveAt(0);

            var paths = viewModel.RecentFilePaths;
            for (var i = 0; i < paths.Count; i++)
            {
                menu.Items.Insert(i, new NativeMenuItem
                {
                    Header = PathAbbreviation.Shorten(paths[i], RecentFileHeaderMaxPathLength),
                    ToolTip = paths[i],
                    Command = viewModel.OpenRecentFileCommand,
                    CommandParameter = paths[i],
                });
            }
        }

        Rebuild();
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.RecentFilePaths))
                Rebuild();
        };

        var item = Submenu("MenuFileRecent", menu);
        item.Bind(NativeMenuItem.IsEnabledProperty,
            CompiledBinding.Create<MainWindowViewModel, bool>(vm => vm.HasRecentFiles, source: viewModel, mode: BindingMode.OneWay));
        return item;
    }

    private sealed class MenuHeaderObservable(string key) : IObservable<string>
    {
        public IDisposable Subscribe(IObserver<string> observer)
        {
            var converter = new Converter(observer);
            return new Subscription(Localizer.Instance.GetObservable(key).Subscribe(converter), converter);
        }
    }

    private sealed class Converter(IObserver<string> target) : IObserver<string>
    {
        public void OnNext(string value) => target.OnNext(MacMenuText.FromAccessKeyText(value));

        public void OnError(Exception error) => target.OnError(error);

        public void OnCompleted() => target.OnCompleted();
    }

    // Localizer holds its observers weakly, so the subscription keeps the converter alive for the binding.
    private sealed class Subscription(IDisposable inner, Converter converter) : IDisposable
    {
        public void Dispose()
        {
            inner.Dispose();
            GC.KeepAlive(converter);
        }
    }
}
