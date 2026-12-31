namespace SingleLayer.Core;

public interface ISingleLayerComponent
{
    Guid Id { get; }
    string Name { get; set; }
    ComponentLayer Layer { get; }
    IReadOnlyList<Point2D> ControlPoints { get; }
    void MoveControlPoint(int index, Point2D newPosition);
    void Rotate90() { }
    void Draw(IGraphicsContext gfx, bool isSelected, bool etchMaskMode = false, bool hideTopBodies = false);
    void DrawDrillHoles(IGraphicsContext gfx, bool etchMaskMode = false) { }
    bool HitTest(Point2D point, double tolerancePixels = 10.0);
    ISingleLayerComponent Clone();
}

public sealed class BoardBaseComponent(string name, Size width, Size height, BoardMaterial material) : ISingleLayerComponent
{
    public Guid Id { get; } = Guid.NewGuid();
    public string Name { get; set; } = name;
    public ComponentLayer Layer => ComponentLayer.Board;
    public Size Width { get; set; } = width;
    public Size Height { get; set; } = height;
    public BoardMaterial Material { get; } = material;
    //bool hideTopBodies = false;

    private Point2D[] _points = [new(0, 0), new(width.ToPixels(), height.ToPixels())];
    public IReadOnlyList<Point2D> ControlPoints => _points;

    public void MoveControlPoint(int index, Point2D newPosition)
    {
        _points[index] = newPosition;
        Width = Size.FromPixels(Math.Abs(_points[1].X - _points[0].X), Width.Unit);
        Height = Size.FromPixels(Math.Abs(_points[1].Y - _points[0].Y), Height.Unit);
    }

        public void Draw(IGraphicsContext gfx, bool isSelected, bool etchMaskMode = false, bool hideTopBodies = false)
    {
        double x = Math.Min(_points[0].X, _points[1].X);
        double y = Math.Min(_points[0].Y, _points[1].Y);
        double w = Math.Abs(_points[1].X - _points[0].X);
        double h = Math.Abs(_points[1].Y - _points[0].Y);

        if (etchMaskMode)
        {
            gfx.SetColor(new RgbColor(0, 0, 0));
            gfx.SetLineWidth(2.0);
            gfx.DrawRect(x, y, w, h, fill: false);
            return;
        }

        gfx.SetColor(Material == BoardMaterial.Stripboard ? RgbColor.VeroboardTan : RgbColor.Fr4Green);
        gfx.DrawRect(x, y, w, h, fill: true);

        if (Material == BoardMaterial.Stripboard)
        {
            double pitch = Size.Inches(0.1).ToPixels(); // 20px (2.54mm)
            double holeRadius = Size.Mm(0.95).ToPixels() / 2.0;

            // 1. Horizontal copper strips aligned to 0.1" grid rows
            gfx.SetColor(RgbColor.Copper);
            gfx.SetLineWidth(14.0);
            for (double stripY = y + pitch; stripY <= y + h - pitch; stripY += pitch)
            {
                gfx.DrawLine(new Point2D(x + pitch * 0.5, stripY), new Point2D(x + w - pitch * 0.5, stripY));
            }

            // 2. 0.1" matrix of pre-drilled Veroboard holes along every strip
            gfx.SetColor(RgbColor.DrillHole);
            for (double stripY = y + pitch; stripY <= y + h - pitch; stripY += pitch)
            {
                for (double holeX = x + pitch; holeX <= x + w - pitch; holeX += pitch)
                {
                    gfx.DrawCircle(new Point2D(holeX, stripY), holeRadius, fill: true);
                }
            }
        }
    }


    public bool HitTest(Point2D point, double tolerancePixels = 10.0) => false;
    public ISingleLayerComponent Clone() => new BoardBaseComponent(Name, Width, Height, Material);
}

public enum PadShape
{
    Round,
    Stadium
}

