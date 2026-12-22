using SingleLayer.Core;
using Xunit;

namespace SingleLayer.Core.Tests;

public class UndoTests
{
    [Fact]
    public void Undo_RestoresPreviousComponentListAndCoordinates()
    {
        var project = new SingleSidedEtchTemplate().CreateProject();
        var undo = new UndoManager();

        undo.RecordSnapshot(project);
        var pad = new SolderPad(new Point2D(40, 40), outerDiameter: Size.Mm(2.0));
        project.AddComponent(pad);

        undo.RecordSnapshot(project);
        pad.MoveControlPoint(0, new Point2D(100, 100));
        pad.OuterDiameter = Size.Mm(3.5);

        // Undo the move/resize
        Assert.True(undo.Undo(project));
        var restoredPad = Assert.Single(project.Components.OfType<SolderPad>());
        Assert.Equal(new Point2D(40, 40), restoredPad.ControlPoints[0]);
        Assert.Equal(2.0, restoredPad.OuterDiameter.Value, precision: 2);

        // Undo adding the pad
        Assert.True(undo.Undo(project));
        Assert.Empty(project.Components.OfType<SolderPad>());
        Assert.False(undo.CanUndo);
    }
}
