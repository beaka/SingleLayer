namespace SingleLayer.Core;

public static class SingleTraceRouter
{
    public static List<Point2D> RouteTrace(
        Project project,
        Point2D start,
        Point2D end,
        double traceWidthMm = 1.2,
        double clearanceMm = 0.5,
        double stepPx = 10.0) // 10px = 0.05" (1.27mm) routing grid
    {
        var board = project.Components.OfType<BoardBaseComponent>().FirstOrDefault();
        double boardW = board?.Width.ToPixels() ?? 1000.0;
        double boardH = board?.Height.ToPixels() ?? 800.0;

        int cols = Math.Max(10, (int)Math.Ceiling(boardW / stepPx) + 1);
        int rows = Math.Max(10, (int)Math.Ceiling(boardH / stepPx) + 1);

        int startCol = Math.Clamp((int)Math.Round(start.X / stepPx), 0, cols - 1);
        int startRow = Math.Clamp((int)Math.Round(start.Y / stepPx), 0, rows - 1);
        int endCol = Math.Clamp((int)Math.Round(end.X / stepPx), 0, cols - 1);
        int endRow = Math.Clamp((int)Math.Round(end.Y / stepPx), 0, rows - 1);

        var blocked = new bool[cols, rows];
        double halfTracePx = Size.Mm(traceWidthMm).ToPixels() / 2.0;
        double clearancePx = Size.Mm(clearanceMm).ToPixels();

        void BlockCircle(Point2D center, double radiusPx)
        {
            double totalR = radiusPx + halfTracePx + clearancePx;
            int minC = Math.Max(0, (int)Math.Floor((center.X - totalR) / stepPx));
            int maxC = Math.Min(cols - 1, (int)Math.Ceiling((center.X + totalR) / stepPx));
            int minR = Math.Max(0, (int)Math.Floor((center.Y - totalR) / stepPx));
            int maxR = Math.Min(rows - 1, (int)Math.Ceiling((center.Y + totalR) / stepPx));

            for (int c = minC; c <= maxC; c++)
                for (int r = minR; r <= maxR; r++)
                {
                    if (double.Hypot(c * stepPx - center.X, r * stepPx - center.Y) <= totalR)
                        blocked[c, r] = true;
                }
        }

        void BlockSegment(Point2D a, Point2D b, double segHalfWidthPx)
        {
            double totalR = segHalfWidthPx + halfTracePx + clearancePx;
            int minC = Math.Max(0, (int)Math.Floor((Math.Min(a.X, b.X) - totalR) / stepPx));
            int maxC = Math.Min(cols - 1, (int)Math.Ceiling((Math.Max(a.X, b.X) + totalR) / stepPx));
            int minR = Math.Max(0, (int)Math.Floor((Math.Min(a.Y, b.Y) - totalR) / stepPx));
            int maxR = Math.Min(rows - 1, (int)Math.Ceiling((Math.Max(a.Y, b.Y) + totalR) / stepPx));

            for (int c = minC; c <= maxC; c++)
                for (int r = minR; r <= maxR; r++)
                {
                    if (DistanceToSegment(new Point2D(c * stepPx, r * stepPx), a, b) <= totalR)
                        blocked[c, r] = true;
                }
        }

        // 1. Populate obstacle map from existing copper traces, pads, and component pins
        foreach (var comp in project.Components)
        {
            switch (comp)
            {
            case CopperTrace trace:
                BlockSegment(trace.ControlPoints[0], trace.ControlPoints[1], trace.Thickness.ToPixels() / 2.0);
                break;
            case SolderPad pad:
                if (pad.Shape == PadShape.Stadium)
                {
                    double wPx = pad.OuterDiameter.ToPixels();
                    double halfSpan = (wPx * 1.65 - wPx) / 2.0;
                    var c = pad.ControlPoints[0];
                    bool horiz = (pad.RotationQuarterTurns % 2) == 0;
                    var a = horiz ? new Point2D(c.X - halfSpan, c.Y) : new Point2D(c.X, c.Y - halfSpan);
                    var b = horiz ? new Point2D(c.X + halfSpan, c.Y) : new Point2D(c.X, c.Y + halfSpan);
                    BlockSegment(a, b, wPx / 2.0);
                }
                else
                {
                    BlockCircle(pad.ControlPoints[0], pad.OuterDiameter.ToPixels() / 2.0);
                }
                break;

            case SmdPad smdPad:
                double sw = smdPad.PadWidth.ToPixels();
                double sh = smdPad.PadHeight.ToPixels();
                if (smdPad.RotationQuarterTurns % 2 != 0) (sw, sh) = (sh, sw);
                BlockCircle(smdPad.ControlPoints[0], Math.Max(sw, sh) / 2.0);
                break;

            case SmdFootprint smdPart:
                foreach (var (center, wPx, hPx) in smdPart.GetTransformedPads())
                    BlockCircle(center, Math.Max(wPx, hPx) / 2.0);
                break;


            case DipIc ic:
                double dipW = Size.Mm(1.35).ToPixels();
                double dipHalfSpan = (Size.Mm(2.40).ToPixels() - dipW) / 2.0;
                bool dipHoriz = (ic.RotationQuarterTurns % 2) == 0;
                foreach (var p in ic.GetPinPositions())
                {
                    var a = dipHoriz ? new Point2D(p.X - dipHalfSpan, p.Y) : new Point2D(p.X, p.Y - dipHalfSpan);
                    var b = dipHoriz ? new Point2D(p.X + dipHalfSpan, p.Y) : new Point2D(p.X, p.Y + dipHalfSpan);
                    BlockSegment(a, b, dipW / 2.0);
                }
                break;
            case PinHeader hdr:
                foreach (var p in hdr.GetPinPositions())
                    BlockCircle(p, Size.Mm(2.0).ToPixels() / 2.0);
                break;
            case CustomPartComponent custom:
                foreach (var (pos, pinDef) in custom.GetTransformedPins())
                {
                    double wPx = Size.Mm(pinDef.PadDiameterMm).ToPixels();
                    if (pinDef.Shape == PadShape.Stadium)
                    {
                        double halfSpan = (wPx * 1.65 - wPx) / 2.0;
                        bool horiz = ((pinDef.RotationQuarterTurns + custom.RotationQuarterTurns) % 2) == 0;
                        var a = horiz ? new Point2D(pos.X - halfSpan, pos.Y) : new Point2D(pos.X, pos.Y - halfSpan);
                        var b = horiz ? new Point2D(pos.X + halfSpan, pos.Y) : new Point2D(pos.X, pos.Y + halfSpan);
                        BlockSegment(a, b, wPx / 2.0);
                    }
                    else
                    {
                        BlockCircle(pos, wPx / 2.0);
                    }
                }
                break;

            }
        }

        // 2. Carve out small escape zones around exact start and end pins
        //void UnblockEndpoint(Point2D pt)
        //{
            //double escapeR = Size.Mm(1.6).ToPixels() + clearancePx;
            //for (int c = 0; c < cols; c++)
                //for (int r = 0; r < rows; r++)
                //{
                    //if (double.Hypot(c * stepPx - pt.X, r * stepPx - pt.Y) <= escapeR)
                        //blocked[c, r] = false;
                //}
        //}
        
        void UnblockEndpoint(Point2D pt)
{
    double maxSafeR = Size.Mm(2.1).ToPixels(); // Stay clear of adjacent 2.54mm DIP pins
    double escapeR = Math.Min(maxSafeR, Size.Mm(1.4).ToPixels() + clearancePx);
    for (int c = 0; c < cols; c++)
        for (int r = 0; r < rows; r++)
        {
            if (double.Hypot(c * stepPx - pt.X, r * stepPx - pt.Y) <= escapeR)
                blocked[c, r] = false;
        }
}


        UnblockEndpoint(start);
        UnblockEndpoint(end);
        blocked[startCol, startRow] = false;
        blocked[endCol, endRow] = false;
        
        // 0 = Any (round pad), 1 = Horizontal stadium/DIP pad, 2 = Vertical stadium/DIP pad
int GetPinAxis(Point2D pt)
{
    foreach (var comp in project.Components)
    {
        switch (comp)
        {
            case DipIc ic when ic.GetPinPositions().Any(p => double.Hypot(p.X - pt.X, p.Y - pt.Y) < 2.0):
                return (ic.RotationQuarterTurns % 2) == 0 ? 1 : 2;

            case SolderPad pad when pad.Shape == PadShape.Stadium &&
                                    double.Hypot(pad.ControlPoints[0].X - pt.X, pad.ControlPoints[0].Y - pt.Y) < 2.0:
                return (pad.RotationQuarterTurns % 2) == 0 ? 1 : 2;

            case CustomPartComponent custom:
                foreach (var (pos, pinDef) in custom.GetTransformedPins())
                {
                    if (pinDef.Shape == PadShape.Stadium && double.Hypot(pos.X - pt.X, pos.Y - pt.Y) < 2.0)
                        return ((pinDef.RotationQuarterTurns + custom.RotationQuarterTurns) % 2) == 0 ? 1 : 2;
                }
                break;
        }
    }
    return 0;
}

bool hasExistingTraceAtStart = project.Components.OfType<CopperTrace>().Any(t =>
    double.Hypot(t.ControlPoints[0].X - start.X, t.ControlPoints[0].Y - start.Y) < 2.0 ||
    double.Hypot(t.ControlPoints[1].X - start.X, t.ControlPoints[1].Y - start.Y) < 2.0);


int startAxis = GetPinAxis(start);
int endAxis = GetPinAxis(end);


        // 3. 8-directional A* search with turn penalty
        var open = new PriorityQueue<(int c, int r, int dir), int>();
        var gScore = new Dictionary<(int c, int r), int>();
        var cameFrom = new Dictionary<(int c, int r), (int c, int r)>();

        var startNode = (startCol, startRow);
        gScore[startNode] = 0;
        open.Enqueue((startCol, startRow, -1), Heuristic(startCol, startRow, endCol, endRow));

        ReadOnlySpan<(int dc, int dr, int cost)> dirs =
            [
                (1, 0, 10), (-1, 0, 10), (0, 1, 10), (0, -1, 10),
                (1, 1, 14), (1, -1, 14), (-1, 1, 14), (-1, -1, 14)
            ];

        bool found = false;
        while (open.Count > 0)
        {
            var (cc, cr, prevDir) = open.Dequeue();
            if (cc == endCol && cr == endRow)
            {
                found = true;
                break;
            }

            int currentG = gScore[(cc, cr)];
            for (int d = 0; d < dirs.Length; d++)
            {
                int nc = cc + dirs[d].dc;
                int nr = cr + dirs[d].dr;
                if (nc < 0 || nc >= cols || nr < 0 || nr >= rows || blocked[nc, nr])
                    continue;

                // Prevent diagonal corner-cutting between two blocked adjacent cells
                //if (dirs[d].dc != 0 && dirs[d].dr != 0 && (blocked[cc + dirs[d].dc, cr] || blocked[cc, cr + dirs[d].dr]))
                    //continue;
                    // Prevent diagonal corner-cutting between two blocked adjacent cells
if (dirs[d].dc != 0 && dirs[d].dr != 0 && (blocked[cc + dirs[d].dc, cr] || blocked[cc, cr + dirs[d].dr]))
    continue;


                //int bendPenalty = (prevDir != -1 && prevDir != d) ? 4 : 0;
                //int tentativeG = currentG + dirs[d].cost + bendPenalty;
                
                int bendPenalty = (prevDir != -1 && prevDir != d) ? 4 : 0;

//// Prefer exiting start pad along its major axis
//if (cc == startCol && cr == startRow && startAxis != 0)
//{
    //bool matchesAxis = (startAxis == 1 && dirs[d].dr == 0) || (startAxis == 2 && dirs[d].dc == 0);
    //if (!matchesAxis) bendPenalty += 16;
//}

// Prefer exiting start pad along its major axis ONLY on the first trace from this pin
if (cc == startCol && cr == startRow && startAxis != 0 && !hasExistingTraceAtStart)
{
    bool matchesAxis = (startAxis == 1 && dirs[d].dr == 0) || (startAxis == 2 && dirs[d].dc == 0);
    if (!matchesAxis) bendPenalty += 16;
}

// Prefer entering end pad along its major axis (steps 45° one cell before the pin)
if (nc == endCol && nr == endRow && endAxis != 0)
{
    bool matchesAxis = (endAxis == 1 && dirs[d].dr == 0) || (endAxis == 2 && dirs[d].dc == 0);
    if (!matchesAxis) bendPenalty += 16;
}

int tentativeG = currentG + dirs[d].cost + bendPenalty;


                if (!gScore.TryGetValue((nc, nr), out int existingG) || tentativeG < existingG)
                {
                    gScore[(nc, nr)] = tentativeG;
                    cameFrom[(nc, nr)] = (cc, cr);
                    open.Enqueue((nc, nr, d), tentativeG + Heuristic(nc, nr, endCol, endRow));
                }
            }
        }

        if (!found) return [];

        // 4. Reconstruct grid path and simplify collinear runs
        var rawGridPts = new List<(int c, int r)>();
        var curr = (endCol, endRow);
        while (curr != startNode)
        {
            rawGridPts.Add(curr);
            curr = cameFrom[curr];
        }
        rawGridPts.Add(startNode);
        rawGridPts.Reverse();

        var simplified = new List<Point2D> { start };
        for (int i = 1; i < rawGridPts.Count - 1; i++)
        {
            int dc1 = rawGridPts[i].c - rawGridPts[i - 1].c;
            int dr1 = rawGridPts[i].r - rawGridPts[i - 1].r;
            int dc2 = rawGridPts[i + 1].c - rawGridPts[i].c;
            int dr2 = rawGridPts[i + 1].r - rawGridPts[i].r;

            if (dc1 != dc2 || dr1 != dr2)
                simplified.Add(new Point2D(rawGridPts[i].c * stepPx, rawGridPts[i].r * stepPx));
        }
        simplified.Add(end);
        
                // 5. Post-route stair-step & collinear cleanup
        bool IsSegmentClear(Point2D a, Point2D b)
        {
            double dist = double.Hypot(b.X - a.X, b.Y - a.Y);
            int samples = Math.Max(2, (int)Math.Ceiling(dist / (stepPx * 0.4)));
            for (int s = 1; s < samples; s++)
            {
                double t = (double)s / samples;
                double x = a.X + (b.X - a.X) * t;
                double y = a.Y + (b.Y - a.Y) * t;

                int c = Math.Clamp((int)Math.Round(x / stepPx), 0, cols - 1);
                int r = Math.Clamp((int)Math.Round(y / stepPx), 0, rows - 1);
                if (blocked[c, r])
                    return false;
            }
            return true;
        }

        // Preserve first/last axial stub when leaving/entering stadium/DIP pins
        int smoothStartIdx = (startAxis != 0 && simplified.Count > 3) ? 1 : 0;
        int smoothEndIdx = (endAxis != 0 && simplified.Count > 3) ? simplified.Count - 2 : simplified.Count - 1;

        var smoothed = new List<Point2D>();
        for (int k = 0; k < smoothStartIdx; k++)
            smoothed.Add(simplified[k]);

        int idx = smoothStartIdx;
        smoothed.Add(simplified[idx]);

        while (idx < smoothEndIdx)
        {
            int furthest = idx + 1;
            // Look ahead up to 6 bends to iron out stair-steps without cutting across obstacles
            for (int lookahead = Math.Min(smoothEndIdx, idx + 6); lookahead > idx + 1; lookahead--)
            {
                if (IsSegmentClear(simplified[idx], simplified[lookahead]))
                {
                    furthest = lookahead;
                    break;
                }
            }
            smoothed.Add(simplified[furthest]);
            idx = furthest;
        }

        for (int k = smoothEndIdx + 1; k < simplified.Count; k++)
            smoothed.Add(simplified[k]);

        // 6. Final collinear merge so consecutive same-angle segments become one trace
        var cleaned = new List<Point2D> { smoothed[0] };
        for (int i = 1; i < smoothed.Count - 1; i++)
        {
            var prev = cleaned[^1];
            var cur = smoothed[i];
            var next = smoothed[i + 1];

            double dx1 = cur.X - prev.X, dy1 = cur.Y - prev.Y;
            double dx2 = next.X - cur.X, dy2 = next.Y - cur.Y;
            double len1 = double.Hypot(dx1, dy1);
            double len2 = double.Hypot(dx2, dy2);

            if (len1 < 0.5) continue; // Drop duplicate/micro points
            if (len2 < 0.5) continue;

            // Cross product check: if parallel and pointing the same way, skip the middle point
            double cross = Math.Abs((dx1 / len1) * (dy2 / len2) - (dy1 / len1) * (dx2 / len2));
            double dot = (dx1 / len1) * (dx2 / len2) + (dy1 / len1) * (dy2 / len2);
            if (cross < 1e-3 && dot > 0.99)
                continue;

            cleaned.Add(cur);
        }
        if (cleaned.Count == 0 || double.Hypot(cleaned[^1].X - smoothed[^1].X, cleaned[^1].Y - smoothed[^1].Y) > 0.5)
            cleaned.Add(smoothed[^1]);

        return cleaned;


        return simplified;
    }

    private static int Heuristic(int c1, int r1, int c2, int r2)
    {
        int dx = Math.Abs(c1 - c2);
        int dy = Math.Abs(r1 - r2);
        return 10 * (dx + dy) + (14 - 20) * Math.Min(dx, dy);
    }

    private static double DistanceToSegment(Point2D p, Point2D a, Point2D b)
    {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        double lenSq = dx * dx + dy * dy;
        if (lenSq == 0) return double.Hypot(p.X - a.X, p.Y - a.Y);
        double t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lenSq, 0.0, 1.0);
        return double.Hypot(p.X - (a.X + t * dx), p.Y - (a.Y + t * dy));
    }
}