public sealed class SolderPad(
    Point2D center,
    Size? outerDiameter = null,
    Size? holeDiameter = null,
    PadShape shape = PadShape.Round) : ISingleLayerComponent
{
    public Guid Id { get; } = Guid.NewGuid();
    public string Name { get; set; } = "Solder Pad";
    public ComponentLayer Layer => ComponentLayer.Pad;
    public Size OuterDiameter { get; set; } = outerDiameter ?? Size.Mm(2.2);
    public Size HoleDiameter { get; set; } = holeDiameter ?? Size.Mm(0.9);
    public PadShape Shape { get; set; } = shape;
    public int RotationQuarterTurns { get; set; } = 0;

    private readonly Point2D[] _points = [center];
    public IReadOnlyList<Point2D> ControlPoints => _points;

    public void MoveControlPoint(int index, Point2D newPosition) => _points[0] = newPosition;
    public void Rotate90() => RotationQuarterTurns = (RotationQuarterTurns + 1) % 4;

    public static void DrawStadium(IGraphicsContext gfx, Point2D center, double widthPx, double lengthPx, bool horizontalLongAxis)
    {
        double halfSpan = Math.Max(0, (lengthPx - widthPx) / 2.0);
        gfx.SetLineWidth(widthPx);
        if (horizontalLongAxis)
            gfx.DrawLine(new Point2D(center.X - halfSpan, center.Y), new Point2D(center.X + halfSpan, center.Y));
        else
            gfx.DrawLine(new Point2D(center.X, center.Y - halfSpan), new Point2D(center.X, center.Y + halfSpan));
    }

    public void Draw(IGraphicsContext gfx, bool isSelected, bool etchMaskMode = false, bool hideTopBodies = false)
    {
        gfx.SetColor(etchMaskMode ? new RgbColor(0, 0, 0) : (isSelected ? RgbColor.SelectionCyan : RgbColor.Copper));
        double wPx = OuterDiameter.ToPixels();

        if (Shape == PadShape.Stadium)
        {
            bool horizontal = (RotationQuarterTurns % 2) == 0;
            DrawStadium(gfx, _points[0], wPx, wPx * 1.65, horizontal);
        }
        else
        {
            gfx.DrawCircle(_points[0], wPx / 2.0, fill: true);
        }
    }

    public void DrawDrillHoles(IGraphicsContext gfx, bool etchMaskMode = false)
    {
        gfx.SetColor(etchMaskMode ? new RgbColor(1, 1, 1) : RgbColor.DrillHole);
        gfx.DrawCircle(_points[0], HoleDiameter.ToPixels() / 2.0, fill: true);
    }

    public bool HitTest(Point2D point, double tolerancePixels = 4.0)
    {
        double radius = (OuterDiameter.ToPixels() / 2.0) + tolerancePixels;
        return double.Hypot(point.X - _points[0].X, point.Y - _points[0].Y) <= radius;
    }

    public ISingleLayerComponent Clone() => new SolderPad(_points[0], OuterDiameter, HoleDiameter, Shape)
    {
        Name = Name,
        RotationQuarterTurns = RotationQuarterTurns
    };
}


public sealed class SilkText(Point2D position, string text = "R1", double fontSizeMm = 1.8) : ISingleLayerComponent
{
    public Guid Id { get; } = Guid.NewGuid();
    public string Name { get; set; } = "Text Label";
    public string Text { get; set; } = text;
    public double FontSizeMm { get; set; } = fontSizeMm;
    public int RotationQuarterTurns { get; set; } = 0;
    public ComponentLayer Layer => ComponentLayer.Text;

    private readonly Point2D[] _points = [position];
    public IReadOnlyList<Point2D> ControlPoints => _points;

    public void MoveControlPoint(int index, Point2D newPosition) => _points[0] = newPosition;
    public void Rotate90() => RotationQuarterTurns = (RotationQuarterTurns + 1) % 4;

