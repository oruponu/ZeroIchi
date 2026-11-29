using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using System;
using System.IO;
using System.Linq;
using ZeroIchi.Models;
using ZeroIchi.Services;

namespace ZeroIchi.Views;

public sealed class WindowPlacementTracker
{
    private readonly Window _window;
    private readonly IWindowPlacementStore _store;
    private PixelPoint _position;
    private Size _size;
    private bool _isMaximized;

    private WindowPlacementTracker(Window window, IWindowPlacementStore store)
    {
        _window = window;
        _store = store;

        if (store.Load() is { } saved)
            Restore(saved);

        // Taken regardless of the state so a window restored maximized still has bounds to save
        _position = window.Position;
        _size = new Size(window.Width, window.Height);
        _isMaximized = window.WindowState == WindowState.Maximized;

        window.Opened += (_, _) => RecordNormalBoundsLater();
        window.PositionChanged += (_, _) => RecordNormalBoundsLater();
        window.Resized += (_, _) => RecordNormalBoundsLater();
        window.PropertyChanged += OnWindowPropertyChanged;
        window.Closed += (_, _) => Save();
    }

    public static void Attach(Window window, IWindowPlacementStore store) => _ = new WindowPlacementTracker(window, store);

    private void Restore(WindowPlacement saved)
    {
        var screens = _window.Screens?.All
            .Select(screen => new ScreenArea(screen.WorkingArea, screen.Scaling, screen.IsPrimary))
            .ToArray() ?? [];
        var fitted = WindowPlacementFitter.Fit(saved, screens);

        _window.Width = fitted.Width;
        _window.Height = fitted.Height;
        if (fitted.Position is { } position)
            _window.Position = position;
        else
            _window.WindowStartupLocation = WindowStartupLocation.CenterScreen;

        if (saved.IsMaximized)
            _window.WindowState = WindowState.Maximized;
    }

    // Win32 reports the new bounds before the window state changes when maximizing or restoring
    private void RecordNormalBoundsLater() => Dispatcher.UIThread.Post(RecordNormalBounds);

    private void RecordNormalBounds()
    {
        if (_window.WindowState != WindowState.Normal)
            return;

        _position = _window.Position;
        _size = new Size(_window.Width, _window.Height);
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty && e.GetNewValue<WindowState>() is var state and not WindowState.Minimized)
            _isMaximized = state == WindowState.Maximized;
    }

    private void Save()
    {
        try
        {
            _store.Save(new WindowPlacement(_position.X, _position.Y, _size.Width, _size.Height, _isMaximized));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
