using SingleLayer.Core;
using Xunit;

namespace SingleLayer.Core.Tests;

public class SingleTraceRouterTests
{
    [Fact]
    public void RouteTrace_DetoursAroundBlockingPad()
    {
        var project = new SingleSidedEtchTemplate().CreateProject();

        var startPad = new SolderPad(new Point2D(40, 100));
        var blockerPad = new SolderPad(new Point2D(100, 100)); // Directly in the way
        var endPad = new SolderPad(new Point2D(160, 100));

        project.AddComponent(startPad);
        project.AddComponent(blockerPad);
        project.AddComponent(endPad);

        var path = SingleTraceRouter.RouteTrace(project, startPad.ControlPoints[0], endPad.ControlPoints[0], traceWidthMm: 1.0);

        Assert.True(path.Count >= 3, "Expected at least one detour waypoint around the blocking pad.");
        Assert.Equal(startPad.ControlPoints[0], path.First());
        Assert.Equal(endPad.ControlPoints[0], path.Last());

        // Verify at least one waypoint steps off the Y=100 collision line
        Assert.Contains(path, pt => Math.Abs(pt.Y - 100.0) >= 10.0);
    }

    [Fact]
    public void RouteTrace_ReturnsEmpty_WhenCompletelySurrounded()
    {
        var project = new SingleSidedEtchTemplate().CreateProject();
        var start = new Point2D(100, 100);
        var end = new Point2D(200, 100);

        // Draw a closed copper box completely trapping the start point
        project.AddComponent(new CopperTrace(new Point2D(70, 70), new Point2D(130, 70), Size.Mm(2.0)));
        project.AddComponent(new CopperTrace(new Point2D(130, 70), new Point2D(130, 130), Size.Mm(2.0)));
        project.AddComponent(new CopperTrace(new Point2D(130, 130), new Point2D(70, 130), Size.Mm(2.0)));
        project.AddComponent(new CopperTrace(new Point2D(70, 130), new Point2D(70, 70), Size.Mm(2.0)));

        var path = SingleTraceRouter.RouteTrace(project, start, end, traceWidthMm: 1.2);

        Assert.Empty(path);
    }
}
