using System.Windows;
using Custodian.App.Services;

namespace Custodian.Tests;

public sealed class WindowPlacementPolicyTests
{
    private static readonly Rect FullHd = new(0, 0, 1920, 1032);
    private static readonly Rect SmallServer = new(0, 0, 1024, 728);
    private static readonly Rect RightOfFullHd = new(1920, 0, 1920, 1032);
    private static readonly Size DefaultSize = new(1400, 880);

    [Fact]
    public void FirstLaunchIsCenteredOnThePrimaryScreen()
        => Assert.Equal(new Rect(260, 76, 1400, 880), WindowPlacementPolicy.Fit(DefaultSize, null, [FullHd]));

    [Fact]
    public void FirstLaunchFillsAScreenSmallerThanTheDefaultSize()
        => Assert.Equal(SmallServer, WindowPlacementPolicy.Fit(DefaultSize, null, [SmallServer]));

    [Fact]
    public void SavedBoundsThatFitAreKept()
    {
        var saved = new Rect(100, 60, 1200, 700);

        Assert.Equal(saved, WindowPlacementPolicy.Fit(saved.Size, saved.Location, [FullHd]));
    }

    [Fact]
    public void WindowSnappedToAScreenEdgeIsKept()
    {
        var saved = new Rect(-7, 0, 974, 1039);

        Assert.Equal(saved, WindowPlacementPolicy.Fit(saved.Size, saved.Location, [FullHd]));
    }

    [Fact]
    public void WindowSpanningTwoScreensIsKept()
    {
        var saved = new Rect(1500, 50, 900, 700);

        Assert.Equal(saved, WindowPlacementPolicy.Fit(saved.Size, saved.Location, [FullHd, RightOfFullHd]));
    }

    [Fact]
    public void BoundsFromALargerScreenAreMovedAndShrunkToFit()
        => Assert.Equal(
            SmallServer,
            WindowPlacementPolicy.Fit(DefaultSize, new Point(300, 100), [SmallServer]));

    [Fact]
    public void WindowPartlyOffScreenIsMovedBackWithoutResizing()
        => Assert.Equal(
            new Rect(720, 332, 1200, 700),
            WindowPlacementPolicy.Fit(new Size(1200, 700), new Point(1000, 500), [FullHd]));

    [Fact]
    public void WindowOnADisconnectedScreenReturnsToThePrimaryScreen()
        => Assert.Equal(
            new Rect(260, 76, 1400, 880),
            WindowPlacementPolicy.Fit(DefaultSize, new Point(2200, 80), [FullHd]));
}
