using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using System;
using System.IO;
using System.Linq;
using ZeroIchi.Controls;
using ZeroIchi.Models;
using ZeroIchi.Services;

namespace ZeroIchi.Views;

public sealed class WindowPlacementTracker
{
    private readonly Window _window;
    private readonly IWindowPlacementStore _store;
    private readonly SidePanels? _sidePanels;
    private readonly HexViewControl? _hexView;
    private PixelPoint _position;
    private Size _size;
    private PixelPoint _previousPosition;
    private Size _previousSize;
    private bool _isMaximized;

    private WindowPlacementTracker(Window window, IWindowPlacementStore store, SidePanels? sidePanels,
        HexViewControl? hexView)
    {
        _window = window;
        _store = store;
        _sidePanels = sidePanels;
        _hexView = hexView;

        if (store.Load() is { } saved)
            Restore(saved);

        // Taken regardless of the state so a window restored maximized still has bounds to save
        _position = window.Position;
        _size = new Size(window.Width, window.Height);
        (_previousPosition, _previousSize) = (_position, _size);
        _isMaximized = window.WindowState == WindowState.Maximized;

        window.Opened += (_, _) => RecordNormalBoundsLater();
        window.PositionChanged += (_, _) => RecordNormalBoundsLater();
        window.Resized += (_, _) => RecordNormalBoundsLater();
        window.PropertyChanged += OnWindowPropertyChanged;
        window.Closed += (_, _) => Save();
    }

    public static void Attach(Window window, IWindowPlacementStore store, SidePanels? sidePanels = null,
        HexViewControl? hexView = null) =>
        _ = new WindowPlacementTracker(window, store, sidePanels, hexView);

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

        _sidePanels?.Restore(saved.StructureWidth, saved.InspectorWidth);
        _hexView?.FontSize = EditorFontSize.Normalize(saved.EditorFontSize);
    }

    // Win32 reports the new bounds before the window state changes when maximizing or restoring
    private void RecordNormalBoundsLater() => Dispatcher.UIThread.Post(RecordNormalBounds);

    private void RecordNormalBounds()
    {
        if (_window.WindowState != WindowState.Normal)
            return;

        var position = _window.Position;
        var size = new Size(_window.Width, _window.Height);
        if (position == _position && size == _size)
            return;

        (_previousPosition, _previousSize) = (_position, _size);
        (_position, _size) = (position, size);
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != Window.WindowStateProperty)
            return;

        switch (e.GetNewValue<WindowState>())
        {
            case WindowState.Minimized:
                break;
            case WindowState.FullScreen:
                DiscardFullScreenBounds();
                break;
            case var state:
                _isMaximized = state == WindowState.Maximized;
                break;
        }
    }

    // macOS reports the full-screen bounds while the window is still in the normal state
    private void DiscardFullScreenBounds()
    {
        if (_position == _window.Position && _size == new Size(_window.Width, _window.Height))
            (_position, _size) = (_previousPosition, _previousSize);
    }

    private void Save()
    {
        try
        {
            _store.Save(new WindowPlacement(_position.X, _position.Y, _size.Width, _size.Height, _isMaximized,
                _sidePanels?.StructureWidth, _sidePanels?.InspectorWidth, _hexView?.FontSize));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
