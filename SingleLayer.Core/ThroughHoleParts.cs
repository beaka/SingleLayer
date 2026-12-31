namespace SingleLayer.Core;

public sealed class DipIc : ISingleLayerComponent
{
    public Guid Id {
        get;
    } = Guid.NewGuid();
    public string Name {
        get;
        set;
    }
    public int PinCount {
        get;
    }
    public ComponentLayer Layer => ComponentLayer.Component;

    public int RotationQuarterTurns {
        get;
        set;
    } = 0;

    public void Rotate90()
    {
        RotationQuarterTurns = (RotationQuarterTurns + 1) % 4;
    }

    private Point2D[] _points; // _points[0] = Pin 1 (top-left)
    public IReadOnlyList<Point2D> ControlPoints => _points;

    public DipIc(Point2D pin1Position, int pinCount = 8, string? label = null)
    {
        if (pinCount < 4 || pinCount % 2 != 0)
            throw new ArgumentException("DIP pin count must be an even number >= 4.", nameof(pinCount));

        PinCount = pinCount;
        Name = label ?? $"DIP-{pinCount} IC";
        _points = [pin1Position];
    }

    public void MoveControlPoint(int index, Point2D newPosition) => _points[0] = newPosition;

    public IReadOnlyList<Point2D> GetPinPositions()
    {
        double pitch = Size.Inches(0.1).ToPixels();     // 20px (2.54mm)
        double rowSpacing = Size.Inches(0.3).ToPixels(); // 60px (7.62mm)
        int pinsPerSide = PinCount / 2;
        var origin = _points[0];
        var pins = new List<Point2D>(PinCount);

        // Left column (Pins 1 .. N/2, top to bottom)
        for (int i = 0; i < pinsPerSide; i++)
        {
            var rawPin = new Point2D(origin.X, origin.Y + i * pitch);
            pins.Add(GeometryHelper.RotatePoint90(rawPin, origin, RotationQuarterTurns));
        }

        // Right column (Pins N/2+1 .. N, bottom to top)
        for (int i = pinsPerSide - 1; i >= 0; i--)
        {
            var rawPin = new Point2D(origin.X + rowSpacing, origin.Y + i * pitch);
            pins.Add(GeometryHelper.RotatePoint90(rawPin, origin, RotationQuarterTurns));
        }

        return pins;
    }


    public void Draw(IGraphicsContext gfx, bool isSelected, bool etchMaskMode = false, bool hideTopBodies = false)
    {
        double pitch = Size.Inches(0.1).ToPixels();
        double rowSpacing = Size.Inches(0.3).ToPixels();
        int pinsPerSide = PinCount / 2;
        var origin = _points[0];
        double padR = Size.Mm(1.9).ToPixels() / 2.0;

        // 1. Draw copper stadium pads (oriented perpendicular to the pin row)
        gfx.SetColor(etchMaskMode ? new RgbColor(0, 0, 0) : (isSelected ? RgbColor.SelectionCyan : RgbColor.Copper));
        double padWidthPx = Size.Mm(1.35).ToPixels();
        double padLengthPx = Size.Mm(2.40).ToPixels();
        bool horizontalPads = (RotationQuarterTurns % 2) == 0;

        foreach (var pin in GetPinPositions())
            SolderPad.DrawStadium(gfx, pin, padWidthPx, padLengthPx, horizontalPads);

        if (etchMaskMode || hideTopBodies) return;

        var c1 = GeometryHelper.RotatePoint90(new Point2D(origin.X + 8, origin.Y - pitch * 0.4), origin, RotationQuarterTurns);
        var c2 = GeometryHelper.RotatePoint90(new Point2D(origin.X + rowSpacing - 8, origin.Y + (pinsPerSide - 1) * pitch + pitch * 0.4), origin, RotationQuarterTurns);

        double bodyX = Math.Min(c1.X, c2.X);
        double bodyY = Math.Min(c1.Y, c2.Y);
        double bodyW = Math.Abs(c2.X - c1.X);
        double bodyH = Math.Abs(c2.Y - c1.Y);

        gfx.SetColor(new RgbColor(0.16, 0.16, 0.18, 0.45));
        gfx.DrawRect(bodyX, bodyY, bodyW, bodyH, fill: true);

        gfx.SetColor(isSelected ? RgbColor.SelectionCyan : new RgbColor(0.75, 0.75, 0.78));
        gfx.SetLineWidth(1.5);
        gfx.DrawRect(bodyX, bodyY, bodyW, bodyH, fill: false);

        var dotPos = GeometryHelper.RotatePoint90(new Point2D(origin.X + 16, origin.Y - pitch * 0.4 + 8), origin, RotationQuarterTurns);
        gfx.SetColor(new RgbColor(0.85, 0.85, 0.88));
        gfx.DrawCircle(dotPos, 3.0, fill: true);
    }


