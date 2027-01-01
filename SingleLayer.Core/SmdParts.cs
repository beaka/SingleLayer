namespace SingleLayer.Core;

public sealed class SmdPad(
    Point2D center,
    Size? padWidth = null,
    Size? padHeight = null) : ISingleLayerComponent
{
    public Guid Id { get; } = Guid.NewGuid();
    public string Name { get; set; } = "SMD Pad";
    public ComponentLayer Layer => ComponentLayer.Pad;
    public Size PadWidth { get; set; } = padWidth ?? Size.Mm(1.4);
    public Size PadHeight { get; set; } = padHeight ?? Size.Mm(1.5);
    public int RotationQuarterTurns { get; set; } = 0;

    private readonly Point2D[] _points = [center];
    public IReadOnlyList<Point2D> ControlPoints => _points;

    public void MoveControlPoint(int index, Point2D newPosition) => _points[0] = newPosition;
    public void Rotate90() => RotationQuarterTurns = (RotationQuarterTurns + 1) % 4;

    private (double W, double H) GetRotatedDimensionsPx()
    {
        double w = PadWidth.ToPixels();
        double h = PadHeight.ToPixels();
        return (RotationQuarterTurns % 2 == 0) ? (w, h) : (h, w);
    }

    public void Draw(IGraphicsContext gfx, bool isSelected, bool etchMaskMode = false, bool hideTopBodies = false)
    {
        gfx.SetColor(etchMaskMode ? new RgbColor(0, 0, 0) : (isSelected ? RgbColor.SelectionCyan : RgbColor.Copper));
        var (w, h) = GetRotatedDimensionsPx();
        gfx.DrawRect(_points[0].X - w / 2.0, _points[0].Y - h / 2.0, w, h, fill: true);
    }

    public void DrawDrillHoles(IGraphicsContext gfx, bool etchMaskMode = false)
    {
        // Surface-mount pads have no drill holes
    }

    public bool HitTest(Point2D point, double tolerancePixels = 4.0)
    {
        var (w, h) = GetRotatedDimensionsPx();
        return Math.Abs(point.X - _points[0].X) <= (w / 2.0 + tolerancePixels)
            && Math.Abs(point.Y - _points[0].Y) <= (h / 2.0 + tolerancePixels);
    }

    public ISingleLayerComponent Clone() => new SmdPad(_points[0], PadWidth, PadHeight)
    {
        Name = Name,
        RotationQuarterTurns = RotationQuarterTurns
    };
}

public sealed class SmdFootprint : ISingleLayerComponent
{
    public Guid Id { get; } = Guid.NewGuid();
    public string Name { get; set; }
    public string PackageType { get; }
    public ComponentLayer Layer => ComponentLayer.Component;
    public int RotationQuarterTurns { get; set; } = 0;

    private readonly Point2D[] _points;
    public IReadOnlyList<Point2D> ControlPoints => _points;

    // Local pin offsets (mm) and pad sizes (mm) relative to anchor
    private readonly (double DxMm, double DyMm, double WMm, double HMm)[] _padsMm;
    private readonly double _bodyWMm;
    private readonly double _bodyHMm;

    public SmdFootprint(Point2D anchor, string packageType)
    {
        _points = [anchor];
        PackageType = packageType;
        Name = packageType;

        switch (packageType)
        {
            case "SMD-0805":
                _bodyWMm = 2.0; _bodyHMm = 1.25;
                _padsMm = [(-0.95, 0, 1.1, 1.3), (0.95, 0, 1.1, 1.3)];
                break;

            case "SMD-1206":
                _bodyWMm = 3.2; _bodyHMm = 1.6;
                _padsMm = [(-1.5, 0, 1.2, 1.7), (1.5, 0, 1.2, 1.7)];
                break;

            case "SOT-23":
                _bodyWMm = 2.9; _bodyHMm = 1.3;
                _padsMm = [(-0.95, 1.1, 0.9, 1.0), (0.95, 1.1, 0.9, 1.0), (0.0, -1.1, 0.9, 1.0)];
                break;

            case "SOIC-8":
            default:
                PackageType = "SOIC-8";
                Name = "SOIC-8";
                _bodyWMm = 4.9; _bodyHMm = 3.9;
                _padsMm =
                [
                    (-1.905, 2.6, 0.65, 1.5), (-0.635, 2.6, 0.65, 1.5), (0.635, 2.6, 0.65, 1.5), (1.905, 2.6, 0.65, 1.5),
                    (1.905, -2.6, 0.65, 1.5), (0.635, -2.6, 0.65, 1.5), (-0.635, -2.6, 0.65, 1.5), (-1.905, -2.6, 0.65, 1.5)
                ];
                break;
        }
    }

