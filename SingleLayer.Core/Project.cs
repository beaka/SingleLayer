namespace SingleLayer.Core;

public sealed class Project
{
    private readonly List<ISingleLayerComponent> _components = [];

    public string Title { get; set; } = "Untitled Board";
    public Size GridSpacing { get; set; } = Size.Inches(0.1); // Standard 2.54mm (20px)
    public string DefaultToolName { get; set; } = "CopperTrace";

    public IReadOnlyList<ISingleLayerComponent> Components => _components;

    public void AddComponent(ISingleLayerComponent component) => _components.Add(component);

    public bool RemoveComponent(Guid id) => _components.RemoveAll(c => c.Id == id) > 0;

    /// <summary>
    /// Returns components sorted by DIYLC's Z-order (Board -> Copper -> Parts -> Jumpers -> Text).
    /// </summary>
    public IEnumerable<ISingleLayerComponent> GetRenderOrderedComponents() =>
        _components.OrderBy(c => c.Layer);

    public Point2D SnapPoint(Point2D rawPoint) =>
        rawPoint.SnapTo(GridSpacing.ToPixels());
        
            public void ReplaceAllComponents(IEnumerable<ISingleLayerComponent> components)
    {
        _components.Clear();
        _components.AddRange(components);
    }

}