    public bool HitTest(Point2D point, double tolerancePixels = 10.0)
    {
        var pins = GetPinPositions();
        double minX = pins.Min(p => p.X) - tolerancePixels;
        double maxX = pins.Max(p => p.X) + tolerancePixels;
        double minY = pins.Min(p => p.Y) - tolerancePixels;
        double maxY = pins.Max(p => p.Y) + tolerancePixels;

        return point.X >= minX && point.X <= maxX && point.Y >= minY && point.Y <= maxY;
    }


    public void DrawDrillHoles(IGraphicsContext gfx, bool etchMaskMode = false)
    {
        double holeR = Size.Mm(0.85).ToPixels() / 2.0;
        gfx.SetColor(etchMaskMode ? new RgbColor(1, 1, 1) : RgbColor.DrillHole);
        foreach (var pin in GetPinPositions())
            gfx.DrawCircle(pin, holeR, fill: true);
    }

    public ISingleLayerComponent Clone() => new DipIc(_points[0], PinCount, Name);
}

// Helper method you can add to a static GeometryHelper class in SingleLayer.Core:
public static class GeometryHelper
{
    public static Point2D RotatePoint90(Point2D pt, Point2D origin, int quarterTurns)
    {
        int turns = ((quarterTurns % 4) + 4) % 4;
        double x = pt.X - origin.X;
        double y = pt.Y - origin.Y;
        return turns switch
    {
        1 => new Point2D(origin.X - y, origin.Y + x), // 90° CW
            2 => new Point2D(origin.X - x, origin.Y - y), // 180°
            3 => new Point2D(origin.X + y, origin.Y - x), // 270° CW
            _ => pt
        };
    }
}


public sealed class AxialResistor(Point2D lead1, Point2D lead2, string valueLabel = "10k")
        : LineSegmentComponent(lead1, lead2, Size.Mm(2.5))
{
    public override string Name {
        get;
        set;
    } = $"Resistor ({valueLabel})";
    public string ValueLabel {
        get;
        set;
    } = valueLabel;
    public override ComponentLayer Layer => ComponentLayer.Component;

    public override void Draw(IGraphicsContext gfx, bool isSelected, bool etchMaskMode = false, bool hideTopBodies = false)
    {
        var (a, b) = (ControlPoints[0], ControlPoints[1]);
        double padR = Size.Mm(2.0).ToPixels() / 2.0;

        // 1. End copper pads
        gfx.SetColor(etchMaskMode ? new RgbColor(0, 0, 0) : (isSelected ? RgbColor.SelectionCyan : RgbColor.Copper));
        gfx.DrawCircle(a, padR, fill: true);
        gfx.DrawCircle(b, padR, fill: true);

        if (etchMaskMode || hideTopBodies) return;

        // 2. Top-side leads & resistor body
        gfx.SetColor(new RgbColor(0.84, 0.72, 0.52, 0.55));
        gfx.SetLineWidth(2.0);
        gfx.DrawLine(a, b);

        double dx = b.X - a.X, dy = b.Y - a.Y;
        double len = double.Hypot(dx, dy);
        if (len > 24)
        {
            double ux = dx / len, uy = dy / len;
            double midX = (a.X + b.X) / 2.0, midY = (a.Y + b.Y) / 2.0;
            double halfBody = Math.Min((len - 16) / 2.0, Size.Mm(4.5).ToPixels());

            var bodyStart = new Point2D(midX - ux * halfBody, midY - uy * halfBody);
            var bodyEnd = new Point2D(midX + ux * halfBody, midY + uy * halfBody);

            gfx.SetColor(isSelected ? RgbColor.SelectionCyan : new RgbColor(0.84, 0.72, 0.52));
            gfx.SetLineWidth(Thickness.ToPixels());
            gfx.DrawLine(bodyStart, bodyEnd);
        }
    }

    public override void DrawDrillHoles(IGraphicsContext gfx, bool etchMaskMode = false)
    {
        double holeR = Size.Mm(0.85).ToPixels() / 2.0;
        gfx.SetColor(etchMaskMode ? new RgbColor(1, 1, 1) : RgbColor.DrillHole);
        gfx.DrawCircle(ControlPoints[0], holeR, fill: true);
        gfx.DrawCircle(ControlPoints[1], holeR, fill: true);
    }

    public override ISingleLayerComponent Clone() => new AxialResistor(ControlPoints[0], ControlPoints[1], ValueLabel) {
        Name = Name, Thickness = Thickness
    };
}

