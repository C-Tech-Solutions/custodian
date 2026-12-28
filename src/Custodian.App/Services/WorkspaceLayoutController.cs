using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace Custodian.App.Services;

/// <summary>The parts of the main window that <see cref="WorkspaceLayoutController"/> sizes.</summary>
internal sealed record WorkspaceLayoutParts
{
    public required FrameworkElement Root { get; init; }
    public required ColumnDefinition LeftColumn { get; init; }
    public required UIElement LeftPanel { get; init; }
    public required UIElement LeftTab { get; init; }
    public required UIElement LeftSplitter { get; init; }
    public required ColumnDefinition RightColumn { get; init; }
    public required UIElement RightPanel { get; init; }
    public required UIElement RightTab { get; init; }
    public required UIElement RightSplitter { get; init; }
    public required FrameworkElement LeftRows { get; init; }
    public required RowDefinition LeftHeaderRow { get; init; }
    public required RowDefinition TargetsRow { get; init; }
}

/// <summary>
/// Refits the main window's panels whenever its size changes. The sizes the user picked are
/// kept apart from the sizes on screen, so a visit to a small screen doesn't change the
/// layout they get back on a large one.
/// </summary>
internal sealed class WorkspaceLayoutController
{
    private const double RightPanelMinWidth = 200;

    private readonly WorkspaceLayoutParts _parts;
    private readonly WorkspaceLayoutState _state;
    private readonly Action _preferencesChanged;
    private SidePanelLayout _preferred;
    private double _preferredTargetsHeight;
    private SidePanelLayout _arranged;
    private SidePanelLayout _arrangedFrom;
    private double _arrangedTargetsHeight;
    private double _arrangedFromTargetsHeight;
    private SidePanel _keepOpen;
    private bool _applying;

    public WorkspaceLayoutController(
        WorkspaceLayoutParts parts,
        WorkspaceLayoutState state,
        Action preferencesChanged)
    {
        _parts = parts;
        _state = state;
        _preferencesChanged = preferencesChanged;
        _preferred = new SidePanelLayout(parts.LeftColumn.Width.Value, false, parts.RightColumn.Width.Value, false);
        _preferredTargetsHeight = parts.TargetsRow.Height.Value;
        _arranged = _arrangedFrom = _preferred;
        _arrangedTargetsHeight = _arrangedFromTargetsHeight = _preferredTargetsHeight;

        parts.Root.SizeChanged += (_, _) => ArrangePanels();
        parts.LeftRows.SizeChanged += (_, _) => ArrangeTargets();

        // Outside Apply, only a splitter changes these, by mouse or by arrow keys.
        WatchSplitter(parts.LeftColumn, ColumnDefinition.WidthProperty, () =>
        {
            var width = parts.LeftColumn.Width.Value;
            _preferred = _preferred with { LeftWidth = ChosenSize(width, _arranged.LeftWidth, _arrangedFrom.LeftWidth) };
            _state.UpdateLeftPanelWidth(width);
        });
        WatchSplitter(parts.RightColumn, ColumnDefinition.WidthProperty, () => _preferred = _preferred with
        {
            RightWidth = ChosenSize(parts.RightColumn.Width.Value, _arranged.RightWidth, _arrangedFrom.RightWidth)
        });
        WatchSplitter(parts.TargetsRow, RowDefinition.HeightProperty, () => _preferredTargetsHeight =
            ChosenSize(parts.TargetsRow.Height.Value, _arrangedTargetsHeight, _arrangedFromTargetsHeight));
    }

    /// <summary>The layout to save: what the user chose, not what the current window size allows.</summary>
    public SidePanelLayout Preferred => _preferred;

    public void Restore(SidePanelLayout saved)
    {
        _preferred = saved with
        {
            LeftWidth = Math.Max(saved.LeftWidth, WorkspaceLayoutPolicy.LeftPanelFloor),
            RightWidth = Math.Max(saved.RightWidth, RightPanelMinWidth)
        };
        _keepOpen = SidePanel.None;
        ArrangePanels();
    }

