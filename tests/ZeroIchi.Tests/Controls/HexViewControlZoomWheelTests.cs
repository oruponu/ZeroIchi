using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using ZeroIchi.Models;
using static ZeroIchi.Tests.HeadlessTestApp;

namespace ZeroIchi.Tests.Controls;

[Collection(HeadlessTestApp.Collection)]
public sealed class HexViewControlZoomWheelTests : HexViewScrollTest
{
    private static readonly Point PointInTheEditor = new(150, 60);

    private static void Wheel(Editor editor, double y, RawInputModifiers modifiers = RawInputModifiers.Control)
    {
        var position = editor.View.TranslatePoint(PointInTheEditor, editor.Window)!.Value;
        editor.Window.MouseWheel(position, new Vector(0, y), modifiers);
        RunLayout();
    }

    private static PointerWheelEventArgs RaiseWheel(Editor editor, double y, PointerWheelPlatformDeltaUnit unit,
        double valuesPerNotch, bool isInertial = false)
    {
        using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true);
        var position = editor.View.TranslatePoint(PointInTheEditor, editor.Window)!.Value;
        var e = new PointerWheelEventArgs(editor.View, pointer, editor.Window, position, 0,
            PointerPointProperties.None, KeyModifiers.Meta, new Vector(0, y))
        {
            PlatformDeltaInfo = new PointerWheelPlatformDeltaInfo(
                KnownPointerWheelPlatformDeltaFormats.MacOS, new Vector(0, y * valuesPerNotch), unit),
            IsInertial = isInertial,
        };
        editor.View.RaiseEvent(e);
        RunLayout();
        return e;
    }

    private static void RaiseMouseWheel(Editor editor, double y,
        PointerWheelPlatformDeltaUnit unit = PointerWheelPlatformDeltaUnit.Lines) =>
        RaiseWheel(editor, y, unit, valuesPerNotch: 5);

    private static PointerWheelEventArgs RaiseTrackpad(Editor editor, double y, bool isInertial = false) =>
        RaiseWheel(editor, y, PointerWheelPlatformDeltaUnit.Pixels, valuesPerNotch: 50, isInertial);

    [Fact]
    public Task ControlWheel_ChangesTheSizeInsteadOfScrolling() => RunAsync(16, editor =>
    {
        editor.Offset = new Vector(0, 100 * editor.RowHeight);

        Wheel(editor, -1);

        Assert.Equal(12, editor.FontSize);
        Assert.Equal(100 * editor.RowHeight, editor.Offset.Y, 3);
    });

    [Theory]
    [InlineData(RawInputModifiers.None)]
    [InlineData(RawInputModifiers.Shift)]
    [InlineData(RawInputModifiers.Control | RawInputModifiers.Shift)]
    public Task OtherModifiers_DoNotChangeTheSize(RawInputModifiers modifiers) => RunAsync(16, editor =>
    {
        Wheel(editor, 1, modifiers);

        Assert.Equal(13, editor.FontSize);
    });

    [Fact]
    public Task SeveralNotchesInOneEvent_ChangeTheSizeByThatMany() => RunAsync(16, editor =>
    {
        Wheel(editor, 3);
        Assert.Equal(16, editor.FontSize);

        Wheel(editor, -5);
        Assert.Equal(11, editor.FontSize);
    });

    [Fact]
    public Task PartialNotches_AddUp() => RunAsync(16, editor =>
    {
        for (var i = 0; i < 3; i++)
            Wheel(editor, 0.25);
        Assert.Equal(13, editor.FontSize);

        Wheel(editor, 0.25);
        Assert.Equal(14, editor.FontSize);
    });

    [Fact]
    public Task ReversingTheWheel_DropsThePartialNotch() => RunAsync(16, editor =>
    {
        Wheel(editor, 0.75);
        for (var i = 0; i < 3; i++)
        {
            Wheel(editor, -0.25);
            Assert.Equal(13, editor.FontSize);
        }

        Wheel(editor, -0.25);
        Assert.Equal(12, editor.FontSize);
    });

    [Fact]
    public Task PlainWheel_DropsThePartialNotch() => RunAsync(16, editor =>
    {
        Wheel(editor, 0.75);
        Wheel(editor, -1, RawInputModifiers.None);
        Wheel(editor, 0.25);

        Assert.Equal(13, editor.FontSize);
    });

    [Fact]
    public Task AtTheLimit_NeitherScrollsNorKeepsThePartialNotch() => RunAsync(16, editor =>
    {
        editor.FontSize = 31;
        editor.Offset = new Vector(0, 100 * editor.RowHeight);

        Wheel(editor, 1.75);
        Assert.Equal(EditorFontSize.Max, editor.FontSize);
        Assert.Equal(100, editor.Offset.Y / editor.RowHeight, 3);

        editor.FontSize = 20;
        Wheel(editor, 0.25);
        Assert.Equal(20, editor.FontSize);
    });

    [Theory]
    [InlineData(EditorFontSize.Max, 1)]
    [InlineData(EditorFontSize.Min, -1)]
    public Task AtTheLimit_TheOtherDirectionWorksAtOnce(double limit, int outward) => RunAsync(16, editor =>
    {
        editor.FontSize = limit;

        Wheel(editor, outward);
        Assert.Equal(limit, editor.FontSize);

        Wheel(editor, -outward);
        Assert.Equal(limit - outward, editor.FontSize);
    });

    [Theory]
    [InlineData(EditorFontSize.Max, -0.25)]
    [InlineData(EditorFontSize.Min, 0.25)]
    public Task AtTheLimit_PartialNotchesInTheOtherDirectionAddUp(double limit, double inward) => RunAsync(16, editor =>
    {
        editor.FontSize = limit;
        for (var i = 0; i < 3; i++)
        {
            Wheel(editor, inward);
            Assert.Equal(limit, editor.FontSize);
        }

        Wheel(editor, inward);
        Assert.Equal(limit + 4 * inward, editor.FontSize);
    });

    [Theory]
    [InlineData(EditorFontSize.Max, -0.25)]
    [InlineData(EditorFontSize.Min, 0.25)]
    public Task AtTheLimit_EventsWithoutVerticalMovementKeepThePartialNotch(double limit, double inward) => RunAsync(16, editor =>
    {
        editor.View.UsesMacKeys = true;
        editor.FontSize = limit;
        for (var i = 0; i < 4; i++)
        {
            RaiseTrackpad(editor, 0);
            RaiseTrackpad(editor, inward);
        }

        Assert.Equal(limit + 4 * inward, editor.FontSize);
    });

    [Fact]
    public Task MacKeys_UseCommandInsteadOfControl() => RunAsync(16, editor =>
    {
        editor.View.UsesMacKeys = true;

        Wheel(editor, 1);
        Assert.Equal(13, editor.FontSize);

        Wheel(editor, 1, RawInputModifiers.Meta);
        Assert.Equal(14, editor.FontSize);
    });

    [Fact]
    public Task MacMouseWheel_CountsEachEventAsOneNotch() => RunAsync(16, editor =>
    {
        editor.View.UsesMacKeys = true;

        RaiseMouseWheel(editor, 0.2);
        Assert.Equal(14, editor.FontSize);

        RaiseMouseWheel(editor, -2);
        Assert.Equal(13, editor.FontSize);
    });

    [Fact]
    public Task MacMouseWheelReportedInPixels_CountsAsOneNotch() => RunAsync(16, editor =>
    {
        editor.View.UsesMacKeys = true;

        RaiseMouseWheel(editor, 0.2, PointerWheelPlatformDeltaUnit.Pixels);
        Assert.Equal(14, editor.FontSize);

        RaiseMouseWheel(editor, -2, PointerWheelPlatformDeltaUnit.Pixels);
        Assert.Equal(13, editor.FontSize);
    });

    [Fact]
    public Task MacTrackpad_AddsUpSmallMovements() => RunAsync(16, editor =>
    {
        editor.View.UsesMacKeys = true;

        for (var i = 0; i < 3; i++)
            RaiseTrackpad(editor, 0.25);
        Assert.Equal(13, editor.FontSize);

        RaiseTrackpad(editor, 0.25);
        Assert.Equal(14, editor.FontSize);
    });

    [Fact]
    public Task InertialWheel_IsIgnored() => RunAsync(16, editor =>
    {
        editor.View.UsesMacKeys = true;
        editor.Offset = new Vector(0, 100 * editor.RowHeight);
        var offset = editor.Offset;

        var e = RaiseTrackpad(editor, -1, isInertial: true);

        Assert.Equal(13, editor.FontSize);
        Assert.Equal(offset, editor.Offset);
        Assert.True(e.Handled);
    });
}
