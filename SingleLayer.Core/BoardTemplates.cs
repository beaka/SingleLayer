namespace SingleLayer.Core;

public interface IBoardTemplate
{
    string Id { get; }
    string DisplayName { get; }
    string Description { get; }
    Project CreateProject();
}

public sealed class SingleSidedEtchTemplate(Size? width = null, Size? height = null) : IBoardTemplate
{
    public string Id => "single-sided-pcb";
    public string DisplayName => "Single-Sided Copper PCB";
    public string Description => "Blank copper-clad board optimized for home etching/milling with top-side wire jumpers.";

    public Project CreateProject()
    {
        var w = width ?? Size.Mm(100);
        var h = height ?? Size.Mm(80);
        var project = new Project
        {
            Title = "New Single-Sided PCB",
            GridSpacing = Size.Inches(0.1),
            DefaultToolName = "CopperTrace"
        };
        project.AddComponent(new BoardBaseComponent("Copper Clad Board", w, h, BoardMaterial.CopperCladSingleSided));
        return project;
    }
}

public sealed class StripboardTemplate(Size? width = null, Size? height = null) : IBoardTemplate
{
    public string Id => "stripboard";
    public string DisplayName => "Stripboard (Veroboard)";
    public string Description => "0.1\" horizontal copper strips ready for track cuts and top-side wire jumpers.";

    public Project CreateProject()
    {
        var w = width ?? Size.Inches(3.8);
        var h = height ?? Size.Inches(2.5);
        var project = new Project
        {
            Title = "New Stripboard Layout",
            GridSpacing = Size.Inches(0.1),
            DefaultToolName = "TrackCut"
        };
        project.AddComponent(new BoardBaseComponent("Veroboard", w, h, BoardMaterial.Stripboard));
        return project;
    }
}

public static class BuiltInTemplates
{
    public static IReadOnlyList<IBoardTemplate> All { get; } =
    [
        new SingleSidedEtchTemplate(),
        new StripboardTemplate()
    ];
}
