using Cairo;
using SingleLayer.Core;

namespace SingleLayer.Gtk;

public sealed class CairoGraphicsAdapter(Context cr) : IGraphicsContext
{
    public void SetColor(RgbColor c) => cr.SetSourceRgba(c.R, c.G, c.B, c.A);

    public void SetLineWidth(double widthPixels)
    {
        cr.LineWidth = widthPixels;
        cr.LineCap = LineCap.Round;
    }

    public void DrawLine(Point2D start, Point2D end)
    {
        cr.MoveTo(start.X, start.Y);
        cr.LineTo(end.X, end.Y);
        cr.Stroke();
    }

    public void DrawRect(double x, double y, double width, double height, bool fill)
    {
        cr.Rectangle(x, y, width, height);
        if (fill) cr.Fill(); else cr.Stroke();
    }

    public void DrawCircle(Point2D center, double radius, bool fill)
    {
        cr.Arc(center.X, center.Y, radius, 0, Math.PI * 2);
        if (fill) cr.Fill(); else cr.Stroke();
    }
    
        public void DrawText(Point2D position, string text, double fontSizePixels, int rotationQuarterTurns = 0)
    {
        if (string.IsNullOrEmpty(text)) return;

        cr.Save();
        cr.Translate(position.X, position.Y);
        if (rotationQuarterTurns != 0)
            cr.Rotate((rotationQuarterTurns % 4) * (Math.PI / 2.0));

        cr.SelectFontFace("Sans", FontSlant.Normal, FontWeight.Bold);
        cr.SetFontSize(fontSizePixels);
        cr.MoveTo(0, 0);
        cr.ShowText(text);
        cr.Restore();
    }

}
