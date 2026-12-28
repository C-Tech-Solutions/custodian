using Custodian.App.Services;

namespace Custodian.Tests;

public sealed class WorkspaceLayoutPolicyTests
{
    private static readonly SidePanelLayout Defaults = new(320, false, 350, false);

    [Theory]
    [InlineData(1360)]
    [InlineData(2536)]
    public void WideWindowKeepsTheChosenWidths(double availableWidth)
        => Assert.Equal(Defaults, WorkspaceLayoutPolicy.Arrange(availableWidth, Defaults, SidePanel.None));

    [Fact]
    public void SummaryPanelNarrowsBeforeTheTargetsPanel()
        => Assert.Equal(
            new SidePanelLayout(320, false, 304, false),
            WorkspaceLayoutPolicy.Arrange(1200, Defaults, SidePanel.None));

    [Fact]
    public void SummaryPanelCollapsesOnA1024PixelScreen()
        => Assert.Equal(
            new SidePanelLayout(320, false, WorkspaceLayoutPolicy.CollapsedPanelWidth, true),
            WorkspaceLayoutPolicy.Arrange(1008, Defaults, SidePanel.None));

    [Fact]
    public void BothPanelsCollapseInTheSmallestWindow()
    {
        var layout = WorkspaceLayoutPolicy.Arrange(728, Defaults, SidePanel.None);

        Assert.True(layout.LeftCollapsed);
        Assert.True(layout.RightCollapsed);
    }

    [Fact]
    public void SummaryPanelOpenedByHandTakesTheTargetsPanelsPlace()
    {
        var layout = WorkspaceLayoutPolicy.Arrange(784, Defaults, SidePanel.Right);

        Assert.False(layout.RightCollapsed);
        Assert.True(layout.LeftCollapsed);
    }

    [Fact]
    public void TargetsPanelOpenedByHandStaysOpenInTheSmallestWindow()
    {
        var layout = WorkspaceLayoutPolicy.Arrange(728, Defaults, SidePanel.Left);

        Assert.False(layout.LeftCollapsed);
        Assert.True(layout.RightCollapsed);
    }

    [Fact]
    public void PanelsTheUserCollapsedStayCollapsedInAWideWindow()
    {
        var layout = WorkspaceLayoutPolicy.Arrange(
            2536, new SidePanelLayout(320, true, 350, true), SidePanel.None);

        Assert.True(layout.LeftCollapsed);
        Assert.True(layout.RightCollapsed);
    }

    // Every width a window can have, including ones no preset covers.
    [Fact]
    public void ResultsKeepAUsableWidthAtEveryWindowSize()
    {
        for (var width = 728; width <= 3000; width++)
        {
            var layout = WorkspaceLayoutPolicy.Arrange(width, Defaults, SidePanel.None);
            var results = width - 2 * WorkspaceLayoutPolicy.SplitterSize - layout.LeftWidth - layout.RightWidth;

            Assert.True(results >= 500, $"Results were {results} wide with {width} available.");
        }
    }

    [Theory]
    [InlineData(600, 260)]
    [InlineData(350, 210)]
    [InlineData(150, 96)]
    public void TargetsListLeavesRoomForTheFolderMap(double availableHeight, double expected)
        => Assert.Equal(expected, WorkspaceLayoutPolicy.ArrangeTargetsHeight(availableHeight, 260));
}