    public void Draw(IGraphicsContext gfx, bool isSelected, bool etchMaskMode = false, bool hideTopBodies = false)
    {
        if (etchMaskMode || hideTopBodies) return;

        double fontPx = Size.Mm(FontSizeMm).ToPixels();
        gfx.SetColor(isSelected ? RgbColor.SelectionCyan : new RgbColor(0.95, 0.95, 0.97, 0.95));
        gfx.DrawText(_points[0], Text, fontPx, RotationQuarterTurns);
    }

    public bool HitTest(Point2D point, double tolerancePixels = 10.0)
    {
        double fontPx = Size.Mm(FontSizeMm).ToPixels();
        double textLen = Math.Max(1, Text.Length) * fontPx * 0.6;
        var origin = _points[0];

        // Compute rotated bounding box of the label baseline
        var endPt = GeometryHelper.RotatePoint90(new Point2D(origin.X + textLen, origin.Y - fontPx), origin, RotationQuarterTurns);
        double minX = Math.Min(origin.X, endPt.X) - tolerancePixels;
        double maxX = Math.Max(origin.X, endPt.X) + tolerancePixels;
        double minY = Math.Min(origin.Y, endPt.Y) - tolerancePixels;
        double maxY = Math.Max(origin.Y, endPt.Y) + tolerancePixels;

        return point.X >= minX && point.X <= maxX && point.Y >= minY && point.Y <= maxY;
    }

    public ISingleLayerComponent Clone() => new SilkText(_points[0], Text, FontSizeMm)
    {
        Name = Name,
        RotationQuarterTurns = RotationQuarterTurns
    };
}

public abstract class LineSegmentComponent(Point2D start, Point2D end, Size thickness) : ISingleLayerComponent
{
    public Guid Id { get; } = Guid.NewGuid();
    public abstract string Name { get; set; }
    public abstract ComponentLayer Layer { get; }
    public Size Thickness { get; set; } = thickness;

    private readonly Point2D[] _points = [start, end];
    public IReadOnlyList<Point2D> ControlPoints => _points;
    public void MoveControlPoint(int index, Point2D newPosition) => _points[index] = newPosition;

public abstract void Draw(IGraphicsContext gfx, bool isSelected, bool etchMaskMode = false, bool hideTopBodies = false);
   public virtual void DrawDrillHoles(IGraphicsContext gfx, bool etchMaskMode = false) { }
    public abstract ISingleLayerComponent Clone();
    
     public void Rotate90()
    {
        var (a, b) = (_points[0], _points[1]);
        double cx = (a.X + b.X) / 2.0;
        double cy = (a.Y + b.Y) / 2.0;

        _points[0] = new Point2D(cx - (a.Y - cy), cy + (a.X - cx));
        _points[1] = new Point2D(cx - (b.Y - cy), cy + (b.X - cx));
    }



    public bool HitTest(Point2D point, double tolerancePixels = 10.0)
    {
        var (a, b) = (_points[0], _points[1]);
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double lenSq = dx * dx + dy * dy;
        double t = lenSq == 0 ? 0 : Math.Clamp(((point.X - a.X) * dx + (point.Y - a.Y) * dy) / lenSq, 0, 1);
        double projX = a.X + t * dx, projY = a.Y + t * dy;
        return double.Hypot(point.X - projX, point.Y - projY) <= (Thickness.ToPixels() / 2.0) + tolerancePixels;
    }
}

public sealed class CopperTrace(Point2D start, Point2D end, Size? width = null)
    : LineSegmentComponent(start, end, width ?? Size.Mm(1.2))
{
    public override string Name { get; set; } = "Copper Trace";
    public override ComponentLayer Layer => ComponentLayer.Trace;
    //bool hideTopBodies = false;

    public override void Draw(IGraphicsContext gfx, bool isSelected, bool etchMaskMode = false, bool hideTopBodies = false)
    {
        double w = Thickness.ToPixels();
        gfx.SetColor(etchMaskMode ? new RgbColor(0, 0, 0) : (isSelected ? RgbColor.SelectionCyan : RgbColor.Copper));
        gfx.SetLineWidth(w);
        gfx.DrawLine(ControlPoints[0], ControlPoints[1]);
        gfx.DrawCircle(ControlPoints[0], w / 2.0, fill: true);
        gfx.DrawCircle(ControlPoints[1], w / 2.0, fill: true);
    }

    public override ISingleLayerComponent Clone() => new CopperTrace(ControlPoints[0], ControlPoints[1], Thickness) { Name = Name };
}

