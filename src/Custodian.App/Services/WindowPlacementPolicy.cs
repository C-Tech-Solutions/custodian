using System.Windows;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace Custodian.App.Services;

/// <summary>
/// Decides where the main window opens, so a size or position saved on one screen still
/// fits when Custodian starts on a smaller one. All values are device-independent units.
/// </summary>
internal static class WindowPlacementPolicy
{
    // Windows draws an invisible resize border around a window, so one that sits flush
    // against a screen edge reports bounds slightly past it.
    private const double EdgeTolerance = 8;

    /// <param name="size">The wanted window size.</param>
    /// <param name="position">The saved top-left corner, or null when there is none.</param>
    /// <param name="workAreas">Each screen's area without its taskbar, primary screen first.</param>
    public static Rect Fit(Size size, Point? position, IReadOnlyList<Rect> workAreas)
    {
        if (workAreas.Count == 0)
        {
            return new Rect(position ?? new Point(0, 0), size);
        }

        if (position is not { } corner)
        {
            return Center(size, workAreas[0]);
        }

        var wanted = new Rect(corner, size);
        if (IsFullyVisible(wanted, workAreas))
        {
            return wanted;
        }

        var area = workAreas.MaxBy(candidate => OverlapArea(wanted, candidate));
        if (OverlapArea(wanted, area) <= 0)
        {
            return Center(size, workAreas[0]);
        }

        var width = Math.Min(size.Width, area.Width);
        var height = Math.Min(size.Height, area.Height);
        return new Rect(
            Math.Clamp(corner.X, area.Left, area.Right - width),
            Math.Clamp(corner.Y, area.Top, area.Bottom - height),
            width,
            height);
    }

    private static Rect Center(Size size, Rect area)
    {
        var width = Math.Min(size.Width, area.Width);
        var height = Math.Min(size.Height, area.Height);
        return new Rect(
            area.Left + (area.Width - width) / 2,
            area.Top + (area.Height - height) / 2,
            width,
            height);
    }

    // Adding up the overlaps lets a window span two screens without being moved.
    private static bool IsFullyVisible(Rect window, IReadOnlyList<Rect> workAreas)
    {
        var inner = window;
        inner.Inflate(
            -Math.Min(EdgeTolerance, window.Width / 2),
            -Math.Min(EdgeTolerance, window.Height / 2));
        return workAreas.Sum(area => OverlapArea(inner, area)) >= inner.Width * inner.Height - 1;
    }

    private static double OverlapArea(Rect window, Rect area)
    {
        var overlap = Rect.Intersect(window, area);
        return overlap.IsEmpty ? 0 : overlap.Width * overlap.Height;
    }
}
