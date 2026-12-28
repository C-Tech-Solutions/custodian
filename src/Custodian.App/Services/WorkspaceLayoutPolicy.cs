namespace Custodian.App.Services;

internal enum SidePanel
{
    None,
    Left,
    Right
}

/// <summary>The side panels as the user set them, or as they are shown at the current window size.</summary>
internal readonly record struct SidePanelLayout(
    double LeftWidth,
    bool LeftCollapsed,
    double RightWidth,
    bool RightCollapsed);

/// <summary>
/// Divides the main window between the Targets panel, the results and the summary panel.
/// The results matter most, so the side panels narrow first and then collapse to a tab
/// when the window is too small for all three.
/// </summary>
internal static class WorkspaceLayoutPolicy
{
    public const double CollapsedPanelWidth = 36;
    public const double SplitterSize = 8;
    public const double LeftPanelFloor = 220;
    public const double RightPanelFloor = 270;
    public const double FolderMapFloor = 140;
    public const double TargetsFloor = 96;

    // Room for the name, type, size and share columns: with some to spare, and only just.
    private const double ComfortableResultsWidth = 560;
    private const double SmallestResultsWidth = 500;

    /// <param name="availableWidth">Width shared by both side panels, both splitters and the results.</param>
    /// <param name="preferred">What the user chose.</param>
    /// <param name="keepOpen">
    /// The panel the user opened by hand while the window was too small for it. It stays
    /// open and the other panel gives way.
    /// </param>
    public static SidePanelLayout Arrange(double availableWidth, SidePanelLayout preferred, SidePanel keepOpen)
    {
        var space = availableWidth - 2 * SplitterSize;
        var leftFloor = Math.Min(preferred.LeftWidth, LeftPanelFloor);
        var rightFloor = Math.Min(preferred.RightWidth, RightPanelFloor);
        var leftOpen = !preferred.LeftCollapsed;
        var rightOpen = !preferred.RightCollapsed;

        if (leftOpen && rightOpen)
        {
            var resultsWidth = space - leftFloor - rightFloor;
            if (keepOpen == SidePanel.Right)
            {
                leftOpen = resultsWidth >= SmallestResultsWidth;
            }
            else
            {
                rightOpen = resultsWidth >= ComfortableResultsWidth;
            }
        }

        if (leftOpen && !rightOpen && keepOpen != SidePanel.Left)
        {
            leftOpen = space - CollapsedPanelWidth - leftFloor >= SmallestResultsWidth;
        }
        else if (rightOpen && !leftOpen && keepOpen != SidePanel.Right)
        {
            rightOpen = space - CollapsedPanelWidth - rightFloor >= SmallestResultsWidth;
        }

        var left = leftOpen ? preferred.LeftWidth : CollapsedPanelWidth;
        var right = rightOpen ? preferred.RightWidth : CollapsedPanelWidth;
        var shortfall = ComfortableResultsWidth - (space - left - right);
        if (rightOpen)
        {
            right = Narrow(right, rightFloor, ref shortfall);
        }
        if (leftOpen)
        {
            left = Narrow(left, leftFloor, ref shortfall);
        }

        return new SidePanelLayout(left, !leftOpen, right, !rightOpen);
    }

    /// <summary>Height of the Targets list, leaving the Folder Map below it enough room to be useful.</summary>
    public static double ArrangeTargetsHeight(double availableHeight, double preferredHeight)
        => Math.Max(
            Math.Min(preferredHeight, TargetsFloor),
            Math.Min(preferredHeight, availableHeight - FolderMapFloor));

    private static double Narrow(double width, double floor, ref double shortfall)
    {
        var cut = Math.Clamp(shortfall, 0, width - floor);
        shortfall -= cut;
        return width - cut;
    }
}
