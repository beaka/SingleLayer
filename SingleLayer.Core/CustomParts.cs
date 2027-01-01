using System.Globalization;
using System.Xml.Linq;

namespace SingleLayer.Core;

public sealed record PartPinDef(
    double OffsetX,
    double OffsetY,
    double PadDiameterMm = 1.9,
    double? PadHeightMm = null,
    double HoleDiameterMm = 0.8,
    PadShape Shape = PadShape.Round,    
    int RotationQuarterTurns = 0);


public abstract record PartShapeDef;
public sealed record PartRectShape(double X, double Y, double Width, double Height, RgbColor Color, bool Fill) : PartShapeDef;
public sealed record PartTextShape(
    double X,
    double Y,
    string Text,
    double FontSizeMm,
    int RotationQuarterTurns,
    RgbColor Color) : PartShapeDef;

public sealed record PartCircleShape(double CenterX, double CenterY, double Radius, RgbColor Color, bool Fill) : PartShapeDef;
public sealed record PartLineShape(double X1, double Y1, double X2, double Y2, double Width, RgbColor Color) : PartShapeDef;

public sealed class PartDefinition
{
    public required string Id {
        get;
        init;
    }
    public required string DisplayName {
        get;
        init;
    }
    public string Category {
        get;
        init;
    } = "Custom";
    public IReadOnlyList<PartPinDef> Pins {
        get;
        init;
    } = [];
    public IReadOnlyList<PartShapeDef> Shapes {
        get;
        init;
    } = [];

    public static PartDefinition FromXml(string xml)
    {
        var doc = XDocument.Parse(xml);
        var root = doc.Root ?? throw new InvalidDataException("Missing PartDefinition root element.");

        string id = (string?)root.Attribute("Id") ?? throw new InvalidDataException("PartDefinition requires an Id.");
        string name = (string?)root.Attribute("Name") ?? id;
        string category = (string?)root.Attribute("Category") ?? "Custom";

        var pins = new List<PartPinDef>();

        var shapes = new List<PartShapeDef>();
        
        foreach (var el in root.Elements())
        {
            var color = ParseColor((string?)el.Attribute("Color"), new RgbColor(0.20, 0.20, 0.22));
            switch (el.Name.LocalName)
            {
            case "Pin":
                pins.Add(new PartPinDef(
                             OffsetX: ParseDouble(el, "X", 0),
                             OffsetY: ParseDouble(el, "Y", 0),
                             PadDiameterMm: ParseDouble(el, "PadMm", 1.9),
                             PadHeightMm: el.Attribute("HeightMm") != null ? ParseDouble(el, "HeightMm", 1.5) : null,
                             HoleDiameterMm: ParseDouble(el, "HoleMm", 0.8),
                             Shape: Enum.TryParse<PadShape>((string?)el.Attribute("Shape"), out var pinShape) ? pinShape : PadShape.Round,
                             RotationQuarterTurns: int.Parse((string?)el.Attribute("Rotation") ?? "0", CultureInfo.InvariantCulture)));
                break;
            case "Rect":
                shapes.Add(new PartRectShape(
                               ParseDouble(el, "X", 0), ParseDouble(el, "Y", 0),
                               ParseDouble(el, "Width", 20), ParseDouble(el, "Height", 20),
                               color, bool.Parse((string?)el.Attribute("Fill") ?? "true")));
                break;
            case "Circle":
                shapes.Add(new PartCircleShape(
                               ParseDouble(el, "X", 0), ParseDouble(el, "Y", 0),
                               ParseDouble(el, "Radius", 10),
                               color, bool.Parse((string?)el.Attribute("Fill") ?? "true")));
                break;
            case "Line":
                shapes.Add(new PartLineShape(
                               ParseDouble(el, "X1", 0), ParseDouble(el, "Y1", 0),
                               ParseDouble(el, "X2", 20), ParseDouble(el, "Y2", 20),
                               ParseDouble(el, "Width", 2.0), color));
                break;
            case "Text":
                shapes.Add(new PartTextShape(
                               X: ParseDouble(el, "X", 0),
                               Y: ParseDouble(el, "Y", 0),
                               Text: (string?)el.Attribute("Value") ?? "",
                               FontSizeMm: ParseDouble(el, "FontSizeMm", 1.6),
                               RotationQuarterTurns: int.Parse((string?)el.Attribute("Rotation") ?? "0", CultureInfo.InvariantCulture),
                               Color: ParseColor((string?)el.Attribute("Color"), new RgbColor(0.95, 0.95, 0.97, 0.95))));
                break;

            }
        }

        return new PartDefinition { Id = id, DisplayName = name, Category = category, Pins = pins, Shapes = shapes };
    }

