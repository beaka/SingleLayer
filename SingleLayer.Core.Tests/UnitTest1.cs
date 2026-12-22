using SingleLayer.Core;
using Xunit;

namespace SingleLayer.Core.Tests;

public class ProjectAndTemplateTests
{
        private sealed class DummyComponent(ComponentLayer layer) : ISingleLayerComponent
    {
        public Guid Id { get; } = Guid.NewGuid();
        public string Name { get; set; } = layer.ToString();
        public ComponentLayer Layer => layer;
        public IReadOnlyList<Point2D> ControlPoints => [];
        public void MoveControlPoint(int index, Point2D newPosition) { }
        public void Draw(IGraphicsContext gfx, bool isSelected, bool etchMaskMode = false, bool hideTopBodies = false) { }
        public bool HitTest(Point2D point, double tolerancePixels = 10.0) => false;
        public ISingleLayerComponent Clone() => this;
    }


    [Fact]
    public void Size_ConvertsInchesAndMillimeters_To200DpiPixels()
    {
        var oneInch = Size.Inches(1.0);
        var standardPitchMm = Size.Mm(25.4);

        Assert.Equal(200.0, oneInch.ToPixels(), precision: 4);
        Assert.Equal(200.0, standardPitchMm.ToPixels(), precision: 4);
    }

    [Fact]
    public void SnapPoint_RoundsToNearestGridIntersection()
    {
        var project = new Project { GridSpacing = Size.Inches(0.1) }; // 20px grid

        var snapped = project.SnapPoint(new Point2D(28.4, 51.9));

        Assert.Equal(20.0, snapped.X);
        Assert.Equal(60.0, snapped.Y);
    }

    [Fact]
    public void SingleSidedEtchTemplate_InitializesBoardAndDefaultTraceTool()
    {
        var template = new SingleSidedEtchTemplate(Size.Mm(100), Size.Mm(50));
        var project = template.CreateProject();

        Assert.Equal("CopperTrace", project.DefaultToolName);
        var board = Assert.Single(project.Components.OfType<BoardBaseComponent>());
        Assert.Equal(BoardMaterial.CopperCladSingleSided, board.Material);
        Assert.Equal(Size.Mm(100).ToPixels(), board.ControlPoints[1].X, precision: 2);
    }

    [Fact]
    public void StripboardTemplate_SetsTrackCutAsDefaultTool()
    {
        var template = new StripboardTemplate();
        var project = template.CreateProject();

        Assert.Equal("TrackCut", project.DefaultToolName);
        var board = Assert.Single(project.Components.OfType<BoardBaseComponent>());
        Assert.Equal(BoardMaterial.Stripboard, board.Material);
    }

    [Fact]
    public void GetRenderOrderedComponents_SortsBoardTracesPartsAndJumpersCorrectly()
    {
        var project = new Project();
        project.AddComponent(new DummyComponent(ComponentLayer.Jumper));
        project.AddComponent(new DummyComponent(ComponentLayer.Trace));
        project.AddComponent(new DummyComponent(ComponentLayer.Board));
        project.AddComponent(new DummyComponent(ComponentLayer.Component));

        var orderedLayers = project.GetRenderOrderedComponents()
                                   .Select(c => c.Layer)
                                   .ToArray();

        Assert.Equal(
            [ComponentLayer.Board, ComponentLayer.Trace, ComponentLayer.Component, ComponentLayer.Jumper],
            orderedLayers
        );
    }
}