    public void MoveControlPoint(int index, Point2D newPosition) => _points[0] = newPosition;
    public void Rotate90() => RotationQuarterTurns = (RotationQuarterTurns + 1) % 4;

    public IEnumerable<(Point2D Center, double WidthPx, double HeightPx)> GetTransformedPads()
    {
        var origin = _points[0];
        bool swapped = (RotationQuarterTurns % 2) != 0;

        foreach (var (dxMm, dyMm, wMm, hMm) in _padsMm)
        {
            var raw = new Point2D(origin.X + Size.Mm(dxMm).ToPixels(), origin.Y + Size.Mm(dyMm).ToPixels());
            var rot = GeometryHelper.RotatePoint90(raw, origin, RotationQuarterTurns);
            double wPx = Size.Mm(swapped ? hMm : wMm).ToPixels();
            double hPx = Size.Mm(swapped ? wMm : hMm).ToPixels();
            yield return (rot, wPx, hPx);
        }
    }

    public void Draw(IGraphicsContext gfx, bool isSelected, bool etchMaskMode = false, bool hideTopBodies = false)
    {
        // 1. Draw copper SMD pads (always drawn on bottom copper layer)
        gfx.SetColor(etchMaskMode ? new RgbColor(0, 0, 0) : (isSelected ? RgbColor.SelectionCyan : RgbColor.Copper));
        foreach (var (center, wPx, hPx) in GetTransformedPads())
            gfx.DrawRect(center.X - wPx / 2.0, center.Y - hPx / 2.0, wPx, hPx, fill: true);

        if (etchMaskMode || hideTopBodies) return;

        // 2. Draw dashed ghost outline for underside component body
        bool swapped = (RotationQuarterTurns % 2) != 0;
        double bw = Size.Mm(swapped ? _bodyHMm : _bodyWMm).ToPixels();
        double bh = Size.Mm(swapped ? _bodyWMm : _bodyHMm).ToPixels();
        var origin = _points[0];

        gfx.SetColor(isSelected ? RgbColor.SelectionCyan : new RgbColor(0.65, 0.75, 0.95, 0.55));
        gfx.SetLineWidth(1.2);
        gfx.DrawRect(origin.X - bw / 2.0, origin.Y - bh / 2.0, bw, bh, fill: false);
    }

    public void DrawDrillHoles(IGraphicsContext gfx, bool etchMaskMode = false)
    {
        // Underside SMD components have no drill holes
    }

    public bool HitTest(Point2D point, double tolerancePixels = 6.0)
    {
        var origin = _points[0];
        bool swapped = (RotationQuarterTurns % 2) != 0;
        double halfW = Size.Mm(swapped ? _bodyHMm : _bodyWMm).ToPixels() / 2.0 + tolerancePixels + 10.0;
        double halfH = Size.Mm(swapped ? _bodyWMm : _bodyHMm).ToPixels() / 2.0 + tolerancePixels + 10.0;
        return Math.Abs(point.X - origin.X) <= halfW && Math.Abs(point.Y - origin.Y) <= halfH;
    }

    public ISingleLayerComponent Clone() => new SmdFootprint(_points[0], PackageType)
    {
        Name = Name,
        RotationQuarterTurns = RotationQuarterTurns
    };
}