    public void Expand(SidePanel panel)
    {
        SetPreferredCollapsed(panel, false);
        _keepOpen = SidePanel.None;
        if (IsCollapsed(Arrange(), panel))
        {
            _keepOpen = panel;
        }

        ArrangePanels();
        _preferencesChanged();
    }

    public void Collapse(SidePanel panel)
    {
        // Closing a panel that only fits because it was opened by hand goes back to the
        // automatic layout. It isn't a wish to hide the panel on a large screen too.
        _keepOpen = SidePanel.None;
        if (!IsCollapsed(Arrange(), panel))
        {
            SetPreferredCollapsed(panel, true);
        }

        ArrangePanels();
        _preferencesChanged();
    }

    // Cancelling a drag, with Escape or by switching away, puts back the size the panel was
    // arranged at. That size can be an automatic one, so it doesn't replace the user's own.
    private static double ChosenSize(double current, double arranged, double arrangedFrom)
        => current == arranged ? arrangedFrom : current;

    private static bool IsCollapsed(SidePanelLayout layout, SidePanel panel)
        => panel == SidePanel.Left ? layout.LeftCollapsed : layout.RightCollapsed;

    private void SetPreferredCollapsed(SidePanel panel, bool collapsed)
        => _preferred = panel == SidePanel.Left
            ? _preferred with { LeftCollapsed = collapsed }
            : _preferred with { RightCollapsed = collapsed };

    private SidePanelLayout Arrange()
    {
        var margin = _state.WorkspaceMargin;
        return WorkspaceLayoutPolicy.Arrange(
            _parts.Root.ActualWidth - margin.Left - margin.Right,
            _preferred,
            _keepOpen);
    }

    private void ArrangePanels()
    {
        if (_parts.Root.ActualWidth <= 0)
        {
            return;
        }

        _state.UpdateWindowSize(_parts.Root.ActualWidth, _parts.Root.ActualHeight);
        var layout = Arrange();
        _arranged = layout;
        _arrangedFrom = _preferred;
        Apply(() =>
        {
            ShowPanel(_parts.LeftColumn, _parts.LeftPanel, _parts.LeftTab, _parts.LeftSplitter,
                layout.LeftWidth, WorkspaceLayoutPolicy.LeftPanelFloor, layout.LeftCollapsed);
            ShowPanel(_parts.RightColumn, _parts.RightPanel, _parts.RightTab, _parts.RightSplitter,
                layout.RightWidth, RightPanelMinWidth, layout.RightCollapsed);
        });
        _state.UpdateLeftPanelWidth(layout.LeftWidth);
    }

    private void ArrangeTargets()
    {
        var available = _parts.LeftRows.ActualHeight
            - _parts.LeftHeaderRow.ActualHeight
            - WorkspaceLayoutPolicy.SplitterSize;
        var height = WorkspaceLayoutPolicy.ArrangeTargetsHeight(available, _preferredTargetsHeight);
        _arrangedTargetsHeight = height;
        _arrangedFromTargetsHeight = _preferredTargetsHeight;
        Apply(() => _parts.TargetsRow.Height = new GridLength(height));
    }

    private static void ShowPanel(
        ColumnDefinition column,
        UIElement panel,
        UIElement tab,
        UIElement splitter,
        double width,
        double minWidth,
        bool collapsed)
    {
        panel.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        tab.Visibility = collapsed ? Visibility.Visible : Visibility.Collapsed;
        splitter.IsEnabled = !collapsed;
        column.MinWidth = collapsed ? 0 : minWidth;
        column.Width = new GridLength(width);
    }

    private void Apply(Action change)
    {
        _applying = true;
        try
        {
            change();
        }
        finally
        {
            _applying = false;
        }
    }

    private void WatchSplitter(DefinitionBase definition, DependencyProperty property, Action remember)
        => DependencyPropertyDescriptor.FromProperty(property, definition.GetType())
            .AddValueChanged(definition, (_, _) =>
            {
                if (!_applying)
                {
                    remember();
                    _preferencesChanged();
                }
            });
}