public sealed class Jumper(Point2D start, Point2D end)
    : LineSegmentComponent(start, end, Size.Mm(0.8))
{
    public override string Name { get; set; } = "Wire Jumper";
    public override ComponentLayer Layer => ComponentLayer.Jumper;

    public override void Draw(IGraphicsContext gfx, bool isSelected, bool etchMaskMode = false, bool hideTopBodies = false)
{
    if (etchMaskMode || hideTopBodies)
    {
        gfx.SetColor(etchMaskMode ? new RgbColor(0, 0, 0) : (isSelected ? RgbColor.SelectionCyan : RgbColor.Copper));
        gfx.DrawCircle(ControlPoints[0], 7.0, fill: true);
        gfx.DrawCircle(ControlPoints[1], 7.0, fill: true);
        return;
    }
   

        gfx.SetColor(RgbColor.Copper);
        gfx.DrawCircle(ControlPoints[0], 7.0, fill: true);
        gfx.DrawCircle(ControlPoints[1], 7.0, fill: true);

        gfx.SetColor(isSelected ? RgbColor.SelectionCyan : RgbColor.JumperRed);
        gfx.SetLineWidth(Thickness.ToPixels());
        gfx.DrawLine(ControlPoints[0], ControlPoints[1]);

        gfx.SetColor(RgbColor.DrillHole);
        gfx.DrawCircle(ControlPoints[0], 3.0, fill: true);
        gfx.DrawCircle(ControlPoints[1], 3.0, fill: true);
    }

    public override ISingleLayerComponent Clone() => new Jumper(ControlPoints[0], ControlPoints[1]) { Name = Name, Thickness = Thickness };
}

public sealed class TrackCut(Point2D center, Size? diameter = null) : ISingleLayerComponent
{
    public Guid Id { get; } = Guid.NewGuid();
    public string Name { get; set; } = "Track Cut";
    public ComponentLayer Layer => ComponentLayer.Pad;
    public Size Diameter { get; set; } = diameter ?? Size.Mm(2.1);
    //bool hideTopBodies = false;

    private readonly Point2D[] _points = [center];
    public IReadOnlyList<Point2D> ControlPoints => _points;
    public void MoveControlPoint(int index, Point2D newPosition) => _points[0] = newPosition;

    public void Draw(IGraphicsContext gfx, bool isSelected, bool etchMaskMode = false, bool hideTopBodies = false)
    {
        double r = Diameter.ToPixels() / 2.0;
        var c = _points[0];

        // 1. Cut away the copper strip with a board-colored circle
        gfx.SetColor(etchMaskMode ? new RgbColor(1, 1, 1) : RgbColor.VeroboardTan);
        gfx.DrawCircle(c, r, fill: true);

        if (etchMaskMode || hideTopBodies) return;

        // 2. Draw a crisp red 'X' (or cyan when selected) showing the spot-face drill cut
        double crossOffset = r * 0.65;
        gfx.SetColor(isSelected ? RgbColor.SelectionCyan : RgbColor.JumperRed);
        gfx.SetLineWidth(2.0);
        gfx.DrawLine(new Point2D(c.X - crossOffset, c.Y - crossOffset), new Point2D(c.X + crossOffset, c.Y + crossOffset));
        gfx.DrawLine(new Point2D(c.X + crossOffset, c.Y - crossOffset), new Point2D(c.X - crossOffset, c.Y + crossOffset));
    }

    public bool HitTest(Point2D point, double tolerancePixels = 10.0) =>
        double.Hypot(point.X - _points[0].X, point.Y - _points[0].Y) <= (Diameter.ToPixels() / 2.0) + tolerancePixels;

