namespace SingleLayer.Core;

public readonly record struct RgbColor(double R, double G, double B, double A = 1.0)
{
    public static readonly RgbColor Fr4Green = new(0.11, 0.28, 0.16);
    public static readonly RgbColor VeroboardTan = new(0.76, 0.62, 0.38);
    public static readonly RgbColor Copper = new(0.85, 0.55, 0.25);
    public static readonly RgbColor JumperRed = new(0.85, 0.18, 0.18);
    public static readonly RgbColor DrillHole = new(0.08, 0.12, 0.09);
    public static readonly RgbColor SelectionCyan = new(0.20, 0.85, 0.95);
}

public interface IGraphicsContext
{
    void SetColor(RgbColor color);
    void SetLineWidth(double widthPixels);
    void DrawLine(Point2D start, Point2D end);
    void DrawRect(double x, double y, double width, double height, bool fill);
    void DrawCircle(Point2D center, double radius, bool fill);
    void DrawText(Point2D position, string text, double fontSizePixels, int rotationQuarterTurns = 0);
}
