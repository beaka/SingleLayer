using SingleLayer.Core;
using Xunit;

namespace SingleLayer.Core.Tests;

public class ExportTests
{
    [Fact]
    public void PixelsToPdfPoints_Converts200DpiToExact72DpiPhysicalScale()
    {
        // 1 inch = 200 internal pixels = 72 PDF points
        double oneInchPx = Size.Inches(1.0).ToPixels();
        double pts = PdfExportOptions.PixelsToPdfPoints(oneInchPx);

        Assert.Equal(72.0, pts, precision: 4);
    }

    [Fact]
    public void CalculatePageSize_IncludesExactBoardDimensionsAndMargins()
    {
        // 25.4mm (1 inch = 72pt) x 50.8mm (2 inches = 144pt) with 25.4mm (72pt) margins
        var board = new BoardBaseComponent("Test", Size.Mm(25.4), Size.Mm(50.8), BoardMaterial.CopperCladSingleSided);

        var (pageW, pageH, marginPts) = PdfExportOptions.CalculatePageSize(board, marginMm: 25.4);

        Assert.Equal(72.0, marginPts, precision: 3);
        Assert.Equal(216.0, pageW, precision: 3); // 72 + 72 + 72
        Assert.Equal(288.0, pageH, precision: 3); // 144 + 72 + 72
    }
}
