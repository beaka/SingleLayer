using System.Globalization;
using System.Xml.Linq;

namespace SingleLayer.Core;

public static class PartCreator
{
    public static PartDefinition CreateFromSelection(
        string id,
        string displayName,
        string category,
        IReadOnlyCollection<ISingleLayerComponent> selection)
    {
        var items = selection.Where(c => c is not BoardBaseComponent).ToList();
        if (items.Count == 0)
            throw new InvalidOperationException("Select at least one pad or shape to create a part.");

        var allPoints = items.SelectMany(c => c.ControlPoints).ToList();
        var padPoints = items.OfType<SolderPad>().Select(p => p.ControlPoints[0]).ToList();
        var anchorSource = padPoints.Count > 0 ? padPoints : allPoints;

        double originX = anchorSource.Min(p => p.X);
        double originY = anchorSource.Min(p => p.Y);

        var pins = new List<PartPinDef>();
        var shapes = new List<PartShapeDef>();
        bool hasExplicitBodyShape = false;

        foreach (var item in items)
        {
            switch (item)
            {
            case SolderPad pad:
                var padPt = pad.ControlPoints[0];
                pins.Add(new PartPinDef(
                             OffsetX: padPt.X - originX,
                             OffsetY: padPt.Y - originY,
                             PadDiameterMm: Size.FromPixels(pad.OuterDiameter.ToPixels(), SizeUnit.Millimeters).Value,
                             HoleDiameterMm: Size.FromPixels(pad.HoleDiameter.ToPixels(), SizeUnit.Millimeters).Value,
                             Shape: pad.Shape,
                             RotationQuarterTurns: pad.RotationQuarterTurns
                         ));
                break;

            case PinHeader hdr:
                foreach (var p in hdr.GetPinPositions())
                    pins.Add(new PartPinDef(p.X - originX, p.Y - originY, 2.0, 0.95));
                break;

            case DipIc ic:
                foreach (var p in ic.GetPinPositions())
                    pins.Add(new PartPinDef(p.X - originX, p.Y - originY, 1.9, 0.85));
                break;
                
                case SmdPad smdPad:
    var sp = smdPad.ControlPoints[0];
    bool swapped = (smdPad.RotationQuarterTurns % 2) != 0;
    double wMm = Size.FromPixels(smdPad.PadWidth.ToPixels(), SizeUnit.Millimeters).Value;
    double hMm = Size.FromPixels(smdPad.PadHeight.ToPixels(), SizeUnit.Millimeters).Value;
    if (swapped) (wMm, hMm) = (hMm, wMm);

    pins.Add(new PartPinDef(
        OffsetX: sp.X - originX,
        OffsetY: sp.Y - originY,
        PadDiameterMm: wMm,
        HoleDiameterMm: 0.0,
        Shape: PadShape.Rect,
        RotationQuarterTurns: 0,
        PadHeightMm: hMm
    ));
    break;


            case SilkRect rect:
                hasExplicitBodyShape = true;
                double rx = Math.Min(rect.ControlPoints[0].X, rect.ControlPoints[1].X) - originX;
                double ry = Math.Min(rect.ControlPoints[0].Y, rect.ControlPoints[1].Y) - originY;
                double rw = Math.Abs(rect.ControlPoints[1].X - rect.ControlPoints[0].X);
                double rh = Math.Abs(rect.ControlPoints[1].Y - rect.ControlPoints[0].Y);
                shapes.Add(new PartRectShape(rx, ry, rw, rh, new RgbColor(0.15, 0.35, 0.55, 0.45), Fill: true));
                shapes.Add(new PartRectShape(rx, ry, rw, rh, new RgbColor(0.85, 0.85, 0.88, 0.90), Fill: false));
                break;

            case SilkCircle circ:
                hasExplicitBodyShape = true;
                var center = circ.ControlPoints[0];
                var edge = circ.ControlPoints[1];
                double radius = double.Hypot(edge.X - center.X, edge.Y - center.Y);
                shapes.Add(new PartCircleShape(center.X - originX, center.Y - originY, radius, new RgbColor(0.22, 0.22, 0.25, 0.45), Fill: true));
                shapes.Add(new PartCircleShape(center.X - originX, center.Y - originY, radius, new RgbColor(0.85, 0.85, 0.88, 0.90), Fill: false));
                break;
            case SilkText txt:
                var tp = txt.ControlPoints[0];
                shapes.Add(new PartTextShape(
                               X: tp.X - originX,
                               Y: tp.Y - originY,
                               Text: txt.Text,
                               FontSizeMm: txt.FontSizeMm,
                               RotationQuarterTurns: txt.RotationQuarterTurns,
                               Color: new RgbColor(0.95, 0.95, 0.97, 0.95)
                           ));
                break;


            case LineSegmentComponent line: // SilkLine, CopperTrace, or Jumper outlines
                var a = line.ControlPoints[0];
                var b = line.ControlPoints[1];
                shapes.Add(new PartLineShape(
                               X1: a.X - originX, Y1: a.Y - originY,
                               X2: b.X - originX, Y2: b.Y - originY,
                               Width: 2.0,
                               Color: new RgbColor(0.85, 0.85, 0.88, 0.90)
                           ));
                break;
            }
        }

        // Only auto-generate a bounding rectangle if the user didn't draw their own SilkRect or SilkCircle
        if (!hasExplicitBodyShape)
        {
            double minX = allPoints.Min(p => p.X) - originX - 10;
            double minY = allPoints.Min(p => p.Y) - originY - 10;
            double maxX = allPoints.Max(p => p.X) - originX + 10;
            double maxY = allPoints.Max(p => p.Y) - originY + 10;

            shapes.Insert(0, new PartRectShape(
                              X: minX,
                              Y: minY,
                              Width: maxX - minX,
                              Height: maxY - minY,
                              Color: new RgbColor(0.15, 0.35, 0.55, 0.40),
                              Fill: true
                          ));
        }

        return new PartDefinition
        {
            Id = id,
            DisplayName = displayName,
            Category = category,
            Pins = pins,
            Shapes = shapes
        };
    }

