namespace SingleLayer.Core;

public sealed class UndoManager
{
    private readonly Stack<List<ISingleLayerComponent>> _undoStack = new();

    public bool CanUndo => _undoStack.Count > 0;

    public void RecordSnapshot(Project project)
    {
        var snapshot = project.Components.Select(c => c.Clone()).ToList();
        _undoStack.Push(snapshot);
    }

    public bool Undo(Project project)
    {
        if (_undoStack.Count == 0) return false;
        project.ReplaceAllComponents(_undoStack.Pop());
        return true;
    }

    public void Clear() => _undoStack.Clear();
}
