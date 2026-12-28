using Custodian.App.Services;

namespace Custodian.Tests;

public sealed class ListColumnsTests
{
    [Theory]
    [InlineData(486, 132)]
    [InlineData(620, 266)]
    [InlineData(900, 300)]
    public void ResultsNameNarrowsSoTheShareColumnStaysInView(double listWidth, double expectedName)
    {
        var columns = new ResultsColumns();

        columns.Fit(listWidth);

        Assert.Equal(expectedName, columns.NameWidth);
        var shareRightEdge = ListColumns.IconWidth + columns.NameWidth + ResultsColumns.KindWidth
            + ResultsColumns.SizeWidth + ResultsColumns.ShareWidth + 4 * 8;
        Assert.True(shareRightEdge <= listWidth);
    }

    [Fact]
    public void ResultsPathFillsAWideList()
    {
        var columns = new ResultsColumns();

        columns.Fit(1848);

        var total = ListColumns.IconWidth + columns.NameWidth + ResultsColumns.KindWidth + ResultsColumns.SizeWidth
            + ResultsColumns.ShareWidth + ResultsColumns.AllocatedWidth + ResultsColumns.FilesWidth
            + ResultsColumns.FoldersWidth + columns.PathWidth + 8 * 8;
        Assert.Equal(1848, total);
    }

    [Fact]
    public void ResultsPathKeepsItsFullWidthWhenTheListHasToScroll()
    {
        var columns = new ResultsColumns();

        columns.Fit(620);

        Assert.Equal(320, columns.PathWidth);
    }

    [Fact]
    public void RecycleBinKeepsDateAndSizeInView()
    {
        var columns = new RecycleBinColumns();

        columns.Fit(620);

        var sizeRightEdge = ListColumns.IconWidth + columns.NameWidth + columns.LocationWidth
            + RecycleBinColumns.DateWidth + RecycleBinColumns.SizeWidth + 4 * 8;
        Assert.True(sizeRightEdge <= 620, $"The size column ended at {sizeRightEdge}.");
    }

    [Fact]
    public void RecycleBinColumnsHaveTheirFullWidthInAWideList()
    {
        var columns = new RecycleBinColumns();

        columns.Fit(1800);

        Assert.Equal(260, columns.NameWidth);
        Assert.Equal(300, columns.LocationWidth);
    }
}