    public static string SerializePartToXml(PartDefinition def)
    {
        var root = new XElement("PartDefinition",
                                new XAttribute("Id", def.Id),
                                new XAttribute("Name", def.DisplayName),
                                new XAttribute("Category", def.Category)
                               );

        foreach (var pin in def.Pins)
{
    var pinEl = new XElement("Pin",
        new XAttribute("X", pin.OffsetX.ToString(CultureInfo.InvariantCulture)),
        new XAttribute("Y", pin.OffsetY.ToString(CultureInfo.InvariantCulture)),
        new XAttribute("PadMm", pin.PadDiameterMm.ToString("0.##", CultureInfo.InvariantCulture)),
        new XAttribute("HoleMm", pin.HoleDiameterMm.ToString("0.##", CultureInfo.InvariantCulture)));

    if (pin.Shape == PadShape.Rect)
    {
        pinEl.Add(new XAttribute("Shape", "Rect"));
        pinEl.Add(new XAttribute("HeightMm", (pin.PadHeightMm ?? pin.PadDiameterMm).ToString("0.##", CultureInfo.InvariantCulture)));
    }
    else if (pin.Shape != PadShape.Round)
    {
        pinEl.Add(new XAttribute("Shape", pin.Shape.ToString()));
        pinEl.Add(new XAttribute("Rotation", pin.RotationQuarterTurns));
    }
    root.Add(pinEl);
}



        foreach (var shape in def.Shapes)
        {
            switch (shape)
            {
            case PartRectShape r:
                root.Add(new XElement("Rect",
                                      new XAttribute("X", r.X.ToString(CultureInfo.InvariantCulture)),
                                      new XAttribute("Y", r.Y.ToString(CultureInfo.InvariantCulture)),
                                      new XAttribute("Width", r.Width.ToString(CultureInfo.InvariantCulture)),
                                      new XAttribute("Height", r.Height.ToString(CultureInfo.InvariantCulture)),
                                      new XAttribute("Color", ToHexColor(r.Color)),
                                      new XAttribute("Fill", r.Fill)));
                break;

            case PartCircleShape c:
                root.Add(new XElement("Circle",
                                      new XAttribute("X", c.CenterX.ToString(CultureInfo.InvariantCulture)),
                                      new XAttribute("Y", c.CenterY.ToString(CultureInfo.InvariantCulture)),
                                      new XAttribute("Radius", c.Radius.ToString(CultureInfo.InvariantCulture)),
                                      new XAttribute("Color", ToHexColor(c.Color)),
                                      new XAttribute("Fill", c.Fill)));
                break;

            case PartLineShape l:
                root.Add(new XElement("Line",
                                      new XAttribute("X1", l.X1.ToString(CultureInfo.InvariantCulture)),
                                      new XAttribute("Y1", l.Y1.ToString(CultureInfo.InvariantCulture)),
                                      new XAttribute("X2", l.X2.ToString(CultureInfo.InvariantCulture)),
                                      new XAttribute("Y2", l.Y2.ToString(CultureInfo.InvariantCulture)),
                                      new XAttribute("Width", l.Width.ToString(CultureInfo.InvariantCulture)),
                                      new XAttribute("Color", ToHexColor(l.Color))));
                break;
            case PartTextShape t:
                root.Add(new XElement("Text",
                                      new XAttribute("X", t.X.ToString(CultureInfo.InvariantCulture)),
                                      new XAttribute("Y", t.Y.ToString(CultureInfo.InvariantCulture)),
                                      new XAttribute("Value", t.Text),
                                      new XAttribute("FontSizeMm", t.FontSizeMm.ToString("0.##", CultureInfo.InvariantCulture)),
                                      new XAttribute("Rotation", t.RotationQuarterTurns),
                                      new XAttribute("Color", ToHexColor(t.Color))));
                break;

            }
        }

        return new XDocument(new XDeclaration("1.0", "utf-8", "yes"), root).ToString();
    }

    private static string ToHexColor(RgbColor c) =>
    $"#{(byte)(c.R * 255):X2}{(byte)(c.G * 255):X2}{(byte)(c.B * 255):X2}{(byte)(c.A * 255):X2}";
}
