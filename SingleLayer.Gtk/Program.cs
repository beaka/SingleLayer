using Gtk;
using Adw;
using Gdk;
using SingleLayer.Core;
using SingleLayer.Gtk;

var app = Adw.Application.New("io.github.singlelayer", Gio.ApplicationFlags.FlagsNone);

app.OnActivate += (sender, _) =>
{
    var win = Adw.ApplicationWindow.New((Adw.Application)sender);
    win.Title = "SingleLayer";
    win.SetDefaultSize(1200, 800);

    bool isShiftDown = false;
    bool isSnappedToPin = false;

    Gtk.ToggleButton? groupLeader = null;
    Gtk.ToggleButton? selectToolBtn = null;
    var outlineButtons = new List<Gtk.ToggleButton>();

    var stack = Gtk.Stack.New();
    stack.TransitionType = Gtk.StackTransitionType.Crossfade;

    // --- VIEW 1: Template Chooser ---
    var statusPage = Adw.StatusPage.New();
    statusPage.Title = "Create a New Single-Sided Board";
    statusPage.Description = "Choose a board template to open a crisp, 200 DPI snap-to-grid workspace.";
    statusPage.IconName = "applications-engineering-symbolic";

    var templateBox = Gtk.Box.New(Gtk.Orientation.Vertical, 12);
    templateBox.Halign = Gtk.Align.Center;

    // --- VIEW 2: Interactive Board Workspace ---
    Project activeProject = BuiltInTemplates.All[0].CreateProject();
    var undoManager = new UndoManager();
    string activeTool = "Select";
    double defaultTraceWidthMm = 1.2;
    double defaultJumperWidthMm = 0.8;
    double defaultClearanceMm = 0.5;
    double defaultPadOuterMm = 2.2;
    double defaultPadHoleMm = 0.9;
    PadShape defaultPadShape = PadShape.Round;

    bool copperOnlyView = false;
    ISingleLayerComponent? selectedComp = null;
    int draggedControlPoint = -1;
    bool isDraggingSelection = false;
    Point2D lastSnappedDragPt = new(0, 0);

    bool dragRecordedUndo = false;
    Point2D? pendingLineStart = null;
    Point2D cursorSnapped = new(0, 0);
    var selectedSet = new HashSet<ISingleLayerComponent>();
    var clipboardItems = new List<ISingleLayerComponent>();
    int pasteCount = 0;
    Point2D? boxSelectStart = null;
    Point2D? boxSelectEnd = null;


    var tools = new[]
    {
        ("Select", "Select"),
        ("Pad", "Pad"),
        ("CopperTrace", "Trace"),
        ("Jumper", "Jumper"),
        ("Dip8", "DIP-8"),
        ("Dip14", "DIP-14"),
        ("Dip16", "DIP-16"),
        ("Resistor", "Resistor"),
        ("Capacitor", "Capacitor"),
        ("Header4", "Header-4")
    };

    var partLibrary = new PartLibrary();
    string userPartsDir = Path.Combine(
                              Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                              "singlelayer",
                              "parts");

    int loadedCount = partLibrary.LoadFromDirectory(userPartsDir);
    loadedCount += partLibrary.LoadFromDirectory(Path.Combine(Directory.GetCurrentDirectory(), "parts"));
    Console.WriteLine($"Loaded {loadedCount} custom XML parts from {userPartsDir}");

    double zoom = 1.2, panX = 60, panY = 60, panStartX = 0, panStartY = 0;
double mouseX = 0, mouseY = 0;

    var canvas = Gtk.DrawingArea.New();
    canvas.Focusable = true;
    canvas.Hexpand = true;
    canvas.Vexpand = true;
    canvas.Focusable = true;

    // --- Right-Hand Properties Sidebar ---
    var propsBox = Gtk.Box.New(Gtk.Orientation.Vertical, 12);
    propsBox.MarginTop = 16;
    propsBox.MarginBottom = 16;
    propsBox.MarginStart = 16;
    propsBox.MarginEnd = 16;
    propsBox.WidthRequest = 260;

    var rightSidebarContainer = Gtk.Box.New(Gtk.Orientation.Vertical, 8);
    propsBox.Vexpand = true;
    rightSidebarContainer.Append(propsBox);
    rightSidebarContainer.Append(Gtk.Separator.New(Gtk.Orientation.Horizontal));

    var keepOutBox = Gtk.Box.New(Gtk.Orientation.Vertical, 6);
    keepOutBox.MarginTop = 6;
    keepOutBox.MarginBottom = 12;
    keepOutBox.MarginStart = 16;
    keepOutBox.MarginEnd = 16;

    var koLabel = Gtk.Label.New("Outlines & Keep-Outs");
    koLabel.Xalign = 0;
    koLabel.AddCssClass("heading");
    keepOutBox.Append(koLabel);

    var koRow = Gtk.Box.New(Gtk.Orientation.Horizontal, 6);
    koRow.AddCssClass("linked");
    foreach (var (toolId, label) in new[] { ("SilkLine", "Line"), ("SilkRect", "Box"), ("SilkCircle", "Circle"), ("SilkText", "Text") })
    {
        var btn = Gtk.ToggleButton.NewWithLabel(label);
        btn.Hexpand = true;
        outlineButtons.Add(btn);
        if (groupLeader != null)
            btn.SetGroup(groupLeader);

        btn.OnToggled += (senderBtn, args) =>
        {
            if (senderBtn.Active)
            {
                activeTool = toolId;
                pendingLineStart = null;
                canvas.QueueDraw();
            }
        };
        koRow.Append(btn);
    }
    keepOutBox.Append(koRow);
    rightSidebarContainer.Append(keepOutBox);

    string? currentFilePath = null;
    bool isDirty = false;

    void UpdateWindowTitle()
    {
        string fileLabel = string.IsNullOrEmpty(currentFilePath)
                           ? activeProject.Title
                           : Path.GetFileName(currentFilePath);
        win.Title = isDirty ? $"SingleLayer — *{fileLabel}" : $"SingleLayer — {fileLabel}";
    }

    void MarkDirty()
    {
        isDirty = true;
        UpdateWindowTitle();
    }

    var undoBtn = Gtk.Button.NewFromIconName("edit-undo-symbolic");
    undoBtn.TooltipText = "Undo (Ctrl+Z)";
    undoBtn.Sensitive = false;

    var copyBtn = Gtk.Button.NewFromIconName("edit-copy-symbolic");
    copyBtn.TooltipText = "Copy Selected (Ctrl+C)";
    copyBtn.Sensitive = false;

    var pasteBtn = Gtk.Button.NewFromIconName("edit-paste-symbolic");
    pasteBtn.TooltipText = "Paste (Ctrl+V)";
    pasteBtn.Sensitive = false;

    var deleteBtn = Gtk.Button.NewFromIconName("user-trash-symbolic");
    deleteBtn.TooltipText = "Delete Selected (Delete)";
    deleteBtn.Sensitive = false;

    var rotateBtn = Gtk.Button.NewFromIconName("object-rotate-right-symbolic");
    rotateBtn.TooltipText = "Rotate 90° (R)";
    rotateBtn.Sensitive = false;

    var savePartBtn = Gtk.Button.NewWithLabel("Save as Part");
    savePartBtn.TooltipText = "Save selected pads & lines as a reusable XML part";
    savePartBtn.Sensitive = false;

    void RefreshActionButtons()
    {
        undoBtn.Sensitive = undoManager.CanUndo;
        deleteBtn.Sensitive = selectedSet.Count > 0;
        rotateBtn.Sensitive = selectedComp != null;
        savePartBtn.Sensitive = selectedSet.Count > 0;
        copyBtn.Sensitive = selectedSet.Count > 0;
        pasteBtn.Sensitive = clipboardItems.Count > 0;
        rotateBtn.Sensitive = selectedSet.Count > 0;
    }

    var openFromStartBtn = Gtk.Button.NewWithLabel("Open Existing Board (.slp)...");
    openFromStartBtn.OnClicked += async (btn, args) => await PerformOpenAsync();
    templateBox.Append(openFromStartBtn);

    void PerformRotateSelected()
    {
        var items = selectedSet.Where(c => c is not BoardBaseComponent).ToList();
        if (items.Count == 0) return;

        undoManager.RecordSnapshot(activeProject);
        MarkDirty();

        if (items.Count == 1)
        {
            items[0].Rotate90();
        }
        else
        {
            var allPts = items.SelectMany(c => c.ControlPoints).ToList();
            double minX = allPts.Min(p => p.X);
            double maxX = allPts.Max(p => p.X);
            double minY = allPts.Min(p => p.Y);
            double maxY = allPts.Max(p => p.Y);

            // Snap pivot to grid so rotated pads stay aligned on-grid
            var pivot = activeProject.SnapPoint(new Point2D((minX + maxX) / 2.0, (minY + maxY) / 2.0));

            foreach (var item in items)
            {
                for (int i = 0; i < item.ControlPoints.Count; i++)
                {
                    var rotatedPt = GeometryHelper.RotatePoint90(item.ControlPoints[i], pivot, 1);
                    item.MoveControlPoint(i, rotatedPt);
                }

                // Rotate orientation of single-anchor parts/labels (two-point lines already rotated via both endpoints)
                if (item is DipIc or PinHeader or CustomPartComponent or SilkText or SolderPad)
                {
                    item.Rotate90();
                }
            }
        }

        RefreshActionButtons();
        canvas.QueueDraw();
    }


    rotateBtn.OnClicked += (btn, args) => PerformRotateSelected();

    Gtk.Widget MakeMmSpinner(string labelText, double initialMm, double minMm, double maxMm, double stepMm, Action<double> onChanged)
    {
        var row = Gtk.Box.New(Gtk.Orientation.Vertical, 4);
        var lbl = Gtk.Label.New(labelText);
        lbl.Xalign = 0;
        lbl.AddCssClass("dim-label");

        var spin = Gtk.SpinButton.NewWithRange(minMm, maxMm, stepMm);
        spin.Digits = 2;
        spin.Value = Math.Round(initialMm, 2);
        spin.OnValueChanged += (_, _) => onChanged(spin.Value);

        row.Append(lbl);
        row.Append(spin);
        return row;
    }

    void RebuildPropertiesPanel()
    {
        while (propsBox.GetFirstChild() is Gtk.Widget child)
            propsBox.Remove(child);

        RefreshActionButtons();

        if (selectedComp == null)
        {
            if (activeTool is "CopperTrace" or "AutoRoute")
            {
                var toolHeader = Gtk.Label.New(activeTool == "AutoRoute" ? "Auto-Routed Trace" : "New Copper Trace");
                toolHeader.Xalign = 0;
                toolHeader.AddCssClass("title-4");
                propsBox.Append(toolHeader);

                propsBox.Append(MakeMmSpinner("Default Width (mm)", defaultTraceWidthMm, 0.2, 8.0, 0.1, val =>
                {
                    defaultTraceWidthMm = val;
                    canvas.QueueDraw();
                }));

                if (activeTool == "AutoRoute")
                {
                    propsBox.Append(MakeMmSpinner("Clearance (mm)", defaultClearanceMm, 0.15, 5.0, 0.05, val =>
                    {
                        defaultClearanceMm = val;
                        canvas.QueueDraw();
                    }));
                }
                return;
            }

            if (activeTool == "Pad")
            {
                var toolHeader = Gtk.Label.New("New Solder Pad");
                toolHeader.Xalign = 0;
                toolHeader.AddCssClass("title-4");
                propsBox.Append(toolHeader);

                var shapeDrop = Gtk.DropDown.NewFromStrings(["Round", "Stadium"]);
                shapeDrop.Selected = defaultPadShape == PadShape.Stadium ? 1u : 0u;
                shapeDrop.OnNotify += (_, args) =>
                {
                    if (args.Pspec.GetName() == "selected")
                    {
                        defaultPadShape = shapeDrop.Selected == 1u ? PadShape.Stadium : PadShape.Round;
                        canvas.QueueDraw();
                    }
                };
                propsBox.Append(shapeDrop);

                propsBox.Append(MakeMmSpinner("Default Outer (mm)", defaultPadOuterMm, 0.8, 10.0, 0.1, val =>
                {
                    defaultPadOuterMm = val;
                    canvas.QueueDraw();
                }));
                propsBox.Append(MakeMmSpinner("Default Hole (mm)", defaultPadHoleMm, 0.3, 5.0, 0.05, val =>
                {
                    defaultPadHoleMm = val;
                    canvas.QueueDraw();
                }));
                return;
            }
        } 

        var headerLbl = Gtk.Label.New(selectedComp?.Name ?? "No Selection");
        headerLbl.Xalign = 0;
        headerLbl.AddCssClass("title-4");
        propsBox.Append(headerLbl);

        if (selectedComp == null)
        {
            var board = activeProject.Components.OfType<BoardBaseComponent>().FirstOrDefault();
            if (board != null)
            {
                var subLbl = Gtk.Label.New("Board Dimensions");
                subLbl.Xalign = 0;
                subLbl.AddCssClass("heading");
                propsBox.Append(subLbl);

                double wMm = Size.FromPixels(board.Width.ToPixels(), SizeUnit.Millimeters).Value;
                double hMm = Size.FromPixels(board.Height.ToPixels(), SizeUnit.Millimeters).Value;

                propsBox.Append(MakeMmSpinner("Board Width (mm)", wMm, 10, 500, 5, val =>
                {
                    undoManager.RecordSnapshot(activeProject);
                    MarkDirty();
                    board.MoveControlPoint(1, new Point2D(Size.Mm(val).ToPixels(), board.ControlPoints[1].Y));
                    RefreshActionButtons();
                    canvas.QueueDraw();
                }));

                propsBox.Append(MakeMmSpinner("Board Height (mm)", hMm, 10, 500, 5, val =>
                {
                    undoManager.RecordSnapshot(activeProject);
                    MarkDirty();
                    board.MoveControlPoint(1, new Point2D(board.ControlPoints[1].X, Size.Mm(val).ToPixels()));
                    RefreshActionButtons();
                    canvas.QueueDraw();
                }));
            }
        }
        else if (selectedComp is CopperTrace trace)
        {
            propsBox.Append(MakeMmSpinner("Trace Width (mm)", Size.FromPixels(trace.Thickness.ToPixels(), SizeUnit.Millimeters).Value, 0.2, 8.0, 0.1, val =>
            {
                undoManager.RecordSnapshot(activeProject);
                MarkDirty();
                trace.Thickness = Size.Mm(val);
                defaultTraceWidthMm = val;
                RefreshActionButtons();
                canvas.QueueDraw();
            }));
        }

        else if (selectedComp is SolderPad pad)
        {
            var shapeDrop = Gtk.DropDown.NewFromStrings(["Round", "Stadium"]);
            shapeDrop.Selected = pad.Shape == PadShape.Stadium ? 1u : 0u;
            shapeDrop.OnNotify += (_, args) =>
            {
                if (args.Pspec.GetName() == "selected")
                {
                    undoManager.RecordSnapshot(activeProject);
                    MarkDirty();
                    pad.Shape = shapeDrop.Selected == 1u ? PadShape.Stadium : PadShape.Round;
                    defaultPadShape = pad.Shape;
                    RefreshActionButtons();
                    canvas.QueueDraw();
                }
            };
            propsBox.Append(shapeDrop);

            propsBox.Append(MakeMmSpinner("Outer Diameter (mm)", Size.FromPixels(pad.OuterDiameter.ToPixels(), SizeUnit.Millimeters).Value, 0.8, 10.0, 0.1, val =>
            {
                undoManager.RecordSnapshot(activeProject);
                MarkDirty();
                pad.OuterDiameter = Size.Mm(val);
                defaultPadOuterMm = val; // Persist for future pads
                RefreshActionButtons();
                canvas.QueueDraw();
            }));
            propsBox.Append(MakeMmSpinner("Drill Hole (mm)", Size.FromPixels(pad.HoleDiameter.ToPixels(), SizeUnit.Millimeters).Value, 0.3, 5.0, 0.05, val =>
            {
                undoManager.RecordSnapshot(activeProject);
                MarkDirty();
                pad.HoleDiameter = Size.Mm(val);
                defaultPadHoleMm = val; // Persist for future pads
                RefreshActionButtons();
                canvas.QueueDraw();
            }));
        }

        else if (selectedComp is SilkText silkText)
        {
            var textLbl = Gtk.Label.New("Label Text");
            textLbl.Xalign = 0;
            textLbl.AddCssClass("dim-label");

            var entry = Gtk.Entry.New();
            entry.SetText(silkText.Text);
            bool recordedTextUndo = false;
            entry.OnChanged += (eSender, args) =>
            {
                if (!recordedTextUndo)
                {
                    undoManager.RecordSnapshot(activeProject);
                    MarkDirty();
                    recordedTextUndo = true;
                    RefreshActionButtons();
                }
                silkText.Text = entry.GetText() ?? "";
                canvas.QueueDraw();
            };

            propsBox.Append(textLbl);
            propsBox.Append(entry);

            propsBox.Append(MakeMmSpinner("Text Height (mm)", silkText.FontSizeMm, 0.8, 10.0, 0.2, val =>
            {
                undoManager.RecordSnapshot(activeProject);
                MarkDirty();
                silkText.FontSizeMm = val;
                RefreshActionButtons();
                canvas.QueueDraw();
            }));
        }

        else if (selectedComp is Jumper jumper)
        {
            double wireMm = Size.FromPixels(jumper.Thickness.ToPixels(), SizeUnit.Millimeters).Value;
            propsBox.Append(MakeMmSpinner("Jumper Wire Gauge (mm)", wireMm, 0.3, 3.0, 0.1, val =>
            {
                undoManager.RecordSnapshot(activeProject);
                MarkDirty();
                jumper.Thickness = Size.Mm(val);
                RefreshActionButtons();
                canvas.QueueDraw();
            }));
        }
        else
        {
            var board = activeProject.Components.OfType<BoardBaseComponent>().FirstOrDefault();
            if (board != null)
            {
                var subLbl = Gtk.Label.New("Board Dimensions");
                subLbl.Xalign = 0;
                subLbl.AddCssClass("heading");
                propsBox.Append(subLbl);

                double wMm = Size.FromPixels(board.Width.ToPixels(), SizeUnit.Millimeters).Value;
                double hMm = Size.FromPixels(board.Height.ToPixels(), SizeUnit.Millimeters).Value;

                propsBox.Append(MakeMmSpinner("Board Width (mm)", wMm, 10, 500, 5, val =>
                {
                    undoManager.RecordSnapshot(activeProject);
                    MarkDirty();
                    board.MoveControlPoint(1, new Point2D(Size.Mm(val).ToPixels(), board.ControlPoints[1].Y));
                    RefreshActionButtons();
                    canvas.QueueDraw();
                }));

                propsBox.Append(MakeMmSpinner("Board Height (mm)", hMm, 10, 500, 5, val =>
                {
                    undoManager.RecordSnapshot(activeProject);
                    MarkDirty();
                    board.MoveControlPoint(1, new Point2D(board.ControlPoints[1].X, Size.Mm(val).ToPixels()));
                    RefreshActionButtons();
                    canvas.QueueDraw();
                }));
            }
        }
    }

    async Task PerformSaveAsync(bool forceSaveAs = false)
    {
        if (!forceSaveAs && !string.IsNullOrEmpty(currentFilePath))
        {
            ProjectSerializer.SaveToFile(activeProject, currentFilePath);
            isDirty = false;
            UpdateWindowTitle();
            return;
        }

        var fileDialog = Gtk.FileDialog.New();
        fileDialog.Title = "Save PCB Project";
        fileDialog.InitialName = $"{activeProject.Title.Replace(' ', '_')}.slp";

        try
        {
            var file = await fileDialog.SaveAsync(win);
            string? path = file?.GetPath();
            if (!string.IsNullOrEmpty(path))
            {
                currentFilePath = path;
                activeProject.Title = Path.GetFileNameWithoutExtension(path);
                ProjectSerializer.SaveToFile(activeProject, path);
                isDirty = false;
                UpdateWindowTitle();
                win.Title = $"SingleLayer — {Path.GetFileName(path)}";

            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Save cancelled or failed: {ex.Message}");
        }
    }

    async Task PerformOpenAsync()
    {
        var fileDialog = Gtk.FileDialog.New();
        fileDialog.Title = "Open PCB Project";

        try
        {
            var file = await fileDialog.OpenAsync(win);
            string? path = file?.GetPath();
            if (!string.IsNullOrEmpty(path))
            {
                activeProject = ProjectSerializer.LoadFromFile(path, partLibrary);
                currentFilePath = path;
                undoManager.Clear();
                selectedComp = null;
                pendingLineStart = null;
                isDirty = false;
                UpdateWindowTitle();
                RebuildPropertiesPanel();
                stack.VisibleChildName = "workspace";
                win.Title = $"SingleLayer — {Path.GetFileName(path)}";
                canvas.QueueDraw();
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Open cancelled or failed: {ex.Message}");
        }
    }

    void PromptIfUnsaved(Action continueAction)
    {
        if (!isDirty)
        {
            continueAction();
            return;
        }

        var dialog = Adw.AlertDialog.New(
                         "Save Changes?",
                         "Your current board has unsaved changes that will be lost.");

        dialog.AddResponse("cancel", "Cancel");
        dialog.AddResponse("discard", "Discard");
        dialog.AddResponse("save", "Save");
        dialog.SetResponseAppearance("discard", Adw.ResponseAppearance.Destructive);
        dialog.SetResponseAppearance("save", Adw.ResponseAppearance.Suggested);

        dialog.OnResponse += async (_, respArgs) =>
        {
            if (respArgs.Response == "discard")
            {
                isDirty = false;
                continueAction();
            }
            else if (respArgs.Response == "save")
            {
                await PerformSaveAsync();
                if (!isDirty) // Only continue if save actually completed (wasn't cancelled)
                    continueAction();
            }
        };
        dialog.Present(win);
    }


    void PerformUndo()
    {
        if (undoManager.Undo(activeProject))
        {
            selectedComp = null;
            pendingLineStart = null;
            RebuildPropertiesPanel();
            isDirty = false;
            UpdateWindowTitle();
            canvas.QueueDraw();
        }
    }

    void PerformDeleteSelected()
    {
        var toRemove = selectedSet.Where(c => c is not BoardBaseComponent).ToList();
        if (toRemove.Count > 0)
        {
            undoManager.RecordSnapshot(activeProject);
            MarkDirty();
            foreach (var item in toRemove)
                activeProject.RemoveComponent(item.Id);

            selectedSet.Clear();
            selectedComp = null;
            RebuildPropertiesPanel();
            canvas.QueueDraw();
        }
    }

    void PerformCopy()
    {
        var items = selectedSet.Where(c => c is not BoardBaseComponent).ToList();
        if (items.Count == 0) return;

        clipboardItems.Clear();
        foreach (var item in items)
            clipboardItems.Add(item.Clone());

        pasteCount = 0;
        Console.WriteLine($"Copied {clipboardItems.Count} item(s).");
        RefreshActionButtons();
    }

    void PerformPaste()
    {
        if (clipboardItems.Count == 0) return;

        undoManager.RecordSnapshot(activeProject);
        MarkDirty();
        pasteCount++;
        double step = Math.Max(20.0, activeProject.GridSpacing.ToPixels());
        double offset = step * pasteCount;

        selectedSet.Clear();
        foreach (var template in clipboardItems)
        {
            var copy = template.Clone();
            for (int i = 0; i < copy.ControlPoints.Count; i++)
            {
                var pt = copy.ControlPoints[i];
                copy.MoveControlPoint(i, new Point2D(pt.X + offset, pt.Y + offset));
            }
            activeProject.AddComponent(copy);
            selectedSet.Add(copy);
        }

        selectedComp = selectedSet.FirstOrDefault();
        RebuildPropertiesPanel();
        canvas.QueueDraw();
        Console.WriteLine($"Pasted {selectedSet.Count} item(s) at offset +{offset}px.");
    }
    var copyAction = Gio.SimpleAction.New("copy", null);
    copyAction.OnActivate += (act, args) => PerformCopy();
    win.AddAction(copyAction);
    app.SetAccelsForAction("win.copy", ["<Control>c"]);

    var pasteAction = Gio.SimpleAction.New("paste", null);
    pasteAction.OnActivate += (act, args) => PerformPaste();
    win.AddAction(pasteAction);
    app.SetAccelsForAction("win.paste", ["<Control>v"]);

    copyBtn.OnClicked += (btn, args) => PerformCopy();
    pasteBtn.OnClicked += (btn, args) => PerformPaste();

    undoBtn.OnClicked += (_, _) => PerformUndo();
    deleteBtn.OnClicked += (_, _) => PerformDeleteSelected();

// Keyboard shortcuts: Ctrl+Z (Undo), Delete/BackSpace (Delete), Escape (Cancel line)
    var keyCtrl = Gtk.EventControllerKey.New();
    keyCtrl.PropagationPhase = Gtk.PropagationPhase.Capture;
    keyCtrl.OnKeyPressed += (ctrlSender, e) =>
    {
        if (e.Keyval == Gdk.Constants.KEY_Shift_L || e.Keyval == Gdk.Constants.KEY_Shift_R)
            isShiftDown = true;

        bool ctrl = (e.State & Gdk.ModifierType.ControlMask) != 0;

        // Only let text entries intercept keys when NOT holding Ctrl (or when typing in a text box)
        if (!ctrl && win.FocusWidget is Gtk.Editable)
            return false;
        if (ctrl && win.FocusWidget is Gtk.Entry)
            return false;

        if (ctrl && (e.Keyval == Gdk.Constants.KEY_z || e.Keyval == Gdk.Constants.KEY_Z))
        {
            PerformUndo();
            return true;
        }
        if (ctrl && (e.Keyval == Gdk.Constants.KEY_c || e.Keyval == Gdk.Constants.KEY_C))
        {
            PerformCopy();
            return true;
        }
        if (ctrl && (e.Keyval == Gdk.Constants.KEY_v || e.Keyval == Gdk.Constants.KEY_V))
        {
            PerformPaste();
            return true;
        }
        
        //if (ctrl && (e.Keyval == Gdk.Constants.KEY_plus ||
             //e.Keyval == Gdk.Constants.KEY_equal ||
             //e.Keyval == Gdk.Constants.KEY_KP_Add))
//{
    //// Zoom in centered on the viewport
    //double cx = canvas.GetWidth() / 2.0;
    //double cy = canvas.GetHeight() / 2.0;
    //var boardCenter = ScreenToBoard(cx, cy);
    //zoom = Math.Clamp(zoom * 1.15, 0.3, 8.0);
    //panX = cx - boardCenter.X * zoom;
    //panY = cy - boardCenter.Y * zoom;
    //canvas.QueueDraw();
    //return true;
//}

//if (ctrl && (e.Keyval == Gdk.Constants.KEY_minus ||
             //e.Keyval == Gdk.Constants.KEY_KP_Subtract))
//{
    //// Zoom out centered on the viewport
    //double cx = canvas.GetWidth() / 2.0;
    //double cy = canvas.GetHeight() / 2.0;
    //var boardCenter = ScreenToBoard(cx, cy);
    //zoom = Math.Clamp(zoom * 0.87, 0.3, 8.0);
    //panX = cx - boardCenter.X * zoom;
    //panY = cy - boardCenter.Y * zoom;
    //canvas.QueueDraw();
    //return true;
//}

if (ctrl && (e.Keyval == Gdk.Constants.KEY_plus ||
             e.Keyval == Gdk.Constants.KEY_equal ||
             e.Keyval == Gdk.Constants.KEY_KP_Add))
{
    ZoomAtPoint(canvas.GetWidth() / 2.0, canvas.GetHeight() / 2.0, 1.15);
    return true;
}

if (ctrl && (e.Keyval == Gdk.Constants.KEY_minus ||
             e.Keyval == Gdk.Constants.KEY_KP_Subtract))
{
    ZoomAtPoint(canvas.GetWidth() / 2.0, canvas.GetHeight() / 2.0, 0.87);
    return true;
}



        if (e.Keyval == Gdk.Constants.KEY_Delete || e.Keyval == Gdk.Constants.KEY_BackSpace)
        {
            PerformDeleteSelected();
            return true;
        }
        if (e.Keyval == Gdk.Constants.KEY_r || e.Keyval == Gdk.Constants.KEY_R)
        {
            PerformRotateSelected();
            return true;
        }
        if (e.Keyval == Gdk.Constants.KEY_Escape)
        {
            pendingLineStart = null;
            selectedSet.Clear();
            selectedComp = null;
            selectToolBtn?.SetActive(true);
            RebuildPropertiesPanel();
            canvas.QueueDraw();
            return true;
        }
        return false;
    };
    keyCtrl.OnKeyReleased += (ctrlSender, e) =>
    {
        if (e.Keyval == Gdk.Constants.KEY_Shift_L || e.Keyval == Gdk.Constants.KEY_Shift_R)
            isShiftDown = false;
    };
    win.AddController(keyCtrl);

    Point2D ScreenToBoard(double sx, double sy) =>
    new((sx - panX) / zoom, (sy - panY) / zoom);

    Point2D GetTargetPoint(Point2D rawBoardPt)
    {
        if (isShiftDown)
            return rawBoardPt;

        const double magnetRadiusPx = 7.0; // ~0.9mm magnetic capture radius at 200 DPI
        Point2D? closestPin = null;
        double bestDist = magnetRadiusPx;

        void CheckCandidate(Point2D pinPt)
        {
            double dist = double.Hypot(rawBoardPt.X - pinPt.X, rawBoardPt.Y - pinPt.Y);
            if (dist <= bestDist)
            {
                bestDist = dist;
                closestPin = pinPt;
            }
        }

        foreach (var comp in activeProject.Components)
        {
            switch (comp)
            {
            case SolderPad pad:
                CheckCandidate(pad.ControlPoints[0]);
                break;

            case CustomPartComponent customPart:
                foreach (var (pos, _) in customPart.GetTransformedPins())
                    CheckCandidate(pos);
                break;

            case DipIc dipIc:
                foreach (var pos in dipIc.GetPinPositions())
                    CheckCandidate(pos);
                break;

            case PinHeader header:
                foreach (var pos in header.GetPinPositions())
                    CheckCandidate(pos);
                break;
            case SmdPad smdPad:
                CheckCandidate(smdPad.ControlPoints[0]);
                break;

            case SmdFootprint smdPart:
                foreach (var (center, _, _) in smdPart.GetTransformedPads())
                    CheckCandidate(center);
                break;
            }
        }
        isSnappedToPin = closestPin.HasValue;
        return closestPin ?? activeProject.SnapPoint(rawBoardPt);
    }
    
    //void ZoomAtPoint(double screenX, double screenY, double factor)
//{
    //double newZoom = Math.Clamp(zoom * factor, 0.3, 8.0);
    //var boardPt = ScreenToBoard(screenX, screenY);

    //zoom = newZoom;
    //panX = screenX - boardPt.X * zoom;
    //panY = screenY - boardPt.Y * zoom;

    //cursorSnapped = GetTargetPoint(ScreenToBoard(mouseX, mouseY));
    //canvas.QueueDraw();
//}

void ZoomAtPoint(double screenX, double screenY, double factor, double centerPull = 0.35)
{
    double newZoom = Math.Clamp(zoom * factor, 0.3, 8.0);
    var boardPt = ScreenToBoard(screenX, screenY);

    double centerX = canvas.GetWidth() / 2.0;
    double centerY = canvas.GetHeight() / 2.0;

    // Interpolate anchor from cursor toward viewport center
    double targetX = screenX + (centerX - screenX) * centerPull;
    double targetY = screenY + (centerY - screenY) * centerPull;

    zoom = newZoom;
    panX = targetX - boardPt.X * zoom;
    panY = targetY - boardPt.Y * zoom;

    cursorSnapped = GetTargetPoint(ScreenToBoard(mouseX, mouseY));
    canvas.QueueDraw();
}



    
    void ZoomToFitBoard(double marginPx = 40.0)
{
    int viewW = canvas.GetWidth();
    int viewH = canvas.GetHeight();
    if (viewW <= 0 || viewH <= 0) return;

    double minX = 0, minY = 0, maxX, maxY;

    var board = activeProject.Components.OfType<BoardBaseComponent>().FirstOrDefault();
    if (board != null)
    {
        // BoardBaseComponent uses ControlPoints[0] (top-left) and ControlPoints[1] (bottom-right)
        minX = Math.Min(board.ControlPoints[0].X, board.ControlPoints[1].X);
        minY = Math.Min(board.ControlPoints[0].Y, board.ControlPoints[1].Y);
        maxX = Math.Max(board.ControlPoints[0].X, board.ControlPoints[1].X);
        maxY = Math.Max(board.ControlPoints[0].Y, board.ControlPoints[1].Y);
    }
    else
    {
        var allPts = activeProject.Components.SelectMany(c => c.ControlPoints).ToList();
        if (allPts.Count == 0) return;
        minX = allPts.Min(p => p.X);
        minY = allPts.Min(p => p.Y);
        maxX = allPts.Max(p => p.X);
        maxY = allPts.Max(p => p.Y);
    }

    double boardW = Math.Max(1.0, maxX - minX);
    double boardH = Math.Max(1.0, maxY - minY);

    double availW = Math.Max(1.0, viewW - marginPx * 2.0);
    double availH = Math.Max(1.0, viewH - marginPx * 2.0);

    // Pick the smaller axis scale so the entire board fits, clamped to your zoom limits
    zoom = Math.Clamp(Math.Min(availW / boardW, availH / boardH), 0.3, 8.0);

    // Center the scaled board inside the DrawingArea
    double boardCenterX = (minX + maxX) / 2.0;
    double boardCenterY = (minY + maxY) / 2.0;
    panX = (viewW / 2.0) - boardCenterX * zoom;
    panY = (viewH / 2.0) - boardCenterY * zoom;

    canvas.QueueDraw();
}


    canvas.SetDrawFunc((_, cr, w, h) =>
    {
        cr.SetSourceRgb(0.14, 0.14, 0.16);
        cr.Paint();

        cr.Translate(panX, panY);
        cr.Scale(zoom, zoom);

        var gfx = new CairoGraphicsAdapter(cr);

        gfx.SetLineWidth(activeTool == "SilkLine" ? 2.0 : Size.Mm(defaultTraceWidthMm).ToPixels());

        var ordered = activeProject.GetRenderOrderedComponents().ToList();
        foreach (var comp in ordered)
        {
            comp.Draw(gfx, selectedSet.Contains(comp), hideTopBodies: copperOnlyView);
        }
        foreach (var comp in ordered)
        {
            comp.DrawDrillHoles(gfx);
        }

        // Draw control handles for all selected items
        foreach (var item in selectedSet)
        {
            foreach (var cp in item.ControlPoints)
            {
                gfx.SetColor(RgbColor.SelectionCyan);
                gfx.DrawRect(cp.X - 5, cp.Y - 5, 10, 10, fill: true);
            }
        }

        // Draw rubber-band selection rectangle
        if (boxSelectStart is Point2D bs && boxSelectEnd is Point2D be)
        {
            double bx = Math.Min(bs.X, be.X);
            double by = Math.Min(bs.Y, be.Y);
            double bw = Math.Abs(be.X - bs.X);
            double bh = Math.Abs(be.Y - bs.Y);

            cr.SetSourceRgba(0.20, 0.85, 0.95, 0.15);
            cr.Rectangle(bx, by, bw, bh);
            cr.Fill();

            cr.SetSourceRgba(0.20, 0.85, 0.95, 0.90);
            cr.LineWidth = 1.5 / zoom;
            cr.SetDash(new[] { 6.0 / zoom, 4.0 / zoom }, 0);
            cr.Rectangle(bx, by, bw, bh);
            cr.Stroke();
            cr.SetDash(Array.Empty<double>(), 0);
        }


        double step = activeProject.GridSpacing.ToPixels();
        cr.SetSourceRgba(1, 1, 1, 0.25);
        for (double x = 0; x <= 1200; x += step)
            for (double y = 0; y <= 1000; y += step)
            {
                cr.Rectangle(x - 0.75, y - 0.75, 1.5, 1.5);
                cr.Fill();
            }

        if (selectedComp != null)
        {
            foreach (var cp in selectedComp.ControlPoints)
            {
                gfx.SetColor(RgbColor.SelectionCyan);
                gfx.DrawRect(cp.X - 5, cp.Y - 5, 10, 10, fill: true);
            }
        }
        if (isSnappedToPin && activeTool is "CopperTrace" or "AutoRoute" or "Jumper" or "Resistor" or "Capacitor")
        {
            gfx.SetColor(RgbColor.SelectionCyan);
            gfx.SetLineWidth(1.5);
            gfx.DrawCircle(cursorSnapped, 9.0, fill: false);
        }


        if (pendingLineStart is Point2D startPt)
        {
            if (activeTool == "SilkRect")
                new SilkRect(startPt, cursorSnapped).Draw(gfx, isSelected: true);
            else if (activeTool == "SilkCircle")
                new SilkCircle(startPt, cursorSnapped).Draw(gfx, isSelected: true);
            else if (activeTool == "AutoRoute")
            {
                var previewPts = SingleTraceRouter.RouteTrace(activeProject, startPt, cursorSnapped, defaultTraceWidthMm, defaultClearanceMm);
                gfx.SetColor(previewPts.Count >= 2 ? RgbColor.Copper : RgbColor.JumperRed);
                gfx.SetLineWidth(Size.Mm(defaultTraceWidthMm).ToPixels());
                if (previewPts.Count >= 2)
                {
                    for (int i = 0; i < previewPts.Count - 1; i++)
                        gfx.DrawLine(previewPts[i], previewPts[i + 1]);
                }
                else
                {
                    gfx.DrawLine(startPt, cursorSnapped);
                }
            }
            else
            {
                gfx.SetColor(activeTool == "Jumper" ? RgbColor.JumperRed : activeTool == "SilkLine" ? new RgbColor(0.95, 0.95, 0.97) : RgbColor.Copper);
                gfx.SetLineWidth(activeTool == "SilkLine" ? 2.0 : Size.Mm(defaultTraceWidthMm).ToPixels());
                gfx.DrawLine(startPt, cursorSnapped);
            }
        }
    });

    var motion = Gtk.EventControllerMotion.New();
motion.OnMotion += (_, e) =>
{
    mouseX = e.X;
    mouseY = e.Y;

    if (activeTool is "CopperTrace" or "AutoRoute" or "Jumper" or "Resistor" or "Capacitor") canvas.QueueDraw();
    cursorSnapped = GetTargetPoint(ScreenToBoard(e.X, e.Y));
    if (pendingLineStart != null) canvas.QueueDraw();
};
canvas.AddController(motion);

    var scroll = Gtk.EventControllerScroll.New(Gtk.EventControllerScrollFlags.Vertical);
//scroll.OnScroll += (_, e) =>
//{
    //double newZoom = Math.Clamp(zoom * (e.Dy < 0 ? 1.15 : 0.87), 0.3, 8.0);

    //// 1. Board point currently under the cursor
    //var boardUnderMouse = ScreenToBoard(mouseX, mouseY);

    //// 2. Apply new zoom and shift pan so boardUnderMouse stays at (mouseX, mouseY)
    //zoom = newZoom;
    //panX = mouseX - boardUnderMouse.X * zoom;
    //panY = mouseY - boardUnderMouse.Y * zoom;

    //// Keep snapped cursor preview accurate while zooming without moving the mouse
    //cursorSnapped = GetTargetPoint(ScreenToBoard(mouseX, mouseY));

    //canvas.QueueDraw();
    //return true;
//};

scroll.OnScroll += (_, e) =>
{
    ZoomAtPoint(mouseX, mouseY, e.Dy < 0 ? 1.15 : 0.87);
    return true;
};
canvas.AddController(scroll);


    var click = Gtk.GestureClick.New();
    click.Button = 1;
    click.OnPressed += (_, e) =>
    {
        canvas.GrabFocus();
        var boardPt = ScreenToBoard(e.X, e.Y);
        var snapped = GetTargetPoint(boardPt);

        if (activeTool == "Pad")
        {
            undoManager.RecordSnapshot(activeProject);
            MarkDirty();
            var pad = new SolderPad(snapped, Size.Mm(defaultPadOuterMm), Size.Mm(defaultPadHoleMm), defaultPadShape);
            activeProject.AddComponent(pad);
            selectedSet.Clear();
            selectedSet.Add(pad);
            selectedComp = pad;
        }

        else if (activeTool is "Dip8" or "Dip14" or "Dip16")
        {
            int pins = activeTool == "Dip16" ? 16 : activeTool == "Dip14" ? 14 : 8;
            undoManager.RecordSnapshot(activeProject);
            MarkDirty();
            var ic = new DipIc(snapped, pins);
            activeProject.AddComponent(ic);
            selectedComp = ic;
        }
        else if (activeTool == "SmdPad")
        {
            undoManager.RecordSnapshot(activeProject);
            MarkDirty();
            var smd = new SmdPad(snapped);
            activeProject.AddComponent(smd);
            selectedSet.Clear();
            selectedSet.Add(smd);
            selectedComp = smd;
        }
        else if (activeTool is "SMD-0805" or "SMD-1206" or "SOT-23" or "SOIC-8")
        {
            undoManager.RecordSnapshot(activeProject);
            MarkDirty();
            var smdPart = new SmdFootprint(snapped, activeTool);
            activeProject.AddComponent(smdPart);
            selectedSet.Clear();
            selectedSet.Add(smdPart);
            selectedComp = smdPart;
        }

        else if (activeTool == "Header4")
        {
            undoManager.RecordSnapshot(activeProject);
            MarkDirty();
            var hdr = new PinHeader(snapped, pinCount: 4);
            activeProject.AddComponent(hdr);
            selectedComp = hdr;
        }
        else if (activeTool is "CopperTrace" or "Jumper" or "Resistor" or "Capacitor" or "SilkLine" or "SilkRect" or "SilkCircle")
        {
            if (pendingLineStart == null)
                pendingLineStart = snapped;
            else
            {
                undoManager.RecordSnapshot(activeProject);
                MarkDirty();
                ISingleLayerComponent shape = activeTool switch
            {
                "Jumper" => new Jumper(pendingLineStart.Value, snapped) { Thickness = Size.Mm(defaultJumperWidthMm) },
                    "Resistor" => new AxialResistor(pendingLineStart.Value, snapped),
                    "Capacitor" => new AxialCapacitor(pendingLineStart.Value, snapped),
                    "SilkLine" => new SilkLine(pendingLineStart.Value, snapped),
                    "SilkRect" => new SilkRect(pendingLineStart.Value, snapped),
                    "SilkCircle" => new SilkCircle(pendingLineStart.Value, snapped),
                    _ => new CopperTrace(pendingLineStart.Value, snapped, Size.Mm(defaultTraceWidthMm))

                };
                activeProject.AddComponent(shape);
                selectedSet.Clear();
                selectedSet.Add(shape);
                selectedComp = shape;
                pendingLineStart = null;
            }
        }
        else if (activeTool == "AutoRoute")
        {
            if (pendingLineStart == null)
                pendingLineStart = snapped;
            else
            {
                var waypoints = SingleTraceRouter.RouteTrace(activeProject, pendingLineStart.Value, snapped, defaultTraceWidthMm, defaultClearanceMm);
                if (waypoints.Count >= 2)
                {
                    undoManager.RecordSnapshot(activeProject);
                    MarkDirty();
                    selectedSet.Clear();
                    selectedComp = null;
                    for (int i = 0; i < waypoints.Count - 1; i++)
                    {
                        var seg = new CopperTrace(waypoints[i], waypoints[i + 1], Size.Mm(defaultTraceWidthMm));
                        activeProject.AddComponent(seg);
                    }
                }
                else
                {
                    Console.WriteLine("AutoRoute: No clear single-layer path found (try a jumper or narrower trace).");
                }
                pendingLineStart = null;
            }
        }

        else if (activeTool.StartsWith("custom:"))
        {
            string partId = activeTool["custom:".Length..];
            var def = partLibrary.Find(partId);
            if (def != null)
            {
                undoManager.RecordSnapshot(activeProject);
                MarkDirty();
                var part = new CustomPartComponent(def, snapped);
                activeProject.AddComponent(part);
                selectedComp = part;
            }
        }
        else if (activeTool == "SilkText")
        {
            undoManager.RecordSnapshot(activeProject);
            MarkDirty();
            var lbl = new SilkText(snapped, "R1");
            activeProject.AddComponent(lbl);
            selectedSet.Clear();
            selectedSet.Add(lbl);
            selectedComp = lbl;
        }
        else if (activeTool == "TrackCut")
        {
            undoManager.RecordSnapshot(activeProject);
            MarkDirty();
            var cut = new TrackCut(snapped);
            activeProject.AddComponent(cut);
            selectedSet.Clear();
            selectedSet.Add(cut);
            selectedComp = cut;
        }


        else // activeTool == "Select"
        {
            draggedControlPoint = -1;
            dragRecordedUndo = false;
            boxSelectStart = null;
            boxSelectEnd = null;

            // Only grab a control handle if a single item is selected and click is tightly on the handle (<= 8px)
            if (selectedComp != null && selectedSet.Count == 1)
            {
                for (int i = 0; i < selectedComp.ControlPoints.Count; i++)
                {
                    var cp = selectedComp.ControlPoints[i];
                    if (double.Hypot(boardPt.X - cp.X, boardPt.Y - cp.Y) <= 8.0)
                    {
                        draggedControlPoint = i;
                        break;
                    }
                }
            }

            isDraggingSelection = false;

            if (draggedControlPoint == -1)
            {
                var candidates = activeProject.GetRenderOrderedComponents()
                                 .Reverse()
                                 .Where(c => !copperOnlyView || c.Layer <= ComponentLayer.Pad)
                                 .Where(c => c.HitTest(boardPt))
                                 .ToList();

                var hit = candidates.FirstOrDefault();

                if (hit != null && selectedSet.Contains(hit))
                {
                    // Clicked an item already in the selection: keep selection and prepare group drag
                    selectedComp = hit;
                    isDraggingSelection = true;
                    lastSnappedDragPt = activeProject.SnapPoint(boardPt);
                }
                else
                {
                    if (hit != null && selectedSet.Count == 1 && selectedComp != null && candidates.Count > 1)
                    {
                        int currentIdx = candidates.IndexOf(selectedComp);
                        bool cycleModifier = (click.GetCurrentEventState() & ModifierType.AltMask) != 0;
                        if (cycleModifier && currentIdx >= 0)
                            hit = candidates[(currentIdx + 1) % candidates.Count];
                    }

                    selectedSet.Clear();
                    if (hit != null)
                    {
                        selectedSet.Add(hit);
                        selectedComp = hit;
                        isDraggingSelection = true;
                        lastSnappedDragPt = activeProject.SnapPoint(boardPt);
                    }
                    else
                    {
                        selectedComp = null;
                        boxSelectStart = boardPt;
                        boxSelectEnd = boardPt;
                    }
                }
            }
        }

        RebuildPropertiesPanel(); // Guarantees deleteBtn & savePartBtn update every single click
        canvas.QueueDraw();
        click.SetState(Gtk.EventSequenceState.None);
    };
    canvas.AddController(click);

    var leftDrag = Gtk.GestureDrag.New();
    leftDrag.Button = 1;
    leftDrag.OnDragBegin += (gesture, e) =>
    {
        if (activeTool != "Select") return;

        var startBoardPt = ScreenToBoard(e.StartX, e.StartY);
        if (draggedControlPoint == -1 && selectedComp == null)
        {
            boxSelectStart = startBoardPt;
            boxSelectEnd = startBoardPt;
        }
    };

    leftDrag.OnDragUpdate += (gesture, e) =>
    {
        if (activeTool != "Select") return;

        if (selectedComp != null && draggedControlPoint >= 0)
        {
            if (!dragRecordedUndo)
            {
                undoManager.RecordSnapshot(activeProject);
                MarkDirty();
                dragRecordedUndo = true;
                RefreshActionButtons();
            }
            leftDrag.GetStartPoint(out double sx, out double sy);
            var snapped = GetTargetPoint(ScreenToBoard(sx + e.OffsetX, sy + e.OffsetY));
            selectedComp.MoveControlPoint(draggedControlPoint, snapped);
            canvas.QueueDraw();
        }
        else if (isDraggingSelection && selectedSet.Count > 0)
        {
            leftDrag.GetStartPoint(out double sx, out double sy);
            var currentSnapped = activeProject.SnapPoint(ScreenToBoard(sx + e.OffsetX, sy + e.OffsetY));
            double dx = currentSnapped.X - lastSnappedDragPt.X;
            double dy = currentSnapped.Y - lastSnappedDragPt.Y;

            if (dx != 0 || dy != 0)
            {
                if (!dragRecordedUndo)
                {
                    undoManager.RecordSnapshot(activeProject);
                    MarkDirty();
                    dragRecordedUndo = true;
                    RefreshActionButtons();
                }

                foreach (var item in selectedSet)
                {
                    for (int i = 0; i < item.ControlPoints.Count; i++)
                    {
                        var pt = item.ControlPoints[i];
                        item.MoveControlPoint(i, new Point2D(pt.X + dx, pt.Y + dy));
                    }
                }
                lastSnappedDragPt = currentSnapped;
                canvas.QueueDraw();
            }
        }
        else if (boxSelectStart != null)
        {
            leftDrag.GetStartPoint(out double sx, out double sy);
            boxSelectEnd = ScreenToBoard(sx + e.OffsetX, sy + e.OffsetY);
            canvas.QueueDraw();
        }
    };

    leftDrag.OnDragEnd += (gesture, e) =>
    {
        if (boxSelectStart is Point2D bs && boxSelectEnd is Point2D be)
        {
            double minX = Math.Min(bs.X, be.X);
            double maxX = Math.Max(bs.X, be.X);
            double minY = Math.Min(bs.Y, be.Y);
            double maxY = Math.Max(bs.Y, be.Y);

            if (maxX - minX > 5 || maxY - minY > 5)
            {
                selectedSet.Clear();
                foreach (var comp in activeProject.Components.Where(c => c is not BoardBaseComponent))
                {
                    if (comp.ControlPoints.Any(p => p.X >= minX && p.X <= maxX && p.Y >= minY && p.Y <= maxY))
                    {
                        selectedSet.Add(comp);
                    }
                }
                selectedComp = selectedSet.FirstOrDefault();
                RebuildPropertiesPanel();
            }
        }
        boxSelectStart = null;
        boxSelectEnd = null;
        canvas.QueueDraw();
        isDraggingSelection = false;
    };
    canvas.AddController(leftDrag);


    var panDrag = Gtk.GestureDrag.New();
    panDrag.Button = 2;
    panDrag.OnDragBegin += (_,_) => {
        panStartX = panX;
        panStartY = panY;
    };
    panDrag.OnDragUpdate += (_, e) => {
        panX = panStartX + e.OffsetX;
        panY = panStartY + e.OffsetY;
        canvas.QueueDraw();
    };
    canvas.AddController(panDrag);
// Collapsible Right-Hand Properties Sidebar
    var splitView = Adw.OverlaySplitView.New();
    splitView.SidebarPosition = Gtk.PackType.End;
    splitView.Content = canvas;
    splitView.Sidebar = propsBox;
    splitView.Collapsed = false; // Start open

// Point splitView.Sidebar to rightSidebarContainer instead of propsBox:
    splitView.Sidebar = rightSidebarContainer;

    var toggleSidebarBtn = Gtk.ToggleButton.NewWithLabel("Properties");
    toggleSidebarBtn.TooltipText = "Show/Hide Properties Sidebar";
    toggleSidebarBtn.Active = true;
    toggleSidebarBtn.OnToggled += (btn, args) =>
    {
        splitView.Collapsed = !btn.Active;
        splitView.ShowSidebar = btn.Active;
    };

// Tool selector bar
// --- Left-Hand Categorized Component Palette ---
    var paletteBox = Gtk.Box.New(Gtk.Orientation.Vertical, 4);
    paletteBox.MarginTop = 6;
    paletteBox.MarginBottom = 6;
    paletteBox.MarginStart = 4;
    paletteBox.MarginEnd = 4;
    paletteBox.WidthRequest = 105;

    var categories = new (string Category, (string Id, string Label)[] Items)[]
    {
        ("Route", [
             ("Select", "Select"),
             ("Pad", "Pad"),
             ("CopperTrace", "Trace"),
             ("AutoRoute", "Auto Trace"),
             ("Jumper", "Jumper"),
             ("TrackCut", "Track Cut")
         ]),

        ("ICs", [
             ("Dip8", "DIP-8"),
             ("Dip14", "DIP-14"),
             ("Dip16", "DIP-16")
         ]),
        ("SMT (Bottom)", [
             ("SmdPad", "SMD Pad"),
             ("SMD-0805", "0805 R/C"),
             ("SMD-1206", "1206 R/C"),
             ("SOT-23", "SOT-23"),
             ("SOIC-8", "SOIC-8")
         ]),
        ("Parts", [
             ("Resistor", "Resistor"),
             ("Capacitor", "Capacitor"),
             ("Header4", "Header-4")
         ])
    };

    void RebuildLeftPalette()
    {
        groupLeader = null; // Assign outer variable (do NOT re-declare with 'Gtk.ToggleButton?')
        while (paletteBox.GetFirstChild() is Gtk.Widget child)
            paletteBox.Remove(child);

        foreach (var (categoryName, items) in categories)
        {
            var catBox = Gtk.Box.New(Gtk.Orientation.Vertical, 4);
            foreach (var (toolId, label) in items)
            {
                var btn = Gtk.ToggleButton.NewWithLabel(label);
                btn.Hexpand = false;
                if (groupLeader == null) {
                    groupLeader = btn;
                    btn.Active = true;
                }
                else btn.SetGroup(groupLeader);

                if (toolId == "Select")
                    selectToolBtn = btn;

                btn.OnToggled += (senderBtn, args) =>
                {
                    if (senderBtn.Active)
                    {
                        activeTool = toolId;
                        pendingLineStart = null;
                        if (toolId != "Select")
                        {
                            selectedSet.Clear();
                            selectedComp = null;
                        }
                        RebuildPropertiesPanel();
                        canvas.QueueDraw();
                    }
                };
                catBox.Append(btn);
            }
            var expander = Gtk.Expander.New(categoryName);
            expander.Expanded = true;
            expander.Child = catBox;
            paletteBox.Append(expander);
        }

        foreach (var group in partLibrary.All.GroupBy(p => p.Category))
        {
            var catBox = Gtk.Box.New(Gtk.Orientation.Vertical, 4);
            foreach (var partDef in group)
            {
                string toolId = $"custom:{partDef.Id}";
                var btn = Gtk.ToggleButton.NewWithLabel(partDef.DisplayName);
                btn.Hexpand = true;
                if (groupLeader != null) btn.SetGroup(groupLeader);

                btn.OnToggled += (senderBtn, args) =>
                {
                    if (senderBtn.Active)
                    {
                        activeTool = toolId;
                        pendingLineStart = null;
                        if (toolId != "Select")
                        {
                            selectedSet.Clear();
                            selectedComp = null;
                        }
                        RebuildPropertiesPanel();
                        canvas.QueueDraw();
                    }
                };
                if (toolId == "Select")
                    selectToolBtn = btn;
                catBox.Append(btn);
            }

            var expander = Gtk.Expander.New(group.Key);
            expander.Expanded = true;
            expander.Child = catBox;
            paletteBox.Append(expander);
        }
        if (groupLeader != null)
        {
            foreach (var ob in outlineButtons)
                ob.SetGroup(groupLeader);
        }
    }

    RebuildLeftPalette();

    savePartBtn.OnClicked += (btn, args) =>
    {
        if (selectedSet.Count == 0) return;

        var dialog = Adw.AlertDialog.New(
                         "Save Selection as Reusable Part",
                         $"Selected {selectedSet.Count} item(s). Pads become pins; traces/jumpers become top-side silkscreen lines.");

        var formBox = Gtk.Box.New(Gtk.Orientation.Vertical, 8);
        var nameEntry = Gtk.Entry.New();
        nameEntry.PlaceholderText = "Part Name (e.g., Arduino Nano)";
        var catEntry = Gtk.Entry.New();
        catEntry.SetText("Modules");
        catEntry.PlaceholderText = "Category (e.g., Modules, ICs, Connectors)";

        formBox.Append(nameEntry);
        formBox.Append(catEntry);
        dialog.ExtraChild = formBox;

        dialog.AddResponse("cancel", "Cancel");
        dialog.AddResponse("create", "Save Part");
        dialog.SetResponseAppearance("create", Adw.ResponseAppearance.Suggested);

        dialog.OnResponse += (dlg, respArgs) =>
        {
            if (respArgs.Response != "create") return;

            string rawName = nameEntry.GetText() ?? "";
            string rawCat = catEntry.GetText() ?? "";
            string displayName = string.IsNullOrWhiteSpace(rawName) ? "Custom Module" : rawName.Trim();
            string category = string.IsNullOrWhiteSpace(rawCat) ? "Modules" : rawCat.Trim();

            string safeId = string.Concat(displayName.ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-')).Trim('-');
            if (string.IsNullOrEmpty(safeId)) safeId = $"part-{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";

            try
            {
                var def = PartCreator.CreateFromSelection(safeId, displayName, category, selectedSet);
                Directory.CreateDirectory(userPartsDir);
                string xmlPath = Path.Combine(userPartsDir, $"{safeId}.xml");
                File.WriteAllText(xmlPath, PartCreator.SerializePartToXml(def));

                partLibrary.Register(def);
                RebuildLeftPalette();
                Console.WriteLine($"Saved new part '{displayName}' to {xmlPath}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to create part: {ex.Message}");
            }
        };
        dialog.Present(win);
    };

    var leftPaletteScroll = Gtk.ScrolledWindow.New();
    leftPaletteScroll.HscrollbarPolicy = Gtk.PolicyType.Never;
    leftPaletteScroll.PropagateNaturalWidth = false; //true;
    leftPaletteScroll.Vexpand = true;
    leftPaletteScroll.Hexpand = false;
    leftPaletteScroll.Child = paletteBox;

    var newBtn = Gtk.Button.NewWithLabel("Templates");
    newBtn.OnClicked += (_, _) => PromptIfUnsaved(() => stack.VisibleChildName = "templates");

    var exportBtn = Gtk.Button.NewWithLabel("Export 1:1 PDF");
    exportBtn.OnClicked += (btn, args) =>
    {
        var dialog = Adw.AlertDialog.New("Export 1:1 Scale PDF", "Configured for true 1:1 physical dimensions (72 DPI PDF points).");

        var optsBox = Gtk.Box.New(Gtk.Orientation.Vertical, 8);
        var etchCheck = Gtk.CheckButton.NewWithLabel("Copper-Only Etch Mask (Black & White)");
        etchCheck.Active = true;
        var mirrorCheck = Gtk.CheckButton.NewWithLabel("Mirror Horizontally (For Toner Transfer / Bottom Copper)");
        mirrorCheck.Active = true;

        optsBox.Append(etchCheck);
        optsBox.Append(mirrorCheck);
        dialog.ExtraChild = optsBox;

        dialog.AddResponse("cancel", "Cancel");
        dialog.AddResponse("save", "Save PDF...");
        dialog.SetResponseAppearance("save", Adw.ResponseAppearance.Suggested);

        dialog.OnResponse += async (dlg, respArgs) =>
        {
            if (respArgs.Response != "save") return;

            var fileDialog = Gtk.FileDialog.New();
            fileDialog.Title = "Save 1:1 Scale PCB PDF";
            fileDialog.InitialName = $"{activeProject.Title.Replace(' ', '_')}_1to1.pdf";

            try
            {
				var file = await fileDialog.SaveAsync(win);

                string? path = file?.GetPath();
                if (!string.IsNullOrEmpty(path))
                {
                    var exportOpts = new PdfExportOptions(
                        CopperOnlyEtchMode: etchCheck.Active,
                        MirrorHorizontal: mirrorCheck.Active
                    );
                    PdfBoardExporter.ExportToPdf(activeProject, path, exportOpts);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Export cancelled or failed: {ex.Message}");
            }
        };
        dialog.Present(win);
    };

    var exportGCodeBtn = Gtk.Button.NewWithLabel("Export G-Code");
    exportGCodeBtn.TooltipText = "Export CNC Isolation Milling & Drill G-Code (.nc)";
    exportGCodeBtn.OnClicked += (_, _) =>
    {
        var dialog = Adw.AlertDialog.New(
                         "Export CNC Isolation G-Code",
                         "Generates GRBL / LinuxCNC metric (G21) isolation contours around all copper traces and pads.");

        var optsBox = Gtk.Box.New(Gtk.Orientation.Vertical, 8);

        var toolSpin = Gtk.SpinButton.NewWithRange(0.05, 2.0, 0.05);
        toolSpin.Digits = 2;
        toolSpin.Value = 0.20;
        var toolRow = Gtk.Box.New(Gtk.Orientation.Horizontal, 8);
        toolRow.Append(Gtk.Label.New("V-Bit Tip Diameter (mm):"));
        toolRow.Append(toolSpin);

        var depthSpin = Gtk.SpinButton.NewWithRange(-1.0, -0.01, 0.01);
        depthSpin.Digits = 2;
        depthSpin.Value = -0.08;
        var depthRow = Gtk.Box.New(Gtk.Orientation.Horizontal, 8);
        depthRow.Append(Gtk.Label.New("Cut Depth Z (mm):"));
        depthRow.Append(depthSpin);

        var feedSpin = Gtk.SpinButton.NewWithRange(50, 2000, 25);
        feedSpin.Digits = 0;
        feedSpin.Value = 300;
        var feedRow = Gtk.Box.New(Gtk.Orientation.Horizontal, 8);
        feedRow.Append(Gtk.Label.New("XY Feed Rate (mm/min):"));
        feedRow.Append(feedSpin);

        var mirrorCheck = Gtk.CheckButton.NewWithLabel("Mirror Horizontally (Bottom Copper Facing Up)");
        mirrorCheck.Active = true;

        var drillCheck = Gtk.CheckButton.NewWithLabel("Also Save Matching CNC Drill File (_drill.nc)");
        drillCheck.Active = true;

        optsBox.Append(toolRow);
        optsBox.Append(depthRow);
        optsBox.Append(feedRow);
        optsBox.Append(mirrorCheck);
        optsBox.Append(drillCheck);
        dialog.ExtraChild = optsBox;

        dialog.AddResponse("cancel", "Cancel");
        dialog.AddResponse("save", "Save G-Code...");
        dialog.SetResponseAppearance("save", Adw.ResponseAppearance.Suggested);

        dialog.OnResponse += async (_, respArgs) =>
        {
            if (respArgs.Response != "save") return;

            var fileDialog = Gtk.FileDialog.New();
            fileDialog.Title = "Save Isolation Milling G-Code";
            fileDialog.InitialName = $"{activeProject.Title.Replace(' ', '_')}_etch.nc";

            try
            {
                var file = await fileDialog.SaveAsync(win);
                string? path = file?.GetPath();
                if (!string.IsNullOrEmpty(path))
                {
                    string? drillPath = drillCheck.Active
                                        ? Path.Combine(
                                            Path.GetDirectoryName(path) ?? "",
                                            $"{Path.GetFileNameWithoutExtension(path)}_drill.nc")
                                        : null;

                    var gOpts = new GCodeExportOptions(
                        ToolDiameterMm: toolSpin.Value,
                        CutDepthMm: depthSpin.Value,
                        FeedRateMmMin: feedSpin.Value,
                        MirrorHorizontal: mirrorCheck.Active
                    );
                    GCodeExporter.ExportIsolationGCode(activeProject, path, gOpts, drillPath);
                    Console.WriteLine($"Exported G-Code to {path}" + (drillPath != null ? $" and {drillPath}" : ""));
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"G-Code export cancelled or failed: {ex.Message}");
            }
        };

        dialog.Present(win);
    };
    
    var copperViewBtn = Gtk.ToggleButton.NewWithLabel("Copper View");
    copperViewBtn.TooltipText = "Hide component bodies to inspect pads & traces";
    copperViewBtn.OnToggled += (btn, args) =>
    {
        copperOnlyView = btn.Active;
        canvas.QueueDraw();
    };
    
    

    var gridOptions = new (string Label, Size Spacing)[]
    {
        ("Grid: 0.1\" (2.54mm)", Size.Inches(0.1)),
        ("Grid: 0.05\" (1.27mm)", Size.Inches(0.05)),
        ("Grid: 2.0 mm", Size.Mm(2.0)),
        ("Grid: 1.0 mm", Size.Mm(1.0)),
        ("Grid: 0.5 mm", Size.Mm(0.5))
    };

    var gridDropDown = Gtk.DropDown.NewFromStrings(gridOptions.Select(g => g.Label).ToArray());
    gridDropDown.TooltipText = "Change snap grid (Hold Shift for free placement)";
    gridDropDown.OnNotify += (sender, args) =>
    {
        if (args.Pspec.GetName() == "selected")
        {
            uint idx = gridDropDown.Selected;
            if (idx < gridOptions.Length)
            {
                activeProject.GridSpacing = gridOptions[idx].Spacing;
                canvas.QueueDraw();
            }
        }
    };

    win.OnCloseRequest += (_, _) =>
    {
        if (!isDirty)
            return false; // Allow window to close immediately

        PromptIfUnsaved(() =>
        {
            isDirty = false;
            win.Close();
        });
        return true; // Pause close until user chooses Save / Discard / Cancel
    };


    var openBtn = Gtk.Button.NewWithLabel("Open");
    openBtn.TooltipText = "Open Project (Ctrl+O)";
    openBtn.OnClicked += (_, _) => PromptIfUnsaved(async () => await PerformOpenAsync());

    var saveBtn = Gtk.Button.NewWithLabel("Save");
    saveBtn.TooltipText = "Save Project (Ctrl+S)";
    saveBtn.OnClicked += async (btn, args) => await PerformSaveAsync();

    var mainBody = Gtk.Box.New(Gtk.Orientation.Horizontal, 0);
    mainBody.Append(leftPaletteScroll);
    mainBody.Append(Gtk.Separator.New(Gtk.Orientation.Vertical));
    mainBody.Append(splitView);
    var titleBar = Adw.HeaderBar.New();

    var header = Adw.HeaderBar.New();
    header.ShowEndTitleButtons = false;   // Keep close/maximize buttons on titleBar only
    header.TitleWidget = Gtk.Box.New(Gtk.Orientation.Horizontal, 0); // Hide squeezed center title

    var workspaceView = Adw.ToolbarView.New();
    workspaceView.AddTopBar(titleBar);
    workspaceView.AddTopBar(header);
    workspaceView.Content = mainBody;

var fitBtn = Gtk.Button.NewFromIconName("zoom-fit-best-symbolic");
fitBtn.TooltipText = "Zoom to Fit Board (Ctrl+0)";
fitBtn.OnClicked += (_, _) => ZoomToFitBoard();
header.PackEnd(fitBtn);

    header.PackStart(newBtn);
    header.PackStart(openBtn);
    header.PackStart(saveBtn);
    header.PackStart(exportBtn);
    header.PackStart(undoBtn);
    header.PackStart(copyBtn);
    header.PackStart(pasteBtn);
    header.PackStart(deleteBtn);
    header.PackStart(rotateBtn);
    header.PackEnd(toggleSidebarBtn);
    header.PackEnd(copperViewBtn);
    header.PackEnd(gridDropDown);
    header.PackStart(savePartBtn);

    foreach (var tpl in BuiltInTemplates.All)
    {
        var rowBtn = Gtk.Button.NewWithLabel($"{tpl.DisplayName} — {tpl.Description}");
        rowBtn.AddCssClass("pill");
        rowBtn.OnClicked += (_, _) =>
        {
            activeProject = tpl.CreateProject();
            undoManager.Clear();
            selectedComp = null;
            pendingLineStart = null;
            RebuildPropertiesPanel();
            stack.VisibleChildName = "workspace";
            canvas.QueueDraw();
        };
        templateBox.Append(rowBtn);
    }
    statusPage.Child = templateBox;
    stack.AddNamed(statusPage, "templates");
    stack.AddNamed(workspaceView, "workspace");
    stack.VisibleChildName = "templates";
    win.Content = stack;
    win.Present();
};
return app.RunWithSynchronizationContext(args);

