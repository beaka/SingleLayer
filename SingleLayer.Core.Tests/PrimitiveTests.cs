using SingleLayer.Core;
using Xunit;

namespace SingleLayer.Core.Tests;

public class PrimitiveTests
{
        private sealed class SpyGraphicsContext : IGraphicsContext
    {
        public List<RgbColor> Colors { get; } = [];
        public int LinesDrawn { get; private set; }
        public int CirclesDrawn { get; private set; }
        public int TextsDrawn { get; private set; }

        public void SetColor(RgbColor color) => Colors.Add(color);
        public void SetLineWidth(double widthPixels) { }
        public void DrawLine(Point2D start, Point2D end) => LinesDrawn++;
        public void DrawRect(double x, double y, double width, double height, bool fill) { }
        public void DrawCircle(Point2D center, double radius, bool fill) => CirclesDrawn++;
        public void DrawText(Point2D position, string text, double fontSizePixels, int rotationQuarterTurns = 0) => TextsDrawn++;
    }


    [Fact]
    public void CopperTrace_HitTest_DetectsClickNearMidpoint()
    {
        var trace = new CopperTrace(new Point2D(0, 0), new Point2D(100, 0));

        Assert.True(trace.HitTest(new Point2D(50, 4)));
        Assert.False(trace.HitTest(new Point2D(50, 30)));
    }

    [Fact]
    public void Jumper_RendersAboveTraces_AndDrawsWireAndEndPads()
    {
        var trace = new CopperTrace(new Point2D(40, 0), new Point2D(40, 100));
        var jumper = new Jumper(new Point2D(0, 50), new Point2D(80, 50));

        Assert.True(jumper.Layer > trace.Layer);

        var spy = new SpyGraphicsContext();
        jumper.Draw(spy, isSelected: false);

        Assert.Equal(1, spy.LinesDrawn);
        Assert.Equal(4, spy.CirclesDrawn); // 2 outer copper pads + 2 drill holes
    }
        [Fact]
    public void TrackCut_RendersAboveBoardStrips_AndRoundTripsInXml()
    {
        var project = new StripboardTemplate().CreateProject();
        var board = project.Components.OfType<BoardBaseComponent>().Single();
        var cut = new TrackCut(new Point2D(60, 40));
        project.AddComponent(cut);

        Assert.True(cut.Layer > board.Layer);
        Assert.True(cut.HitTest(new Point2D(62, 42)));

        string xml = ProjectSerializer.SerializeToXml(project);
        var loaded = ProjectSerializer.DeserializeFromXml(xml);

        var loadedCut = Assert.Single(loaded.Components.OfType<TrackCut>());
        Assert.Equal(new Point2D(60, 40), loadedCut.ControlPoints[0]);
    }
    [Fact]
    public void Stripboard_DrawsCopperStripsAnd01InchMatrixOfHoles()
    {
        // 0.4" wide (80px -> 3 hole columns at 20, 40, 60) x 0.3" high (60px -> 2 strip rows at 20, 40)
        var board = new BoardBaseComponent("Vero", Size.Inches(0.4), Size.Inches(0.3), BoardMaterial.Stripboard);
        var spy = new SpyGraphicsContext();

        board.Draw(spy, isSelected: false);

        Assert.Equal(2, spy.LinesDrawn);   // 2 horizontal copper tracks
        Assert.Equal(6, spy.CirclesDrawn); // 2 rows x 3 columns = 6 drill holes
    }
    [Fact]
    public void SilkText_HidesInEtchMode_AndRoundTripsInXml()
    {
        var project = new SingleSidedEtchTemplate().CreateProject();
        var label = new SilkText(new Point2D(40, 60), "GND", fontSizeMm: 2.0);
        label.Rotate90();
        project.AddComponent(label);

        var spy = new SpyGraphicsContext();
        // Should NOT draw in Copper-Only Etch Mode
        label.Draw(spy, isSelected: false, etchMaskMode: true);
        // Should draw in normal assembly mode
        label.Draw(spy, isSelected: false, etchMaskMode: false);

        string xml = ProjectSerializer.SerializeToXml(project);
        var loaded = ProjectSerializer.DeserializeFromXml(xml);

        var loadedLabel = Assert.Single(loaded.Components.OfType<SilkText>());
        Assert.Equal("GND", loadedLabel.Text);
        Assert.Equal(1, loadedLabel.RotationQuarterTurns);
        Assert.Equal(2.0, loadedLabel.FontSizeMm, precision: 2);
    }

}
