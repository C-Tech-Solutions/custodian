using System.Windows;
using System.Windows.Interop;
using Custodian.Platform.Windows.Services;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using WinForms = System.Windows.Forms;

namespace Custodian.App.Services;

/// <summary>Fits windows to the screens that are connected now.</summary>
internal static class WindowPlacementService
{
    private const double SmallestSavedSize = 400;

    /// <summary>Restores the main window's saved bounds, adjusted to fit.</summary>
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

    /// <summary>The area without the taskbar on the screen that shows most of <paramref name="window"/>.</summary>
    public static Rect GetWorkArea(Window window)
        => ToWorkArea(WinForms.Screen.FromHandle(new WindowInteropHelper(window).Handle));

    private static List<Rect> GetWorkAreas()
        => WinForms.Screen.AllScreens
            .OrderByDescending(screen => screen.Primary)
            .Select(ToWorkArea)
            .ToList();

    private static Rect ToWorkArea(WinForms.Screen screen)
    {
        // Screen reports pixels and WPF uses device-independent units. The app is
        // system-DPI aware, so one scale applies to every screen.
        var primary = WinForms.Screen.PrimaryScreen;
        var scale = primary is null ? 1 : primary.Bounds.Width / SystemParameters.PrimaryScreenWidth;
        return new Rect(
            screen.WorkingArea.Left / scale,
            screen.WorkingArea.Top / scale,
            screen.WorkingArea.Width / scale,
            screen.WorkingArea.Height / scale);
    }
}
