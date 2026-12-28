using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Custodian.App.Controls;
using Custodian.App.Services;

namespace Custodian.Tests;

public sealed class WorkspaceLayoutControllerTests
{
    private static readonly SidePanelLayout Saved = new(320, false, 350, false);

    [Fact]
    public void SmallWindowDoesNotChangeTheSavedLayout()
    {
        RunInSta(() =>
        {
            var workspace = new Workspace();
            workspace.Controller.Restore(Saved);

            workspace.Resize(1024, 700);

            Assert.Equal(Visibility.Collapsed, workspace.Parts.RightPanel.Visibility);
            Assert.Equal(Visibility.Visible, workspace.Parts.RightTab.Visibility);
            Assert.Equal(Saved, workspace.Controller.Preferred);
            Assert.Equal(0, workspace.PreferenceChanges);

            workspace.Resize(1920, 1000);

            Assert.Equal(Visibility.Visible, workspace.Parts.RightPanel.Visibility);
            Assert.Equal(350, workspace.Parts.RightColumn.Width.Value);
            Assert.Equal(320, workspace.Parts.LeftColumn.Width.Value);
        });
    }

    [Fact]
    public void DraggingASplitterSavesTheNewWidth()
    {
        RunInSta(() =>
        {
            var workspace = new Workspace();
            workspace.Controller.Restore(Saved);
            workspace.Resize(1920, 1000);

            workspace.Parts.LeftColumn.Width = new GridLength(400);

            Assert.Equal(400, workspace.Controller.Preferred.LeftWidth);
            Assert.Equal(1, workspace.PreferenceChanges);
        });
    }

    [Fact]
    public void PanelOpenedInASmallWindowClosesAgainWithoutHidingItOnALargeScreen()
    {
        RunInSta(() =>
        {
            var workspace = new Workspace();
            workspace.Controller.Restore(Saved);
            workspace.Resize(800, 560);

            workspace.Controller.Expand(SidePanel.Right);
            Assert.Equal(Visibility.Visible, workspace.Parts.RightPanel.Visibility);
            Assert.Equal(Visibility.Collapsed, workspace.Parts.LeftPanel.Visibility);

            workspace.Controller.Collapse(SidePanel.Right);
            Assert.Equal(Visibility.Collapsed, workspace.Parts.RightPanel.Visibility);
            Assert.False(workspace.Controller.Preferred.RightCollapsed);
        });
    }

    [Fact]
    public void PanelCollapsedInALargeWindowStaysCollapsed()
    {
        RunInSta(() =>
        {
            var workspace = new Workspace();
            workspace.Controller.Restore(Saved);
            workspace.Resize(1920, 1000);

            workspace.Controller.Collapse(SidePanel.Left);

            Assert.True(workspace.Controller.Preferred.LeftCollapsed);
            Assert.Equal(320, workspace.Controller.Preferred.LeftWidth);
            Assert.Equal(WorkspaceLayoutPolicy.CollapsedPanelWidth, workspace.Parts.LeftColumn.Width.Value);

            workspace.Controller.Expand(SidePanel.Left);

            Assert.False(workspace.Controller.Preferred.LeftCollapsed);
            Assert.Equal(320, workspace.Parts.LeftColumn.Width.Value);
        });
    }

    [Theory]
    [InlineData(60, true)]
    [InlineData(600, false)]
    public void FullTextIsOfferedOnlyWhenItIsCutOff(double width, bool expected)
    {
        RunInSta(() =>
        {
            var text = new TextBlock
            {
                Text = "Microsoft System Center Configuration Cache",
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            text.Measure(new Size(width, 30));
            text.Arrange(new Rect(0, 0, width, 30));

            Assert.Equal(expected, TrimmedTextToolTip.IsTrimmed(text));
        });
    }

    private sealed class Workspace
    {
        private readonly Grid _root = new();

        public Workspace()
        {
            var columns = new Grid();
            var left = new ColumnDefinition { Width = new GridLength(320) };
            var right = new ColumnDefinition { Width = new GridLength(350) };
            columns.ColumnDefinitions.Add(left);
            columns.ColumnDefinitions.Add(new ColumnDefinition());
            columns.ColumnDefinitions.Add(right);

            var rows = new Grid();
            var header = new RowDefinition { Height = GridLength.Auto };
            var targets = new RowDefinition { Height = new GridLength(260) };
            rows.RowDefinitions.Add(header);
            rows.RowDefinitions.Add(targets);
            rows.RowDefinitions.Add(new RowDefinition());

            _root.Children.Add(columns);
            _root.Children.Add(rows);
            Parts = new WorkspaceLayoutParts
            {
                Root = _root,
                LeftColumn = left,
                LeftPanel = new Border(),
                LeftTab = new Border(),
                LeftSplitter = new GridSplitter(),
                RightColumn = right,
                RightPanel = new Border(),
                RightTab = new Border(),
                RightSplitter = new GridSplitter(),
                LeftRows = rows,
                LeftHeaderRow = header,
                TargetsRow = targets
            };
            Controller = new WorkspaceLayoutController(Parts, new WorkspaceLayoutState(), () => PreferenceChanges++);
        }

        public WorkspaceLayoutParts Parts { get; }

        public WorkspaceLayoutController Controller { get; }

        public int PreferenceChanges { get; private set; }

        public void Resize(double width, double height)
        {
            var size = new Size(width, height);
            _root.Measure(size);
            _root.Arrange(new Rect(size));
            _root.UpdateLayout();
        }
    }

    private static void RunInSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