    private static double ParseDouble(XElement el, string attr, double fallback) =>
    double.TryParse((string?)el.Attribute(attr), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : fallback;

    private static RgbColor ParseColor(string? hex, RgbColor fallback)
    {
        if (string.IsNullOrWhiteSpace(hex) || !hex.StartsWith('#')) return fallback;
        if (hex.Length == 7)
        {
            byte r = Convert.ToByte(hex[1..3], 16);
            byte g = Convert.ToByte(hex[3..5], 16);
            byte b = Convert.ToByte(hex[5..7], 16);
            return new RgbColor(r / 255.0, g / 255.0, b / 255.0, 0.45); // Translucent body
        }
        if (hex.Length == 9)
        {
            byte r = Convert.ToByte(hex[1..3], 16);
            byte g = Convert.ToByte(hex[3..5], 16);
            byte b = Convert.ToByte(hex[5..7], 16);
            byte a = Convert.ToByte(hex[7..9], 16);
            return new RgbColor(r / 255.0, g / 255.0, b / 255.0, a / 255.0);
        }
        return fallback;
    }

}

public sealed class PartLibrary
{
    private readonly Dictionary<string, PartDefinition> _parts = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<PartDefinition> All => _parts.Values;

    public void Register(PartDefinition def) => _parts[def.Id] = def;

    public PartDefinition? Find(string id) => _parts.GetValueOrDefault(id);

    public int LoadFromDirectory(string directoryPath)
    {
        if (!Directory.Exists(directoryPath)) return 0;
        int count = 0;
        foreach (var file in Directory.EnumerateFiles(directoryPath, "*.xml"))
        {
            Register(PartDefinition.FromXml(File.ReadAllText(file)));
            count++;
        }
        return count;
    }
}

public sealed class CustomPartComponent(PartDefinition definition, Point2D anchor) : ISingleLayerComponent
{
    public Guid Id {
        get;
    } = Guid.NewGuid();
    public string Name {
        get;
        set;
    } = definition.DisplayName;
    public PartDefinition Definition {
        get;
    } = definition;
    public int RotationQuarterTurns {
        get;
        set;
    } = 0;
    public ComponentLayer Layer => ComponentLayer.Component;

    private readonly Point2D[] _points = [anchor];
    public IReadOnlyList<Point2D> ControlPoints => _points;

    public void MoveControlPoint(int index, Point2D newPosition) => _points[0] = newPosition;
    public void Rotate90() => RotationQuarterTurns = (RotationQuarterTurns + 1) % 4;
    
        public IEnumerable<(Point2D Pos, PartPinDef Pin)> GetTransformedPins()
    {
        var origin = _points[0];
        foreach (var pin in Definition.Pins)
        {
            var rawPt = new Point2D(origin.X + pin.OffsetX, origin.Y + pin.OffsetY);
            yield return (GeometryHelper.RotatePoint90(rawPt, origin, RotationQuarterTurns), pin);
        }
    }


