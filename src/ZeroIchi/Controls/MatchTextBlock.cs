using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using System;

namespace ZeroIchi.Controls;

public sealed class MatchTextBlock : TextBlock
{
    // Shows the bytes in their order even when they decode to right-to-left text
    private const string LeftToRightOverride = "\u202D";

    private static readonly IBrush MatchBrush = new ImmutableSolidColorBrush(Color.Parse("#FFE090"));

    public static readonly StyledProperty<string> BeforeProperty =
        AvaloniaProperty.Register<MatchTextBlock, string>(nameof(Before), "");

    public static readonly StyledProperty<string> MatchProperty =
        AvaloniaProperty.Register<MatchTextBlock, string>(nameof(Match), "");

    public static readonly StyledProperty<string> AfterProperty =
        AvaloniaProperty.Register<MatchTextBlock, string>(nameof(After), "");

    private readonly Run _before = new();
    private readonly Run _match = new() { Foreground = MatchBrush };
    private readonly Run _after = new();

    public MatchTextBlock() => Inlines = [new Run(LeftToRightOverride), _before, _match, _after];

    public string Before
    {
        get => GetValue(BeforeProperty);
        set => SetValue(BeforeProperty, value);
    }

    public string Match
    {
        get => GetValue(MatchProperty);
        set => SetValue(MatchProperty, value);
    }

    public string After
    {
        get => GetValue(AfterProperty);
        set => SetValue(AfterProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == BeforeProperty)
            _before.Text = Before;
        else if (change.Property == MatchProperty)
            _match.Text = Match;
        else if (change.Property == AfterProperty)
            _after.Text = After;
    }
}
