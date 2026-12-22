using SingleLayer.Core;
using Xunit;

namespace SingleLayer.Core.Tests;

public class SerializationTests
{
    [Fact]
    public void SerializeAndDeserialize_PreservesAllComponentsRotationsAndDimensions()
    {
        var project = new SingleSidedEtchTemplate(Size.Mm(120), Size.Mm(90)).CreateProject();
        project.Title = "Fuzz Face Proto";

        var ic = new DipIc(new Point2D(60, 60), pinCount: 8);
        ic.Rotate90(); // RotationQuarterTurns = 1
        project.AddComponent(ic);

        project.AddComponent(new SolderPad(new Point2D(140, 140), Size.Mm(2.6), Size.Mm(1.0)));
        project.AddComponent(new CopperTrace(new Point2D(60, 60), new Point2D(140, 140), Size.Mm(1.5)));
        project.AddComponent(new Jumper(new Point2D(80, 60), new Point2D(80, 120)));
        project.AddComponent(new AxialResistor(new Point2D(100, 60), new Point2D(100, 140), "4k7"));

        var header = new PinHeader(new Point2D(180, 60), pinCount: 4);
        header.Rotate90();
        header.Rotate90(); // RotationQuarterTurns = 2
        project.AddComponent(header);

        string xml = ProjectSerializer.SerializeToXml(project);
        var loaded = ProjectSerializer.DeserializeFromXml(xml);

        Assert.Equal("Fuzz Face Proto", loaded.Title);
        Assert.Equal(project.Components.Count, loaded.Components.Count);

        var loadedIc = Assert.Single(loaded.Components.OfType<DipIc>());
        Assert.Equal(8, loadedIc.PinCount);
        Assert.Equal(1, loadedIc.RotationQuarterTurns);
        Assert.Equal(ic.GetPinPositions(), loadedIc.GetPinPositions());

        var loadedPad = Assert.Single(loaded.Components.OfType<SolderPad>());
        Assert.Equal(2.6, loadedPad.OuterDiameter.Value, precision: 2);

        var loadedTrace = Assert.Single(loaded.Components.OfType<CopperTrace>());
        Assert.Equal(1.5, loadedTrace.Thickness.Value, precision: 2);

        var loadedHeader = Assert.Single(loaded.Components.OfType<PinHeader>());
        Assert.Equal(2, loadedHeader.RotationQuarterTurns);
    }
}