public sealed class AxialCapacitor(Point2D lead1, Point2D lead2, string valueLabel = "10n")
        : LineSegmentComponent(lead1, lead2, Size.Mm(2.5))
{
    public override string Name {
        get;
        set;
    } = $"Capacitor ({valueLabel})";
    public string ValueLabel {
        get;
        set;
    } = valueLabel;
    public override ComponentLayer Layer => ComponentLayer.Component;

    public override void Draw(IGraphicsContext gfx, bool isSelected, bool etchMaskMode = false, bool hideTopBodies = false)
    {
        var (a, b) = (ControlPoints[0], ControlPoints[1]);
        double padR = Size.Mm(2.0).ToPixels() / 2.0;

        // 1. End copper pads
        gfx.SetColor(etchMaskMode ? new RgbColor(0, 0, 0) : (isSelected ? RgbColor.SelectionCyan : RgbColor.Copper));
        gfx.DrawCircle(a, padR, fill: true);
        gfx.DrawCircle(b, padR, fill: true);

        if (etchMaskMode || hideTopBodies) return;

        // 2. Top-side leads & capacitor body
        gfx.SetColor(new RgbColor(0.549, 0.573, 0.8, 0.55));
        gfx.SetLineWidth(2.0);
        gfx.DrawLine(a, b);

        double dx = b.X - a.X, dy = b.Y - a.Y;
        double len = double.Hypot(dx, dy);
        if (len > 24)
        {
            double ux = dx / len, uy = dy / len;
            double midX = (a.X + b.X) / 2.0, midY = (a.Y + b.Y) / 2.0;
            double halfBody = Math.Min((len - 16) / 2.0, Size.Mm(4.5).ToPixels());

            var bodyStart = new Point2D(midX - ux * halfBody, midY - uy * halfBody);
            var bodyEnd = new Point2D(midX + ux * halfBody, midY + uy * halfBody);

            gfx.SetColor(isSelected ? RgbColor.SelectionCyan : new RgbColor(0.549, 0.573, 0.8, 0.55));
            gfx.SetLineWidth(Thickness.ToPixels());
            gfx.DrawLine(bodyStart, bodyEnd);
        }
    }

    public override void DrawDrillHoles(IGraphicsContext gfx, bool etchMaskMode = false)
    {
        double holeR = Size.Mm(0.85).ToPixels() / 2.0;
        gfx.SetColor(etchMaskMode ? new RgbColor(1, 1, 1) : RgbColor.DrillHole);
        gfx.DrawCircle(ControlPoints[0], holeR, fill: true);
        gfx.DrawCircle(ControlPoints[1], holeR, fill: true);
    }

    public override ISingleLayerComponent Clone() => new AxialCapacitor(ControlPoints[0], ControlPoints[1], ValueLabel) {
        Name = Name, Thickness = Thickness
    };
}