    public ISingleLayerComponent Clone() => new TrackCut(_points[0], Diameter) { Name = Name };
}

public sealed class SilkLine(Point2D start, Point2D end, Size? width = null)
    : LineSegmentComponent(start, end, width ?? Size.Mm(0.4))
{
    public override string Name { get; set; } = "Silkscreen Line";
    public override ComponentLayer Layer => ComponentLayer.Text;
    //bool hideTopBodies = false;

    public override void Draw(IGraphicsContext gfx, bool isSelected, bool etchMaskMode = false, bool hideTopBodies = false)
    {
        if (etchMaskMode || hideTopBodies) return;
        gfx.SetColor(isSelected ? RgbColor.SelectionCyan : new RgbColor(0.95, 0.95, 0.97, 0.9));
        gfx.SetLineWidth(Thickness.ToPixels());
        gfx.DrawLine(ControlPoints[0], ControlPoints[1]);
    }

    public override ISingleLayerComponent Clone() => new SilkLine(ControlPoints[0], ControlPoints[1], Thickness) { Name = Name };
}

public sealed class SilkRect(Point2D corner1, Point2D corner2, Size? lineWidth = null)
    : LineSegmentComponent(corner1, corner2, lineWidth ?? Size.Mm(0.4))
{
    public override string Name { get; set; } = "Keep-Out Box";
    public override ComponentLayer Layer => ComponentLayer.Text;
    //bool hideTopBodies = false;

    public override void Draw(IGraphicsContext gfx, bool isSelected, bool etchMaskMode = false, bool hideTopBodies = false)
    {
        if (etchMaskMode || hideTopBodies) return;
        double x = Math.Min(ControlPoints[0].X, ControlPoints[1].X);
        double y = Math.Min(ControlPoints[0].Y, ControlPoints[1].Y);
        double w = Math.Abs(ControlPoints[1].X - ControlPoints[0].X);
        double h = Math.Abs(ControlPoints[1].Y - ControlPoints[0].Y);

        gfx.SetColor(new RgbColor(0.95, 0.85, 0.25, 0.12)); // Faint amber keep-out tint
        gfx.DrawRect(x, y, w, h, fill: true);

        gfx.SetColor(isSelected ? RgbColor.SelectionCyan : new RgbColor(0.95, 0.85, 0.25, 0.9));
        gfx.SetLineWidth(Thickness.ToPixels());
        gfx.DrawRect(x, y, w, h, fill: false);
    }

    public override ISingleLayerComponent Clone() => new SilkRect(ControlPoints[0], ControlPoints[1], Thickness) { Name = Name };
}

public sealed class SilkCircle(Point2D center, Point2D edgePoint, Size? lineWidth = null)
    : LineSegmentComponent(center, edgePoint, lineWidth ?? Size.Mm(0.4))
{
    public override string Name { get; set; } = "Keep-Out Circle";
    public override ComponentLayer Layer => ComponentLayer.Text;
    //bool hideTopBodies = false;

    public override void Draw(IGraphicsContext gfx, bool isSelected, bool etchMaskMode = false, bool hideTopBodies = false)
    {
        if (etchMaskMode || hideTopBodies) return;
        double r = double.Hypot(ControlPoints[1].X - ControlPoints[0].X, ControlPoints[1].Y - ControlPoints[0].Y);

        gfx.SetColor(new RgbColor(0.95, 0.85, 0.25, 0.12));
        gfx.DrawCircle(ControlPoints[0], r, fill: true);

        gfx.SetColor(isSelected ? RgbColor.SelectionCyan : new RgbColor(0.95, 0.85, 0.25, 0.9));
        gfx.SetLineWidth(Thickness.ToPixels());
        gfx.DrawCircle(ControlPoints[0], r, fill: false);
    }

    public override ISingleLayerComponent Clone() => new SilkCircle(ControlPoints[0], ControlPoints[1], Thickness) { Name = Name };
}


