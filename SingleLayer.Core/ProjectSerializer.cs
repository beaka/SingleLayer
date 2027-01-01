using System.Globalization;
using System.Xml.Linq;

namespace SingleLayer.Core;

public static class ProjectSerializer
{
    public static string SerializeToXml(Project project)
    {
        var root = new XElement("SingleLayerProject",
                                new XAttribute("Title", project.Title),
                                new XAttribute("GridValue", project.GridSpacing.Value.ToString(CultureInfo.InvariantCulture)),
                                new XAttribute("GridUnit", project.GridSpacing.Unit.ToString()),
                                new XAttribute("DefaultTool", project.DefaultToolName)
                               );

        foreach (var comp in project.Components)
        {
            var el = comp switch
        {
            BoardBaseComponent b => new XElement("Board",
                                                 new XAttribute("Name", b.Name),
                                                 new XAttribute("Material", b.Material.ToString()),
                                                 new XAttribute("Width", b.Width.Value.ToString(CultureInfo.InvariantCulture)),
                                                 new XAttribute("Height", b.Height.Value.ToString(CultureInfo.InvariantCulture)),
                                                 new XAttribute("Unit", b.Width.Unit.ToString()),
                                                 WritePoints(b.ControlPoints)),

                SolderPad pad => new XElement("SolderPad",
    new XAttribute("Name", pad.Name),
    new XAttribute("OuterMm", Size.FromPixels(pad.OuterDiameter.ToPixels(), SizeUnit.Millimeters).Value.ToString("0.###", CultureInfo.InvariantCulture)),
    new XAttribute("HoleMm", Size.FromPixels(pad.HoleDiameter.ToPixels(), SizeUnit.Millimeters).Value.ToString("0.###", CultureInfo.InvariantCulture)),
    new XAttribute("Shape", pad.Shape.ToString()),
    new XAttribute("Rotation", pad.RotationQuarterTurns),
    WritePoints(pad.ControlPoints)),

                CopperTrace t => new XElement("CopperTrace",
                                              new XAttribute("Name", t.Name),
                                              new XAttribute("WidthMm", Size.FromPixels(t.Thickness.ToPixels(), SizeUnit.Millimeters).Value.ToString(CultureInfo.InvariantCulture)),
                                              WritePoints(t.ControlPoints)),

                Jumper j => new XElement("Jumper",
                                         new XAttribute("Name", j.Name),
                                         new XAttribute("GaugeMm", Size.FromPixels(j.Thickness.ToPixels(), SizeUnit.Millimeters).Value.ToString(CultureInfo.InvariantCulture)),
                                         WritePoints(j.ControlPoints)),

                DipIc ic => new XElement("DipIc",
                                         new XAttribute("Name", ic.Name),
                                         new XAttribute("PinCount", ic.PinCount),
                                         new XAttribute("Rotation", ic.RotationQuarterTurns),
                                         WritePoints(ic.ControlPoints)),
                                         
SmdPad smdPad => new XElement("SmdPad",
    new XAttribute("Name", smdPad.Name),
    new XAttribute("WidthMm", Size.FromPixels(smdPad.PadWidth.ToPixels(), SizeUnit.Millimeters).Value.ToString("0.###", CultureInfo.InvariantCulture)),
    new XAttribute("HeightMm", Size.FromPixels(smdPad.PadHeight.ToPixels(), SizeUnit.Millimeters).Value.ToString("0.###", CultureInfo.InvariantCulture)),
    new XAttribute("Rotation", smdPad.RotationQuarterTurns),
    WritePoints(smdPad.ControlPoints)),

SmdFootprint smdPart => new XElement("SmdFootprint",
    new XAttribute("Name", smdPart.Name),
    new XAttribute("Package", smdPart.PackageType),
    new XAttribute("Rotation", smdPart.RotationQuarterTurns),
    WritePoints(smdPart.ControlPoints)),


                AxialResistor r => new XElement("AxialResistor",
                                                new XAttribute("Name", r.Name),
                                                new XAttribute("ValueLabel", r.ValueLabel),
                                                new XAttribute("WidthMm", Size.FromPixels(r.Thickness.ToPixels(), SizeUnit.Millimeters).Value.ToString(CultureInfo.InvariantCulture)),
                                                WritePoints(r.ControlPoints)),

                PinHeader h => new XElement("PinHeader",
                                            new XAttribute("Name", h.Name),
                                            new XAttribute("PinCount", h.PinCount),
                                            new XAttribute("Horizontal", h.Horizontal),
                                            new XAttribute("Rotation", h.RotationQuarterTurns),
                                            WritePoints(h.ControlPoints)),

                TrackCut tc => new XElement("TrackCut",
                                            new XAttribute("Name", tc.Name),
                                            new XAttribute("DiameterMm", Size.FromPixels(tc.Diameter.ToPixels(), SizeUnit.Millimeters).Value.ToString(CultureInfo.InvariantCulture)),
                                            WritePoints(tc.ControlPoints)),
                SilkLine sl => new XElement("SilkLine", new XAttribute("Name", sl.Name), WritePoints(sl.ControlPoints)),
                SilkRect sr => new XElement("SilkRect", new XAttribute("Name", sr.Name), WritePoints(sr.ControlPoints)),
                SilkCircle sc => new XElement("SilkCircle", new XAttribute("Name", sc.Name), WritePoints(sc.ControlPoints)),



                CustomPartComponent cp => new XElement("CustomPart",
                                                       new XAttribute("PartId", cp.Definition.Id),
                                                       new XAttribute("Name", cp.Name),
                                                       new XAttribute("Rotation", cp.RotationQuarterTurns),
                                                       WritePoints(cp.ControlPoints)),

                SilkText st => new XElement("SilkText",
                                            new XAttribute("Name", st.Name),
                                            new XAttribute("Text", st.Text),
                                            new XAttribute("FontSizeMm", st.FontSizeMm.ToString(CultureInfo.InvariantCulture)),
                                            new XAttribute("Rotation", st.RotationQuarterTurns),
                                            WritePoints(st.ControlPoints)),



                _ => null
            };

            if (el != null) root.Add(el);
        }

        return new XDocument(new XDeclaration("1.0", "utf-8", "yes"), root).ToString();
    }

