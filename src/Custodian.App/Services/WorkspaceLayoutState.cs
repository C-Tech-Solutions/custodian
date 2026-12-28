using System.ComponentModel;
using System.Windows;

namespace Custodian.App.Services;

/// <summary>
/// Spacing and optional items that depend on the window size. MainWindow.xaml binds to it,
/// and <see cref="WorkspaceLayoutController"/> keeps it current.
/// </summary>
public sealed class WorkspaceLayoutState : INotifyPropertyChanged
{
    private const double AppNameMinWidth = 1180;
    private const double FullToolbarMinWidth = 960;
    private const double RoomyMinHeight = 680;
    private const double FullTargetsHeaderMinWidth = 270;

    private bool _showAppName = true;
    private bool _isNarrow;
    private bool _isShort;
    private bool _isLeftPanelTight;

    public event PropertyChangedEventHandler? PropertyChanged;

    public Visibility AppNameVisibility => VisibleWhen(_showAppName);
    public Visibility ThemeMenuVisibility => VisibleWhen(!_isNarrow);
    public Visibility ViewThemeMenuVisibility => VisibleWhen(_isNarrow);
    public Visibility EngineTextVisibility => VisibleWhen(!_isNarrow);
    public Visibility FolderMapHintVisibility => VisibleWhen(!_isShort);
    public Visibility RefreshTextVisibility => VisibleWhen(!_isLeftPanelTight);
    public Visibility RefreshIconVisibility => VisibleWhen(_isLeftPanelTight);

    public double ModeBoxWidth => _isNarrow ? 100 : 118;
    public Thickness WorkspaceMargin => new(IsCompact ? 8 : 12);
    public Thickness ToolbarPadding => Bar(compact: 6, roomy: 10);
    public Thickness BannerPadding => Bar(compact: 4, roomy: 8);
    public Thickness FolderHeaderPadding => Bar(compact: 4, roomy: 8);
    public Thickness ResultsToolbarPadding => Bar(compact: 4, roomy: 7);
    public Thickness SelectionBarPadding => Bar(compact: 4, roomy: 6);
    public Thickness RecycleBinHeaderPadding => Bar(compact: 6, roomy: 12);

    private bool IsCompact => !_showAppName || _isShort;

    internal void UpdateWindowSize(double width, double height)
    {
        var showAppName = width >= AppNameMinWidth;
        var isNarrow = width < FullToolbarMinWidth;
        var isShort = height < RoomyMinHeight;
        if ((showAppName, isNarrow, isShort) == (_showAppName, _isNarrow, _isShort))
        {
            return;
        }

        (_showAppName, _isNarrow, _isShort) = (showAppName, isNarrow, isShort);
        NotifyAll();
    }

    internal void UpdateLeftPanelWidth(double width)
    {
        var isTight = width < FullTargetsHeaderMinWidth;
        if (isTight != _isLeftPanelTight)
        {
            _isLeftPanelTight = isTight;
            NotifyAll();
        }
    }

    private Thickness Bar(double compact, double roomy)
    {
        var horizontal = IsCompact ? 10 : 14;
        var vertical = _isShort ? compact : roomy;
        return new Thickness(horizontal, vertical, horizontal, vertical);
    }

    private static Visibility VisibleWhen(bool condition)
        => condition ? Visibility.Visible : Visibility.Collapsed;

    // A null name refreshes every binding to this object.
    private void NotifyAll() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}
