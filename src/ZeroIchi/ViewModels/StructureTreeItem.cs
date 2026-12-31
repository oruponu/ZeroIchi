using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using ZeroIchi.Localization;
using ZeroIchi.Models;
using ZeroIchi.Models.FileStructure;
using ZeroIchi.Models.FileStructure.Ksy.Runtime;

namespace ZeroIchi.ViewModels;

public sealed partial class StructureTreeItem(FileStructureNode node, int depth, bool isExpanded = false)
    : ObservableObject
{
    // Descriptions of more bytes than the limit end with an ellipsis
    private const int MaxHexLength = KsyDescriptions.BytesLimit * 3 - 1;

    private static readonly IBrush DefaultBrush = new SolidColorBrush(Color.Parse("#808080")).ToImmutable();
    private static readonly IBrush NumericBrush = new SolidColorBrush(Color.Parse("#B5CEA8")).ToImmutable();
    private static readonly IBrush AsciiBrush = new SolidColorBrush(Color.Parse("#CE9178")).ToImmutable();
    private static readonly IBrush BytesBrush = DefaultBrush;
    private static readonly IBrush GroupIconBrush = new SolidColorBrush(Color.Parse("#B49AE0")).ToImmutable();
    private static readonly IBrush ErrorBrush = new SolidColorBrush(Color.Parse("#F48771")).ToImmutable();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExpandIcon))]
    public partial bool IsExpanded { get; set; } = isExpanded;

    public FileStructureNode Node { get; } = node;
    public int Depth { get; } = depth;
    public string Key { get; init; } = "";
    public string? OmittedListKey { get; init; }
    public bool HasChildren { get; } = node.HasChildren;

    public string Name => Node.IsUnparsed ? Strings.StructureUnparsed : Node.Heading ?? Node.Name;

    public string Description
    {
        get
        {
            var text = Node.Description;
            if (Node.IsIncomplete) text = text.Length == 0 ? Strings.StructureIncomplete : $"{text} {Strings.StructureIncomplete}";
            if (Node.Error is not { } error) return text;
            var message = FileStructureErrorText.Format(error);
            return text.Length == 0 ? message : $"{text}  {message}";
        }
    }

    public StructureNodeIcon Icon => Node switch
    {
        { IsUnparsed: true } => StructureNodeIcon.None,
        { HasChildren: true } => StructureNodeIcon.Group,
        { HasRange: false } => StructureNodeIcon.None,
        { ValueKind: ValueKind.Ascii } => StructureNodeIcon.Text,
        { ValueKind: ValueKind.Numeric } => StructureNodeIcon.Number,
        { ValueKind: ValueKind.Bytes } => StructureNodeIcon.Bytes,
        _ => StructureNodeIcon.Group,
    };

    public string Detail => Icon == StructureNodeIcon.Group ? SingleLine(Node.Detail) : "";

    public string Value
    {
        get
        {
            var error = Node.Error is { } e ? FileStructureErrorText.Format(e) : "";
            var value = Icon switch
            {
                StructureNodeIcon.Group => error.Length == 0 && Node.HasRange ? FileSizeText.Format(Node.Length) : "",
                StructureNodeIcon.Bytes when Node.Description.Length > MaxHexLength => FileSizeText.Format(Node.Length),
                _ => SingleLine(Node.Description),
            };
            return value.Length == 0 ? error : error.Length == 0 ? value : $"{value}  {error}";
        }
    }

    // A TextBlock limited to one line drops the text after a line break without an ellipsis
    private static string SingleLine(string text) => text.ReplaceLineEndings(" ").Replace('\v', ' ');

    public string IncompleteMark => Node.IsIncomplete ? Strings.StructureIncomplete : "";

    public string ToolTipText
    {
        get
        {
            var name = Node.IsUnparsed ? Name : Node.Name;
            var text = Description.Trim() is { Length: > 0 } description ? $"{name}  {description}" : name;
            if (!Node.HasRange) return text;
            var range = string.Format(CultureInfo.CurrentCulture, Strings.StructureNodeRange,
                Node.Offset.ToString("X8", CultureInfo.InvariantCulture), FileSizeText.Format(Node.Length));
            return $"{text}\n{range}";
        }
    }

    public FontStyle FontStyle => Node.HasRange ? FontStyle.Normal : FontStyle.Italic;

    public IBrush IconForeground => Icon == StructureNodeIcon.Group ? GroupIconBrush : DescriptionForeground;

    public IBrush DescriptionForeground => Node.Error is not null && !Node.IsUnparsed ? ErrorBrush : Node.ValueKind switch
    {
        ValueKind.Numeric => NumericBrush,
        ValueKind.Ascii => AsciiBrush,
        ValueKind.Bytes => BytesBrush,
        _ => DefaultBrush,
    };

    public bool IsGray => ReferenceEquals(DescriptionForeground, DefaultBrush);

    public ICommand? ToggleExpandCommand { get; init; }

    internal void RefreshText()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(Detail));
        OnPropertyChanged(nameof(Value));
        OnPropertyChanged(nameof(IncompleteMark));
        OnPropertyChanged(nameof(ToolTipText));
    }

    public string ExpandIcon => IsExpanded ? "\u25bc" : "\u25b6";
}
