using Avalonia;
using Avalonia.Controls;
using System;
using System.Runtime.InteropServices;

namespace ZeroIchi.Views;

internal readonly record struct FrameExtents(int Left, int Right, int Top, int Bottom)
{
    // Rounds like Avalonia rounds the thickness of the shadow it draws
    public static FrameExtents FromShadow(Thickness shadow, double scaling) =>
        new(ToPixels(shadow.Left, scaling), ToPixels(shadow.Right, scaling),
            ToPixels(shadow.Top, scaling), ToPixels(shadow.Bottom, scaling));

    private static int ToPixels(double value, double scaling) => (int)Math.Round(value * scaling);
}

// Avalonia draws the shadow inside the X11 window without telling the window manager, which then takes
// the shadow for a part of the window and leaves gaps when it snaps the window or keeps it on the screen.
internal static class LinuxFrameExtents
{
    private const string X11Library = "libX11.so.6";
    private const int CardinalAtom = 6;
    private const int ReplaceMode = 0;

    public static void Attach(Window window) => Attach(window, extents => SetProperty(window, extents));

    internal static void Attach(Window window, Action<FrameExtents> publish)
    {
        var shadow = (Thickness)window.FindResource("WindowShadowThickness")!;
        FrameExtents? published = null;

        window.ScalingChanged += (_, _) => Update();
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty)
                Update();
        };
        Update();

        void Update()
        {
            // A minimized window is still maximized to the window manager, and Avalonia does not tell the two apart
            if (window.WindowState == WindowState.Minimized) return;

            var hasShadow = window.WindowState is not (WindowState.Maximized or WindowState.FullScreen);
            var extents = hasShadow ? FrameExtents.FromShadow(shadow, window.RenderScaling) : default;
            if (extents == published) return;

            published = extents;
            publish(extents);
        }
    }

    private static void SetProperty(Window window, FrameExtents extents)
    {
        if (!OperatingSystem.IsLinux()) return;
        if (window.TryGetPlatformHandle() is not { HandleDescriptor: "XID" } handle) return;

        var display = XOpenDisplay(IntPtr.Zero);
        if (display == IntPtr.Zero) return;

        IntPtr[] values = [extents.Left, extents.Right, extents.Top, extents.Bottom];
        XChangeProperty(display, handle.Handle, XInternAtom(display, "_GTK_FRAME_EXTENTS", 0), CardinalAtom,
            32, ReplaceMode, values, values.Length);
        XCloseDisplay(display);
    }

    [DllImport(X11Library)]
    private static extern IntPtr XOpenDisplay(IntPtr name);

    [DllImport(X11Library)]
    private static extern int XCloseDisplay(IntPtr display);

    [DllImport(X11Library)]
    private static extern IntPtr XInternAtom(IntPtr display, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int onlyIfExists);

    // Items of format 32 are C longs, which are 64 bits wide on 64-bit systems
    [DllImport(X11Library)]
    private static extern int XChangeProperty(
        IntPtr display, IntPtr window, IntPtr property, IntPtr type, int format, int mode, IntPtr[] data, int count);
}
