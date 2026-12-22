using SingleLayer.Core;
using Xunit;

namespace SingleLayer.Core.Tests;

public class CustomPartTests
{
    [Fact]
    public void PartDefinition_ParsesXmlAndRotatesPinsCorrectly()
    {
        string xml = """
            <PartDefinition Id="to92" Name="TO-92" Category="Transistors">
              <Pin X="0" Y="0" PadMm="2.0" HoleMm="0.8" />
              <Pin X="20" Y="0" PadMm="2.0" HoleMm="0.8" />
              <Pin X="40" Y="0" PadMm="2.0" HoleMm="0.8" />
              <Circle X="20" Y="0" Radius="16" Color="#333333" Fill="true" />
            </PartDefinition>
            """;

        var def = PartDefinition.FromXml(xml);
        var part = new CustomPartComponent(def, new Point2D(100, 100));
        part.Rotate90(); // 90° clockwise: +40 X becomes +40 Y

        var pins = part.GetTransformedPins().Select(p => p.Pos).ToList();

        Assert.Equal("Transistors", def.Category);
        Assert.Equal(3, pins.Count);
        Assert.Equal(new Point2D(100, 100), pins[0]);
        Assert.Equal(new Point2D(100, 120), pins[1]);
        Assert.Equal(new Point2D(100, 140), pins[2]);
    }
}
