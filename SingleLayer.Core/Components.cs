namespace SingleLayer.Core;

public enum ComponentLayer
{
    Chassis = 0,
    Board = 10,
    Trace = 20,      // Bottom copper traces
    Pad = 25,        // Copper pads (rendered on top of trace ends)
    Component = 30,  // Resistors, ICs, pin headers (body/silkscreen)
    Jumper = 40,     // Top-side wire links
    Text = 50
}

public enum BoardMaterial
{
    CopperCladSingleSided,
    Stripboard,
    Perfboard,
    TurretBoard
}