public sealed class PinHeader : ISingleLayerComponent
{
    public Guid Id {
        get;
    } = Guid.NewGuid();
    public string Name {
        get;
        set;
    }
    public int PinCount {
        get;
    }
    public bool Horizontal {
        get;
        set;
    }
    public int RotationQuarterTurns {
        get;
        set;
    } = 0;
    public ComponentLayer Layer => ComponentLayer.Component;

    private Point2D[] _points;
    public IReadOnlyList<Point2D> ControlPoints => _points;

    public PinHeader(Point2D pin1Position, int pinCount = 4, bool horizontal = false)
    {
        PinCount = Math.Max(1, pinCount);
        Horizontal = horizontal;
        Name = $"{PinCount}-Pin Header";
        _points = [pin1Position];
    }

    public void MoveControlPoint(int index, Point2D newPosition) => _points[0] = newPosition;

    public void Rotate90() => RotationQuarterTurns = (RotationQuarterTurns + 1) % 4;

    public IReadOnlyList<Point2D> GetPinPositions()
    {
        double pitch = Size.Inches(0.1).ToPixels();
        var origin = _points[0];
        var pins = new List<Point2D>(PinCount);

        for (int i = 0; i < PinCount; i++)
        {
            var rawPin = Horizontal
                         ? new Point2D(origin.X + i * pitch, origin.Y)
                         : new Point2D(origin.X, origin.Y + i * pitch);
            pins.Add(GeometryHelper.RotatePoint90(rawPin, origin, RotationQuarterTurns));
        }

        return pins;
    }

    public void Draw(IGraphicsContext gfx, bool isSelected, bool etchMaskMode = false, bool hideTopBodies = false)
    {
        double pitch = Size.Inches(0.1).ToPixels();
        double padR = Size.Mm(2.0).ToPixels() / 2.0;
        var pins = GetPinPositions();

        foreach (var pin in pins)
        {
            gfx.SetColor(etchMaskMode ? new RgbColor(0, 0, 0) : (isSelected ? RgbColor.SelectionCyan : RgbColor.Copper));
            gfx.DrawCircle(pin, padR, fill: true);
        }

        if (etchMaskMode || hideTopBodies) return;
        {
            double minX = pins.Min(p => p.X) - pitch / 2.0;
            double maxX = pins.Max(p => p.X) + pitch / 2.0;
            double minY = pins.Min(p => p.Y) - pitch / 2.0;
            double maxY = pins.Max(p => p.Y) + pitch / 2.0;

            gfx.SetColor(new RgbColor(0.15, 0.15, 0.17, 0.85));
            gfx.DrawRect(minX, minY, maxX - minX, maxY - minY, fill: true);

            if (isSelected)
            {
                gfx.SetColor(RgbColor.SelectionCyan);
                gfx.SetLineWidth(1.5);
                gfx.DrawRect(minX, minY, maxX - minX, maxY - minY, fill: false);
            }
        }
    }

    public void DrawDrillHoles(IGraphicsContext gfx, bool etchMaskMode = false)
    {
        double holeR = Size.Mm(0.95).ToPixels() / 2.0;
        gfx.SetColor(etchMaskMode ? new RgbColor(1, 1, 1) : RgbColor.DrillHole);
        foreach (var pin in GetPinPositions())
            gfx.DrawCircle(pin, holeR, fill: true);
    }

    public bool HitTest(Point2D point, double tolerancePixels = 10.0) =>
    GetPinPositions().Any(p => double.Hypot(point.X - p.X, point.Y - p.Y) <= 12.0 + tolerancePixels);

    public ISingleLayerComponent Clone() => new PinHeader(_points[0], PinCount, Horizontal)
    {
        Name = Name,
        RotationQuarterTurns = RotationQuarterTurns
    };
}

