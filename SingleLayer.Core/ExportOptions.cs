namespace SingleLayer.Core;

public sealed record PdfExportOptions(
    bool CopperOnlyEtchMode = true,
    bool MirrorHorizontal = true,
    double MarginMm = 10.0)
{
    public const double PdfPointsPerInch = 72.0;

    /// <summary>
    /// Converts internal 200 DPI pixels to 72 DPI PDF points (0.36x).
    /// </summary>
    public static double PixelsToPdfPoints(double internalPixels) =>
        internalPixels * (PdfPointsPerInch / Size.InternalDpi);

    public static (double PageWidthPts, double PageHeightPts, double MarginPts) CalculatePageSize(
        BoardBaseComponent board, double marginMm)
    {
        double boardWPts = PixelsToPdfPoints(board.Width.ToPixels());
        double boardHPts = PixelsToPdfPoints(board.Height.ToPixels());
        double marginPts = PixelsToPdfPoints(Size.Mm(marginMm).ToPixels());

        return (boardWPts + marginPts * 2.0, boardHPts + marginPts * 2.0, marginPts);
    }
}
