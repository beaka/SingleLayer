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
    }




    var openFromStartBtn = Gtk.Button.NewWithLabel("Open Existing Board (.slp)...");
    openFromStartBtn.OnClicked += async (btn, args) => await PerformOpenAsync();
    templateBox.Append(openFromStartBtn);


    void PerformRotateSelected()
    {
        if (selectedComp != null && selectedComp is not BoardBaseComponent)
        {
            undoManager.RecordSnapshot(activeProject);
            selectedComp.Rotate90();
            RefreshActionButtons();
            canvas.QueueDraw();
        }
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

        var headerLbl = Gtk.Label.New(selectedComp?.Name ?? "No Selection");
        headerLbl.Xalign = 0;
        headerLbl.AddCssClass("title-4");
        propsBox.Append(headerLbl);

        if (selectedComp is CopperTrace trace)
        {
            double currentMm = Size.FromPixels(trace.Thickness.ToPixels(), SizeUnit.Millimeters).Value;
            propsBox.Append(MakeMmSpinner("Trace Width (mm)", currentMm, 0.2, 10.0, 0.1, val =>
            {
                undoManager.RecordSnapshot(activeProject);
                trace.Thickness = Size.Mm(val);
                RefreshActionButtons();
                canvas.QueueDraw();
            }));
        }
        else if (selectedComp is SolderPad pad)
        {
            double outerMm = Size.FromPixels(pad.OuterDiameter.ToPixels(), SizeUnit.Millimeters).Value;
            double holeMm = Size.FromPixels(pad.HoleDiameter.ToPixels(), SizeUnit.Millimeters).Value;

            propsBox.Append(MakeMmSpinner("Pad Outer Diameter (mm)", outerMm, 1.0, 12.0, 0.1, val =>
            {
                undoManager.RecordSnapshot(activeProject);
                pad.OuterDiameter = Size.Mm(val);
                RefreshActionButtons();
                canvas.QueueDraw();
            }));

            propsBox.Append(MakeMmSpinner("Drill Hole Diameter (mm)", holeMm, 0.3, 6.0, 0.1, val =>
            {
                undoManager.RecordSnapshot(activeProject);
                pad.HoleDiameter = Size.Mm(val);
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
                    board.MoveControlPoint(1, new Point2D(Size.Mm(val).ToPixels(), board.ControlPoints[1].Y));
                    RefreshActionButtons();
                    canvas.QueueDraw();
                }));

                propsBox.Append(MakeMmSpinner("Board Height (mm)", hMm, 10, 500, 5, val =>
                {
                    undoManager.RecordSnapshot(activeProject);
                    board.MoveControlPoint(1, new Point2D(board.ControlPoints[1].X, Size.Mm(val).ToPixels()));
                    RefreshActionButtons();
                    canvas.QueueDraw();
                }));
            }
        }
    }

    string? currentFilePath = null;

    async Task PerformSaveAsync(bool forceSaveAs = false)
    {
        if (!forceSaveAs && !string.IsNullOrEmpty(currentFilePath))
        {
            ProjectSerializer.SaveToFile(activeProject, currentFilePath);
            win.Title = $"SingleLayer — {Path.GetFileName(currentFilePath)}";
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


    void PerformUndo()
    {
        if (undoManager.Undo(activeProject))
        {
            selectedComp = null;
            pendingLineStart = null;
            RebuildPropertiesPanel();
            canvas.QueueDraw();
        }
    }

    void PerformDeleteSelected()
    {
        var toRemove = selectedSet.Where(c => c is not BoardBaseComponent).ToList();
        if (toRemove.Count > 0)
        {
            undoManager.RecordSnapshot(activeProject);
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
    
        Point2D GetTargetPoint(Point2D rawBoardPt) =>
    isShiftDown ? rawBoardPt : activeProject.SnapPoint(rawBoardPt);


    canvas.SetDrawFunc((_, cr, w, h) =>
    {
        cr.SetSourceRgb(0.14, 0.14, 0.16);
        cr.Paint();

        cr.Translate(panX, panY);
        cr.Scale(zoom, zoom);

        var gfx = new CairoGraphicsAdapter(cr);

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

        if (pendingLineStart is Point2D startPt)
        {
            if (activeTool == "SilkRect")
                new SilkRect(startPt, cursorSnapped).Draw(gfx, isSelected: true);
            else if (activeTool == "SilkCircle")
                new SilkCircle(startPt, cursorSnapped).Draw(gfx, isSelected: true);
            else
            {
                gfx.SetColor(activeTool == "Jumper" ? RgbColor.JumperRed : activeTool == "SilkLine" ? new RgbColor(0.95, 0.95, 0.97) : RgbColor.Copper);
                gfx.SetLineWidth(activeTool == "SilkLine" ? 2.0 : 4.0);
                gfx.DrawLine(startPt, cursorSnapped);
            }
        }

    });

    var motion = Gtk.EventControllerMotion.New();
    motion.OnMotion += (_, e) =>
    {
        cursorSnapped = GetTargetPoint(ScreenToBoard(e.X, e.Y));
        if (pendingLineStart != null) canvas.QueueDraw();
    };
    canvas.AddController(motion);

    var scroll = Gtk.EventControllerScroll.New(Gtk.EventControllerScrollFlags.Vertical);
    scroll.OnScroll += (_, e) =>
    {
        zoom = Math.Clamp(zoom * (e.Dy < 0 ? 1.15 : 0.87), 0.3, 8.0);
        canvas.QueueDraw();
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
            var pad = new SolderPad(snapped);
            activeProject.AddComponent(pad);
            selectedComp = pad;
        }
        else if (activeTool is "Dip8" or "Dip14" or "Dip16")
        {
            int pins = activeTool == "Dip16" ? 16 : activeTool == "Dip14" ? 14 : 8;
            undoManager.RecordSnapshot(activeProject);
            var ic = new DipIc(snapped, pins);
            activeProject.AddComponent(ic);
            selectedComp = ic;
        }
        else if (activeTool == "Header4")
        {
            undoManager.RecordSnapshot(activeProject);
            var hdr = new PinHeader(snapped, pinCount: 4);
            activeProject.AddComponent(hdr);
            selectedComp = hdr;
        }
        else if (activeTool is "CopperTrace" or "Jumper" or "Resistor" or "SilkLine" or "SilkRect" or "SilkCircle")
        {
            if (pendingLineStart == null)
                pendingLineStart = snapped;
            else
            {
                undoManager.RecordSnapshot(activeProject);
                ISingleLayerComponent shape = activeTool switch
            {
                "Jumper" => new Jumper(pendingLineStart.Value, snapped),
                    "Resistor" => new AxialResistor(pendingLineStart.Value, snapped),
                    "SilkLine" => new SilkLine(pendingLineStart.Value, snapped),
                    "SilkRect" => new SilkRect(pendingLineStart.Value, snapped),
                    "SilkCircle" => new SilkCircle(pendingLineStart.Value, snapped),
                    _ => new CopperTrace(pendingLineStart.Value, snapped)
                };
                activeProject.AddComponent(shape);
                selectedSet.Clear();
                selectedSet.Add(shape);
                selectedComp = shape;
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
                var part = new CustomPartComponent(def, snapped);
                activeProject.AddComponent(part);
                selectedComp = part;
            }
        }
        else if (activeTool == "SilkText")
        {
            undoManager.RecordSnapshot(activeProject);
            var lbl = new SilkText(snapped, "R1");
            activeProject.AddComponent(lbl);
            selectedSet.Clear();
            selectedSet.Add(lbl);
            selectedComp = lbl;
        }
        else if (activeTool == "TrackCut")
        {
            undoManager.RecordSnapshot(activeProject);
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
             ("Jumper", "Jumper"),
             ("TrackCut", "Track Cut")
         ]),
        ("ICs", [
             ("Dip8", "DIP-8"),
             ("Dip14", "DIP-14"),
             ("Dip16", "DIP-16")
         ]),
        ("Parts", [
             ("Resistor", "Resistor"),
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
                btn.Hexpand = false; //true;
                if (groupLeader == null) {
                    groupLeader = btn;
                    btn.Active = true;
                }
                else btn.SetGroup(groupLeader);

                btn.OnToggled += (senderBtn, args) =>
                {
                    if (senderBtn.Active)
                    {
                        activeTool = toolId;
                        pendingLineStart = null;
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
    newBtn.OnClicked += (_, _) => stack.VisibleChildName = "templates";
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
    



    var openBtn = Gtk.Button.NewWithLabel("Open");
    openBtn.TooltipText = "Open Project (Ctrl+O)";
    openBtn.OnClicked += async (btn, args) => await PerformOpenAsync();

    var saveBtn = Gtk.Button.NewWithLabel("Save");
    saveBtn.TooltipText = "Save Project (Ctrl+S)";
    saveBtn.OnClicked += async (btn, args) => await PerformSaveAsync();



    var mainBody = Gtk.Box.New(Gtk.Orientation.Horizontal, 0);
    mainBody.Append(leftPaletteScroll);
    mainBody.Append(Gtk.Separator.New(Gtk.Orientation.Vertical));
    mainBody.Append(splitView);
    var header = Adw.HeaderBar.New();
    var workspaceView = Adw.ToolbarView.New();
    workspaceView.AddTopBar(header);
    workspaceView.Content = mainBody;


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

