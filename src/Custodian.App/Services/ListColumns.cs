using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ListView = System.Windows.Controls.ListView;

namespace Custodian.App.Services;

/// <summary>
/// Column widths shared by a list's header row and its item rows. Long text columns narrow
/// with the list, so the columns people sort by stay in view on a small screen.
/// </summary>
public abstract class ListColumns : INotifyPropertyChanged
{
    /// <summary>Each column except the icon has a 4-unit margin on both sides.</summary>
    protected const double Gap = 8;
    public const double IconWidth = 36;
    private const double SmallestFittedPath = 200;

    public event PropertyChangedEventHandler? PropertyChanged;

    public abstract void Fit(double listWidth);

    protected void NotifyAll() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));

    /// <summary>
    /// The path column fills what is left of the list. When that is too little to be useful,
    /// it gets its full width and the list scrolls sideways.
    /// </summary>
    protected static double FitPath(double listWidth, double otherColumns, double fullWidth)
    {
        var remaining = Math.Floor(listWidth - otherColumns - Gap);
        return remaining >= SmallestFittedPath ? remaining : fullWidth;
    }
}

public sealed class ResultsColumns : ListColumns
{
    public const double KindWidth = 64;
    public const double SizeWidth = 92;
    public const double ShareWidth = 130;
    public const double AllocatedWidth = 92;
    public const double FilesWidth = 68;
    public const double FoldersWidth = 72;

    private const double MinNameWidth = 130;
    private const double MaxNameWidth = 300;
    private const double FullPathWidth = 320;
    private const double KeptInView = IconWidth + KindWidth + SizeWidth + ShareWidth + 3 * Gap;
    private const double AllButNameAndPath = KeptInView + AllocatedWidth + FilesWidth + FoldersWidth + 3 * Gap;

    public double NameWidth { get; private set; } = MaxNameWidth;
    public double PathWidth { get; private set; } = FullPathWidth;

    public override void Fit(double listWidth)
    {
        NameWidth = Math.Clamp(Math.Floor(listWidth - KeptInView - Gap), MinNameWidth, MaxNameWidth);
        PathWidth = FitPath(listWidth, AllButNameAndPath + NameWidth + Gap, FullPathWidth);
        NotifyAll();
    }
}

public sealed class RecycleBinColumns : ListColumns
{
    public const double DateWidth = 150;
    public const double SizeWidth = 92;
    public const double TypeWidth = 160;

    private const double MinNameWidth = 150;
    private const double MaxNameWidth = 260;
    private const double MinLocationWidth = 150;
    private const double MaxLocationWidth = 300;
    private const double FullPathWidth = 340;
    private const double KeptInView = IconWidth + DateWidth + SizeWidth + 2 * Gap;

    public double NameWidth { get; private set; } = MaxNameWidth;
    public double LocationWidth { get; private set; } = MaxLocationWidth;
    public double PathWidth { get; private set; } = FullPathWidth;

    public override void Fit(double listWidth)
    {
        var shared = listWidth - KeptInView - 2 * Gap;
        NameWidth = Math.Clamp(
            Math.Floor(shared * MaxNameWidth / (MaxNameWidth + MaxLocationWidth)), MinNameWidth, MaxNameWidth);
        LocationWidth = Math.Clamp(Math.Floor(shared - NameWidth), MinLocationWidth, MaxLocationWidth);
        PathWidth = FitPath(
            listWidth, KeptInView + TypeWidth + NameWidth + LocationWidth + 3 * Gap, FullPathWidth);
        NotifyAll();
    }
}

/// <summary>Keeps a list's separate header row lined up with its item rows.</summary>
internal static class ListHeaderSync
{
    public static void Attach(ListView list, FrameworkElement header, ListColumns columns)
    {
        var offset = new TranslateTransform();
        header.RenderTransform = offset;
        list.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) =>
        {
            offset.X = -e.HorizontalOffset;
            if (e.ViewportWidthChange != 0)
            {
                columns.Fit(e.ViewportWidth);
            }
        }));
    }
}
