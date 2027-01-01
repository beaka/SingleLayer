using System.Globalization;
using System.Text;

namespace SingleLayer.Core;

public sealed record GCodeExportOptions(
    double ToolDiameterMm = 0.2,      // V-bit tip effective cutting width (mm)
    double CutDepthMm = -0.08,        // Copper isolation cut Z depth (mm)
    double SafeZMm = 2.0,             // Rapid clearance height above board (mm)
    double FeedRateMmMin = 300.0,     // XY milling feed rate (mm/min)
    double PlungeRateMmMin = 100.0,   // Z plunge feed rate (mm/min)
    double DrillDepthMm = -1.8,       // Through-board drill Z depth (mm)
    bool MirrorHorizontal = true      // True for bottom-side copper facing up on CNC bed
);

public static class GCodeExporter
{
    private const double PxPerMm = 200.0 / 25.4; // 200 DPI internal coordinate grid

    public static void ExportIsolationGCode(Project project, string etchFilePath, GCodeExportOptions? options = null, string? drillFilePath = null)
    {
        options ??= new GCodeExportOptions();

        var board = project.Components.OfType<BoardBaseComponent>().FirstOrDefault();
        double boardWMm = (board?.Width.ToPixels() ?? 1000.0) / PxPerMm;
        double boardHMm = (board?.Height.ToPixels() ?? 800.0) / PxPerMm;

        // 0.05 mm grid resolution gives crisp 508 DPI isolation paths in ~20ms
        const double stepMm = 0.05;
        int cols = Math.Max(10, (int)Math.Ceiling(boardWMm / stepMm) + 4);
        int rows = Math.Max(10, (int)Math.Ceiling(boardHMm / stepMm) + 4);

        var copperMask = new bool[cols, rows];
        double inflateMm = options.ToolDiameterMm / 2.0;

        double MapX(double px)
        {
            double xMm = px / PxPerMm;
            return options.MirrorHorizontal ? (boardWMm - xMm) : xMm;
        }
        double MapY(double px) => (boardHMm - (px / PxPerMm)); // CNC Y+ goes up from bottom-left origin

        void FillCircleMm(double cx, double cy, double rMm)
        {
            double r = rMm + inflateMm;
            int minC = Math.Max(1, (int)Math.Floor((cx - r) / stepMm));
            int maxC = Math.Min(cols - 2, (int)Math.Ceiling((cx + r) / stepMm));
            int minR = Math.Max(1, (int)Math.Floor((cy - r) / stepMm));
            int maxR = Math.Min(rows - 2, (int)Math.Ceiling((cy + r) / stepMm));

            for (int c = minC; c <= maxC; c++)
                for (int row = minR; row <= maxR; row++)
                {
                    if (double.Hypot(c * stepMm - cx, row * stepMm - cy) <= r)
                        copperMask[c, row] = true;
                }
        }

        void FillCapsuleMm(double x1, double y1, double x2, double y2, double halfWidthMm)
        {
            double r = halfWidthMm + inflateMm;
            int minC = Math.Max(1, (int)Math.Floor((Math.Min(x1, x2) - r) / stepMm));
            int maxC = Math.Min(cols - 2, (int)Math.Ceiling((Math.Max(x1, x2) + r) / stepMm));
            int minR = Math.Max(1, (int)Math.Floor((Math.Min(y1, y2) - r) / stepMm));
            int maxR = Math.Min(rows - 2, (int)Math.Ceiling((Math.Max(y1, y2) + r) / stepMm));

            for (int c = minC; c <= maxC; c++)
                for (int row = minR; row <= maxR; row++)
                {
                    if (DistToSeg(c * stepMm, row * stepMm, x1, y1, x2, y2) <= r)
                        copperMask[c, row] = true;
                }
        }

        void AddPadShape(Point2D centerPx, double widthMm, PadShape shape, int rotTurns)
        {
            double cx = MapX(centerPx.X);
            double cy = MapY(centerPx.Y);
            if (shape == PadShape.Stadium)
            {
                double halfSpan = (widthMm * 1.65 - widthMm) / 2.0;
                bool horiz = (rotTurns % 2) == 0;
                double dx = horiz ? halfSpan : 0;
                double dy = horiz ? 0 : halfSpan;
                FillCapsuleMm(cx - dx, cy - dy, cx + dx, cy + dy, widthMm / 2.0);
            }
            else
            {
                FillCircleMm(cx, cy, widthMm / 2.0);
            }
        }

        var drillCentersMm = new List<(double X, double Y)>();

        // 1. Rasterize all bottom-copper geometry & collect drill holes
        foreach (var comp in project.Components)
        {
            switch (comp)
            {
            case CopperTrace trace:
                FillCapsuleMm(
                    MapX(trace.ControlPoints[0].X), MapY(trace.ControlPoints[0].Y),
                    MapX(trace.ControlPoints[1].X), MapY(trace.ControlPoints[1].Y),
                    (trace.Thickness.ToPixels() / PxPerMm) / 2.0);
                break;

            case SolderPad pad:
                AddPadShape(pad.ControlPoints[0], pad.OuterDiameter.ToPixels() / PxPerMm, pad.Shape, pad.RotationQuarterTurns);
                drillCentersMm.Add((MapX(pad.ControlPoints[0].X), MapY(pad.ControlPoints[0].Y)));
                break;

            case DipIc ic:
                foreach (var p in ic.GetPinPositions())
                {
                    AddPadShape(p, 1.35, PadShape.Stadium, ic.RotationQuarterTurns);
                    drillCentersMm.Add((MapX(p.X), MapY(p.Y)));
                }
                break;

            case PinHeader hdr:
                foreach (var p in hdr.GetPinPositions())
                {
                    AddPadShape(p, 2.0, PadShape.Round, 0);
                    drillCentersMm.Add((MapX(p.X), MapY(p.Y)));
                }
                break;

            case CustomPartComponent custom:
                foreach (var (pos, pinDef) in custom.GetTransformedPins())
                {
                    AddPadShape(pos, pinDef.PadDiameterMm, pinDef.Shape, pinDef.RotationQuarterTurns + custom.RotationQuarterTurns);
                    drillCentersMm.Add((MapX(pos.X), MapY(pos.Y)));
                }
                break;
            }
        }

        // 2. Extract isolation contours via Marching Squares edge chaining
        var edges = new Dictionary<(int x, int y), List<(int x, int y)>>();
        void AddEdge((int x, int y) a, (int x, int y) b)
        {
            if (!edges.TryGetValue(a, out var list))
            {
                list = [];
                edges[a] = list;
            }
            list.Add(b);
        }

        // Grid vertices are doubled (2x) so midpoints between cells are exact integers
        for (int c = 0; c < cols - 1; c++)
            for (int r = 0; r < rows - 1; r++)
            {
                int state = (copperMask[c, r] ? 1 : 0)
                            | (copperMask[c + 1, r] ? 2 : 0)
                            | (copperMask[c + 1, r + 1] ? 4 : 0)
                            | (copperMask[c, r + 1] ? 8 : 0);

                var bottom = (2 * c + 1, 2 * r);
                var right  = (2 * c + 2, 2 * r + 1);
                var top    = (2 * c + 1, 2 * r + 2);
                var left   = (2 * c,     2 * r + 1);

                switch (state)
                {
                case 1:
                case 14:
                    AddEdge(left, bottom);
                    break;
                case 2:
                case 13:
                    AddEdge(bottom, right);
                    break;
                case 3:
                case 12:
                    AddEdge(left, right);
                    break;
                case 4:
                case 11:
                    AddEdge(right, top);
                    break;
                case 5:
                    AddEdge(left, top);
                    AddEdge(bottom, right);
                    break;
                case 6:
                case 9:
                    AddEdge(bottom, top);
                    break;
                case 7:
                case 8:
                    AddEdge(top, left);
                    break;
                case 10:
                    AddEdge(left, bottom);
                    AddEdge(right, top);
                    break;
                }
            }

        var loops = new List<List<(double X, double Y)>>();
        while (edges.Count > 0)
        {
            var startKey = edges.Keys.First();
            var loop = new List<(int x, int y)> { startKey };
            var curr = startKey;

            while (edges.TryGetValue(curr, out var nextList) && nextList.Count > 0)
            {
                var next = nextList[^1];
                nextList.RemoveAt(nextList.Count - 1);
                if (nextList.Count == 0) edges.Remove(curr);

                loop.Add(next);
                curr = next;
                if (curr == startKey) break;
            }

            if (loop.Count >= 4)
            {
                // Merge collinear segments so G-code files stay compact and smooth
                var simplified = new List<(double X, double Y)>();
                for (int i = 0; i < loop.Count; i++)
                {
                    if (i > 0 && i < loop.Count - 1)
                    {
                        int dx1 = loop[i].x - loop[i - 1].x;
                        int dy1 = loop[i].y - loop[i - 1].y;
                        int dx2 = loop[i + 1].x - loop[i].x;
                        int dy2 = loop[i + 1].y - loop[i].y;
                        if (dx1 * dy2 == dy1 * dx2) continue;
                    }
                    simplified.Add((loop[i].x * 0.5 * stepMm, loop[i].y * 0.5 * stepMm));
                }
                if (simplified.Count >= 3)
                    loops.Add(simplified);
            }
        }

        // 3. Write Isolation Milling G-Code (.nc / .gcode)
        var sb = new StringBuilder();
        sb.AppendLine($"(SingleLayer Isolation Milling G-Code - {project.Title})");
        sb.AppendLine($"(Board: {boardWMm:0.0}mm x {boardHMm:0.0}mm | Tool: {options.ToolDiameterMm:0.00}mm | Mirrored: {options.MirrorHorizontal})");
        sb.AppendLine("G21 (Metric mm)");
        sb.AppendLine("G90 (Absolute positioning)");
        sb.AppendLine($"G0 Z{F(options.SafeZMm)}");
        sb.AppendLine("M3 S10000 (Spindle on)");
        sb.AppendLine("G4 P1.0");

        foreach (var loop in loops)
        {
            sb.AppendLine($"G0 X{F(loop[0].X)} Y{F(loop[0].Y)}");
            sb.AppendLine($"G1 Z{F(options.CutDepthMm)} F{F(options.PlungeRateMmMin)}");
            for (int i = 1; i < loop.Count; i++)
                sb.AppendLine($"G1 X{F(loop[i].X)} Y{F(loop[i].Y)} F{F(options.FeedRateMmMin)}");
            sb.AppendLine($"G0 Z{F(options.SafeZMm)}");
        }
        sb.AppendLine("M5 (Spindle off)");
        sb.AppendLine("G0 X0.000 Y0.000");
        sb.AppendLine("M2");
        File.WriteAllText(etchFilePath, sb.ToString());
// 4. Write Matching CNC Drill File if requested
        if (!string.IsNullOrEmpty(drillFilePath))
        {
            var dsb = new StringBuilder();
            dsb.AppendLine($"(SingleLayer CNC Drill File - {project.Title})");
            dsb.AppendLine($"(Total Holes: {drillCentersMm.Count} | Mirrored: {options.MirrorHorizontal})");
            dsb.AppendLine("G21");
            dsb.AppendLine("G90");
            dsb.AppendLine($"G0 Z{F(options.SafeZMm)}");
            dsb.AppendLine("M3 S10000");
            dsb.AppendLine("G4 P1.0");
            foreach (var (hx, hy) in drillCentersMm)
            {
                dsb.AppendLine($"G0 X{F(hx)} Y{F(hy)}");
                dsb.AppendLine($"G1 Z{F(options.DrillDepthMm)} F{F(options.PlungeRateMmMin)}");
                dsb.AppendLine($"G0 Z{F(options.SafeZMm)}");
            }
            dsb.AppendLine("M5");
            dsb.AppendLine("G0 X0.000 Y0.000");
            dsb.AppendLine("M2");
            File.WriteAllText(drillFilePath, dsb.ToString());
        }
    }
    private static string F(double val) => val.ToString("0.000", CultureInfo.InvariantCulture);
    private static double DistToSeg(double px, double py, double x1, double y1, double x2, double y2)
    {
        double dx = x2 - x1;
        double dy = y2 - y1;
        double lenSq = dx * dx + dy * dy;
        if (lenSq == 0) return double.Hypot(px - x1, py - y1);
        double t = Math.Clamp(((px - x1) * dx + (py - y1) * dy) / lenSq, 0.0, 1.0);
        return double.Hypot(px - (x1 + t * dx), py - (y1 + t * dy));
    }
}