    private static CustomPartComponent? CreateCustomPart(XElement el, string name, List<Point2D> pts, PartLibrary? library)
    {
        string? partId = (string?)el.Attribute("PartId");
        if (string.IsNullOrEmpty(partId) || library == null)
        {
            Console.WriteLine($"Warning: Cannot load CustomPart '{name}' (PartId='{partId}', library is null={library == null})");
            return null;
        }

        var def = library.Find(partId);
        if (def == null)
        {
            Console.WriteLine($"Warning: CustomPart '{name}' references unknown PartId '{partId}'. Loaded IDs: {string.Join(", ", library.All.Select(p => p.Id))}");
            return null;
        }

        return new CustomPartComponent(def, pts[0])
        {
            Name = name,
            RotationQuarterTurns = int.Parse((string?)el.Attribute("Rotation") ?? "0", CultureInfo.InvariantCulture)
        };
    }


    public static Project DeserializeFromXml(string xml, PartLibrary? library = null)
    {
        var doc = XDocument.Parse(xml);
        var root = doc.Root ?? throw new InvalidDataException("Missing root SingleLayerProject element.");

        var gridUnit = Enum.Parse<SizeUnit>((string?)root.Attribute("GridUnit") ?? nameof(SizeUnit.Inches));
        double gridVal = double.Parse((string?)root.Attribute("GridValue") ?? "0.1", CultureInfo.InvariantCulture);

        var project = new Project
        {
            Title = (string?)root.Attribute("Title") ?? "Untitled Board",
            GridSpacing = new Size(gridVal, gridUnit),
            DefaultToolName = (string?)root.Attribute("DefaultTool") ?? "CopperTrace"
        };

        foreach (var el in root.Elements())
        {
            var pts = ReadPoints(el);
            string name = (string?)el.Attribute("Name") ?? el.Name.LocalName;

            ISingleLayerComponent? comp = el.Name.LocalName switch
        {
            "Board" => CreateBoard(el, name, pts),
                "SolderPad" => new SolderPad(
    pts[0],
    Size.Mm(ParseDouble(el, "OuterMm", 2.2)),
    Size.Mm(ParseDouble(el, "HoleMm", 0.9)),
    Enum.TryParse<PadShape>((string?)el.Attribute("Shape"), out var shape) ? shape : PadShape.Round)
{
    Name = name,
    RotationQuarterTurns = int.Parse((string?)el.Attribute("Rotation") ?? "0", CultureInfo.InvariantCulture)
},

                "CopperTrace" => new CopperTrace(
                    pts[0], pts[1],
                    Size.Mm(ParseDouble(el, "WidthMm", 1.2))) { Name = name },

                "Jumper" => new Jumper(pts[0], pts[1])
                {
                    Name = name,
                    Thickness = Size.Mm(ParseDouble(el, "GaugeMm", 0.8))
                },

                "DipIc" => new DipIc(
                    pts[0],
                    int.Parse((string?)el.Attribute("PinCount") ?? "8", CultureInfo.InvariantCulture), name)
                {
                    RotationQuarterTurns = int.Parse((string?)el.Attribute("Rotation") ?? "0", CultureInfo.InvariantCulture)
                },
                
                "SmdPad" => new SmdPad(
    pts[0],
    Size.Mm(ParseDouble(el, "WidthMm", 1.4)),
    Size.Mm(ParseDouble(el, "HeightMm", 1.5)))
{
    Name = name,
    RotationQuarterTurns = int.Parse((string?)el.Attribute("Rotation") ?? "0", CultureInfo.InvariantCulture)
},

"SmdFootprint" => new SmdFootprint(
    pts[0],
    (string?)el.Attribute("Package") ?? "SMD-0805")
{
    Name = name,
    RotationQuarterTurns = int.Parse((string?)el.Attribute("Rotation") ?? "0", CultureInfo.InvariantCulture)
},


                "AxialResistor" => new AxialResistor(
                    pts[0], pts[1],
                    (string?)el.Attribute("ValueLabel") ?? "10k")
                {
                    Name = name,
                    Thickness = Size.Mm(ParseDouble(el, "WidthMm", 2.5))
                },

                "PinHeader" => new PinHeader(
                    pts[0],
                    int.Parse((string?)el.Attribute("PinCount") ?? "4", CultureInfo.InvariantCulture),
                    bool.Parse((string?)el.Attribute("Horizontal") ?? "false"))
                {
                    Name = name,
                    RotationQuarterTurns = int.Parse((string?)el.Attribute("Rotation") ?? "0", CultureInfo.InvariantCulture)
                },

                "TrackCut" => new TrackCut(
                    pts[0],
                    Size.Mm(ParseDouble(el, "DiameterMm", 2.1))) { Name = name },

                "SilkLine" => new SilkLine(pts[0], pts[1]) { Name = name },
                "SilkRect" => new SilkRect(pts[0], pts[1]) { Name = name },
                "SilkCircle" => new SilkCircle(pts[0], pts[1]) { Name = name },

                "SilkText" => new SilkText(
                    pts[0],
                    (string?)el.Attribute("Text") ?? "R1",
                    ParseDouble(el, "FontSizeMm", 1.8))
                {
                    Name = name,
                    RotationQuarterTurns = int.Parse((string?)el.Attribute("Rotation") ?? "0", CultureInfo.InvariantCulture)
                },

                "CustomPart" => CreateCustomPart(el, name, pts, library),

                _ => null
            };

            if (comp != null) project.AddComponent(comp);
        }

        return project;
    }


