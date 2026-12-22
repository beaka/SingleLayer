using System.Runtime.InteropServices;
using Cairo;
using Cairo.Internal;
using SingleLayer.Core;

namespace SingleLayer.Gtk;

public static class PdfBoardExporter
{
    [DllImport("libcairo.so.2", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    private static extern IntPtr cairo_pdf_surface_create(string filename, double widthInPoints, double heightInPoints);

    [DllImport("libcairo.so.2", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr cairo_create(IntPtr surface);

    [DllImport("libcairo.so.2", CallingConvention = CallingConvention.Cdecl)]
    private static extern void cairo_surface_finish(IntPtr surface);

    [DllImport("libcairo.so.2", CallingConvention = CallingConvention.Cdecl)]
    private static extern void cairo_surface_destroy(IntPtr surface);

    public static void ExportToPdf(Project project, string filePath, PdfExportOptions options)
    {
        var board = project.Components.OfType<BoardBaseComponent>().FirstOrDefault()
                    ?? new BoardBaseComponent("Default", Size.Mm(100), Size.Mm(80), BoardMaterial.CopperCladSingleSided);

        var (pageW, pageH, marginPts) = PdfExportOptions.CalculatePageSize(board, options.MarginMm);

        IntPtr surfacePtr = cairo_pdf_surface_create(filePath, pageW, pageH);
        IntPtr crPtr = cairo_create(surfacePtr);

        try
        {
            using var cr = new Cairo.Context(new Cairo.Internal.ContextOwnedHandle(crPtr));


            // White paper background
            cr.SetSourceRgb(1, 1, 1);
            cr.Paint();

            cr.Translate(marginPts, marginPts);

            // Scale from internal 200 DPI pixels to exact 72 DPI PDF points (1:1 physical size)
            double scale = PdfExportOptions.PdfPointsPerInch / Size.InternalDpi;
            cr.Scale(scale, scale);

            double boardOriginX = Math.Min(board.ControlPoints[0].X, board.ControlPoints[1].X);
            double boardOriginY = Math.Min(board.ControlPoints[0].Y, board.ControlPoints[1].Y);
            double boardWidthPx = board.Width.ToPixels();

            if (options.MirrorHorizontal)
            {
                cr.Translate(boardWidthPx, 0);
                cr.Scale(-1.0, 1.0);
            }

            cr.Translate(-boardOriginX, -boardOriginY);

            var gfx = new CairoGraphicsAdapter(cr);
            var ordered = project.GetRenderOrderedComponents().ToList();
            foreach (var comp in ordered)
            {
                comp.Draw(gfx, isSelected: false, etchMaskMode: options.CopperOnlyEtchMode);
            }
            foreach (var comp in ordered)
            {
                comp.DrawDrillHoles(gfx, etchMaskMode: options.CopperOnlyEtchMode);
            }

        }
        finally
        {
            cairo_surface_finish(surfacePtr);
            cairo_surface_destroy(surfacePtr);
        }
    }
}
