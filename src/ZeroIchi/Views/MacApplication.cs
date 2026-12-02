using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Runtime.InteropServices;
using System.Windows.Input;

namespace ZeroIchi.Views;

// Avalonia keeps the commands behind its own application menu items internal, so these call AppKit directly.
internal static class MacApplication
{
    private const string ObjCLibrary = "/usr/lib/libobjc.A.dylib";

    public static ICommand HideCommand { get; } = new RelayCommand(() => SendToApplication("hide:"));

    public static ICommand HideOthersCommand { get; } = new RelayCommand(() => SendToApplication("hideOtherApplications:"));

    public static ICommand ShowAllCommand { get; } = new RelayCommand(() => SendToApplication("unhideAllApplications:"));

    public static ICommand QuitCommand { get; } = new RelayCommand(
        () => (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.TryShutdown());

    private static void SendToApplication(string selector)
    {
        if (!OperatingSystem.IsMacOS()) return;

        var application = objc_msgSend(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
        objc_msgSend(application, sel_registerName(selector), IntPtr.Zero);
    }

    [DllImport(ObjCLibrary)]
    private static extern IntPtr objc_getClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjCLibrary)]
    private static extern IntPtr sel_registerName([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjCLibrary)]
    private static extern IntPtr objc_msgSend(IntPtr receiver, IntPtr selector);

    [DllImport(ObjCLibrary)]
    private static extern IntPtr objc_msgSend(IntPtr receiver, IntPtr selector, IntPtr argument);
}