    public static void SaveToFile(Project project, string filePath) =>
    File.WriteAllText(filePath, SerializeToXml(project));

    public static Project LoadFromFile(string filePath, PartLibrary? library = null) =>
    DeserializeFromXml(File.ReadAllText(filePath), library);


    private static BoardBaseComponent CreateBoard(XElement el, string name, List<Point2D> pts)
    {
        var unit = Enum.Parse<SizeUnit>((string?)el.Attribute("Unit") ?? nameof(SizeUnit.Millimeters));
        double w = ParseDouble(el, "Width", 100);
        double h = ParseDouble(el, "Height", 80);
        var mat = Enum.Parse<BoardMaterial>((string?)el.Attribute("Material") ?? nameof(BoardMaterial.CopperCladSingleSided));

        var board = new BoardBaseComponent(name, new Size(w, unit), new Size(h, unit), mat);
        if (pts.Count >= 2)
        {
            board.MoveControlPoint(0, pts[0]);
            board.MoveControlPoint(1, pts[1]);
        }
        return board;
    }

    private static IEnumerable<XElement> WritePoints(IReadOnlyList<Point2D> points) =>
    points.Select(p => new XElement("Pt",
                                    new XAttribute("X", p.X.ToString(CultureInfo.InvariantCulture)),
                                    new XAttribute("Y", p.Y.ToString(CultureInfo.InvariantCulture))));

    private static List<Point2D> ReadPoints(XElement parent) =>
    parent.Elements("Pt")
    .Select(pt => new Point2D(
        double.Parse((string?)pt.Attribute("X") ?? "0", CultureInfo.InvariantCulture),
        double.Parse((string?)pt.Attribute("Y") ?? "0", CultureInfo.InvariantCulture)))
    .ToList();

    private static double ParseDouble(XElement el, string attr, double fallback) =>
    double.TryParse((string?)el.Attribute(attr), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : fallback;
}