    public void Draw(IGraphicsContext gfx, bool isSelected, bool etchMaskMode = false, bool hideTopBodies = false)
    {
        var origin = _points[0];

        // 1. Draw copper pads (Round or rotated Stadium)
        gfx.SetColor(etchMaskMode ? new RgbColor(0, 0, 0) : (isSelected ? RgbColor.SelectionCyan : RgbColor.Copper));
        foreach (var (pos, pin) in GetTransformedPins())
        {
            double wPx = Size.Mm(pin.PadDiameterMm).ToPixels();
            if (pin.Shape == PadShape.Rect)
            {
                double hPx = Size.Mm(pin.PadHeightMm ?? pin.PadDiameterMm).ToPixels();
                if ((pin.RotationQuarterTurns + RotationQuarterTurns) % 2 != 0)
                    (wPx, hPx) = (hPx, wPx);
                gfx.DrawRect(pos.X - wPx / 2.0, pos.Y - hPx / 2.0, wPx, hPx, fill: true);
            }
            else if (pin.Shape == PadShape.Stadium)
            {
                bool horizontal = ((pin.RotationQuarterTurns + RotationQuarterTurns) % 2) == 0;
                SolderPad.DrawStadium(gfx, pos, wPx, wPx * 1.65, horizontal);
            }
            else
            {
                gfx.DrawCircle(pos, wPx / 2.0, fill: true);
            }
        }

        if (etchMaskMode || hideTopBodies) return;

        // 2. Top-side body shapes
        foreach (var shape in Definition.Shapes)
        {
            switch (shape)
            {
            case PartRectShape r:
                var c1 = GeometryHelper.RotatePoint90(new Point2D(origin.X + r.X, origin.Y + r.Y), origin, RotationQuarterTurns);
                var c2 = GeometryHelper.RotatePoint90(new Point2D(origin.X + r.X + r.Width, origin.Y + r.Y + r.Height), origin, RotationQuarterTurns);
                gfx.SetColor(isSelected ? RgbColor.SelectionCyan : r.Color);
                gfx.SetLineWidth(1.5);
                gfx.DrawRect(Math.Min(c1.X, c2.X), Math.Min(c1.Y, c2.Y), Math.Abs(c2.X - c1.X), Math.Abs(c2.Y - c1.Y), r.Fill);
                break;

            case PartCircleShape c:
                var center = GeometryHelper.RotatePoint90(new Point2D(origin.X + c.CenterX, origin.Y + c.CenterY), origin, RotationQuarterTurns);
                gfx.SetColor(isSelected ? RgbColor.SelectionCyan : c.Color);
                gfx.SetLineWidth(1.5);
                gfx.DrawCircle(center, c.Radius, c.Fill);
                break;

            case PartLineShape l:
                var p1 = GeometryHelper.RotatePoint90(new Point2D(origin.X + l.X1, origin.Y + l.Y1), origin, RotationQuarterTurns);
                var p2 = GeometryHelper.RotatePoint90(new Point2D(origin.X + l.X2, origin.Y + l.Y2), origin, RotationQuarterTurns);
                gfx.SetColor(isSelected ? RgbColor.SelectionCyan : l.Color);
                gfx.SetLineWidth(l.Width);
                gfx.DrawLine(p1, p2);
                break;
            case PartTextShape t:
                var textPos = GeometryHelper.RotatePoint90(new Point2D(origin.X + t.X, origin.Y + t.Y), origin, RotationQuarterTurns);
                double fontPx = Size.Mm(t.FontSizeMm).ToPixels();
                int totalRotation = (t.RotationQuarterTurns + RotationQuarterTurns) % 4;
                gfx.SetColor(isSelected ? RgbColor.SelectionCyan : t.Color);
                gfx.DrawText(textPos, t.Text, fontPx, totalRotation);
                break;

            }
        }
    }

    public void DrawDrillHoles(IGraphicsContext gfx, bool etchMaskMode = false)
    {
        gfx.SetColor(etchMaskMode ? new RgbColor(1, 1, 1) : RgbColor.DrillHole);
        foreach (var (pos, pinDef) in GetTransformedPins())
        {
            if (pinDef.HoleDiameterMm > 0)
                gfx.DrawCircle(pos, Size.Mm(pinDef.HoleDiameterMm).ToPixels() / 2.0, fill: true);
        }
    }

    public bool HitTest(Point2D point, double tolerancePixels = 10.0) =>
    GetTransformedPins().Any(p => double.Hypot(point.X - p.Pos.X, point.Y - p.Pos.Y) <= 12.0 + tolerancePixels);

    public ISingleLayerComponent Clone() => new CustomPartComponent(Definition, _points[0])
    {
        Name = Name,
        RotationQuarterTurns = RotationQuarterTurns
    };
}
