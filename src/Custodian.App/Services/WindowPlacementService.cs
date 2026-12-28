using System.Windows;
using Custodian.Platform.Windows.Services;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using WinForms = System.Windows.Forms;

namespace Custodian.App.Services;

/// <summary>Restores the main window's saved bounds, fitted to the screens that are connected now.</summary>
internal static class WindowPlacementService
{
    private const double SmallestSavedSize = 400;

    public static void Restore(Window window, UiSettings settings)
    {
        var size = new Size(
            settings.WindowWidth > SmallestSavedSize ? settings.WindowWidth : window.Width,
            settings.WindowHeight > SmallestSavedSize ? settings.WindowHeight : window.Height);
        Point? position = double.IsNaN(settings.WindowLeft) || double.IsNaN(settings.WindowTop)
            ? null
            : new Point(settings.WindowLeft, settings.WindowTop);

        var bounds = WindowPlacementPolicy.Fit(size, position, GetWorkAreas());
        window.Width = bounds.Width;
        window.Height = bounds.Height;
        window.Left = bounds.Left;
        window.Top = bounds.Top;

        if (settings.WindowMaximized)
        {
            window.WindowState = WindowState.Maximized;
        }
    }

    private static List<Rect> GetWorkAreas()
    {
        // Screen reports pixels and WPF uses device-independent units. The app is
        // system-DPI aware, so one scale applies to every screen.
        var primary = WinForms.Screen.PrimaryScreen;
        var scale = primary is null ? 1 : primary.Bounds.Width / SystemParameters.PrimaryScreenWidth;
        return WinForms.Screen.AllScreens
            .OrderByDescending(screen => screen.Primary)
            .Select(screen => new Rect(
                screen.WorkingArea.Left / scale,
                screen.WorkingArea.Top / scale,
                screen.WorkingArea.Width / scale,
                screen.WorkingArea.Height / scale))
            .ToList();
    }
}
