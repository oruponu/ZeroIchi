using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ZeroIchi.Views;

public sealed class SearchResultsSplitter
{
    private const double MinEditorHeight = 120;
    private const double MinListHeight = 80;
    private static readonly GridLength DefaultEditorHeight = new(2, GridUnitType.Star);
    private static readonly GridLength DefaultListHeight = new(1, GridUnitType.Star);

    private readonly RowDefinition _editorRow;
    private readonly RowDefinition _listRow;
    private GridLength _listHeight = DefaultListHeight;
    private IPointer? _draggingPointer;

    public SearchResultsSplitter(Grid grid, Control pane, GridSplitter grip)
    {
        _editorRow = grid.RowDefinitions[0];
        _listRow = grid.RowDefinitions[2];

        pane.PropertyChanged += (_, e) =>
        {
            if (e.Property != Visual.IsVisibleProperty) return;

            if (e.GetNewValue<bool>())
                Show();
            else
                Hide();
        };
        grip.AddHandler(InputElement.PointerPressedEvent, (_, e) => _draggingPointer = e.Pointer, RoutingStrategies.Tunnel);
        grip.AddHandler(InputElement.PointerCaptureLostEvent, (_, _) => _draggingPointer = null, handledEventsToo: true);
        grip.DoubleTapped += (_, e) =>
        {
            // Ends the drag, or moving the pointer before the release would bring the old height back
            e.Pointer.Capture(null);
            _editorRow.Height = DefaultEditorHeight;
            _listRow.Height = DefaultListHeight;
        };
        if (pane.IsVisible)
            Show();
    }

    private void Show()
    {
        _listRow.Height = _listHeight;
        _editorRow.MinHeight = MinEditorHeight;
        _listRow.MinHeight = MinListHeight;
    }

    private void Hide()
    {
        // A drag would go on resizing the hidden row
        _draggingPointer?.Capture(null);
        _listHeight = _listRow.Height;
        _editorRow.MinHeight = 0;
        _listRow.MinHeight = 0;
        _listRow.Height = new GridLength(0);
    }
}
