using SingleLayer.Core;
using Xunit;

namespace SingleLayer.Core.Tests;

public class ThroughHoleTests
{
    [Fact]
    public void Dip8_Generates8PinsAtStandard01InchPitchAnd03InchRowSpacing()
    {
        var ic = new DipIc(new Point2D(100, 100), pinCount: 8);
        var pins = ic.GetPinPositions();

        Assert.Equal(8, pins.Count);
        // Pin 1 (top-left) and Pin 4 (bottom-left): 3 * 0.1" = 60px apart vertically
        Assert.Equal(new Point2D(100, 100), pins[0]);
        Assert.Equal(new Point2D(100, 160), pins[3]);
        // Pin 5 (bottom-right) and Pin 8 (top-right): 0.3" = 60px to the right
        Assert.Equal(new Point2D(160, 160), pins[4]);
        Assert.Equal(new Point2D(160, 100), pins[7]);
    }

    [Fact]
    public void PadLayer_RendersAboveCopperTraceLayer()
    {
        var trace = new CopperTrace(new Point2D(0, 0), new Point2D(40, 0));
        var pad = new SolderPad(new Point2D(40, 0));

        Assert.True(pad.Layer > trace.Layer);
    }
    
        [Fact]
    public void Dip8_Rotate90_RotatesPinColumnsHorizontally()
    {
        var ic = new DipIc(new Point2D(100, 100), pinCount: 8);
        ic.Rotate90(); // 90° clockwise

        var pins = ic.GetPinPositions();

        // Pin 1 stays at anchor (100, 100); Pin 4 (was +60 Y) moves to -60 X (40, 100)
        Assert.Equal(new Point2D(100, 100), pins[0]);
        Assert.Equal(new Point2D(40, 100), pins[3]);
        // Pin 8 (was +60 X) moves to +60 Y (100, 160)
        Assert.Equal(new Point2D(100, 160), pins[7]);
    }

}
