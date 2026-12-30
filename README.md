# SingleLayer

**A fast, native Wayland GTK4 single-sided PCB and stripboard layout editor for Linux.**

Inspired by [DIY Layout Creator (DIYLC)](https://github.com) and written from scratch in C# (.NET 8) with GTK4 (`libadwaita`) and Cairo, **SingleLayer** focuses purely on what hobbyists need for single-sided home etching, CNC isolation milling, and Veroboard/stripboard prototyping—without the bloat of multi-layer industrial ECAD suites or blurry XWayland rendering.

Created with the help of Google Gemini

![SingleLayer Screenshot](images/singlelayerv0.1.png)

---

## Features

* **Crisp Native Wayland & HiDPI Rendering:** Built on GTK4, `libadwaita`, and Cairo (`200 DPI` internal coordinate grid) for razor-sharp traces, pads, and grid dots at any monitor scaling factor.
* **Template-First Workflow:** Start immediately from a **Single-Sided Copper PCB** or a **Stripboard (Veroboard)** template complete with `0.1"` (`2.54 mm`) copper tracks and pre-drilled hole matrices.
* **Single-Sided Routing & Prototyping Tools:**
  * Solder pads, copper traces, top-side wire jumpers, and stripboard spot-face **Track Cuts**.
  * Built-in through-hole parts (`DIP-8`, `DIP-14`, `DIP-16`, axial resistors, and pin headers).
  * Translucent component bodies + a **Copper View (X-Ray)** toggle to inspect pads and traces underneath parts.
* **Visual Custom Part Builder & Runtime XML Library:**
  * Drop `.xml` part definitions into `~/SingleLayer/parts/` (or `./parts/`) and they load automatically at startup.
  * **No manual XML required:** Draw pads and silkscreen outlines (`Line`, `Box`, `Circle`) right on your board, drag a rubber-band selection box around them, and click **Save as Part** to add them to your library immediately.
* **Silkscreen & Keep-Out Annotations:** Place movable, rotatable, live-editable text labels (`R1`, `C1`, `U1`, `GND`, `+9V`) and physical keep-out boxes/circles.
* **True 1:1 Physical-Scale PDF Export:** Exports directly via Cairo (`72 DPI` PDF points) with **Copper-Only Black & White Etch Mask** mode and **Horizontal Mirroring** ready for toner transfer or photoresist UV exposure.
* **Human-Readable XML Project Files:** Save and reload board layouts cleanly with full undo history.
* **Multi-Selection & Copy/Paste:** Drag a rubber-band box to select multiple pads, traces, parts, or labels, drag the entire group together across the grid, or duplicate selections with `Ctrl + C` / `Ctrl + V` (or the header **Copy** / **Paste** buttons).
* **Custom Parts with Pin Labels:** Any silkscreen text labels (`GND`, `5V`, `D2`, `A0`) included in a **Save as Part** selection are saved as `<Text>` elements inside the part's `.xml` definition and rotate automatically with the part.
* **Free Off-Grid Placement** | Hold `Shift` while clicking or dragging 
* **Switch Grid Spacing (Imperial / Metric)** | Header **Grid** dropdown (`0.1"`, `0.05"`, `2.0 mm`, `1.0 mm`, `0.5 mm`) 
* **Point-to-Point Auto Trace (`AutoRoute`):** Click any two pins or grid points to automatically route a single-layer trace around existing pads, IC pins, and copper tracks with live `Default Width (mm)` and `Clearance (mm)` tuning.
* **Magnetic Pin-Snapping:** Copper traces, auto-routes, and jumpers automatically lock dead-center onto nearby imperial or off-grid metric component pins (with a live cyan target ring).
* **Dedicated Title Bar & Unsaved-Changes Guard:** Clean two-tier top bar with an unsaved `*` indicator and a **Save / Discard / Cancel** prompt before closing or opening another board.


---

## Requirements

* **.NET 8.0 SDK** (or newer)
* **GTK4** (`libgtk-4-1`) and **libadwaita** (`libadwaita-1-0`) — pre-installed on modern GNOME desktops

### Installing Prerequisites

**Fedora:**
```bash
sudo dnf install -y dotnet-sdk-8.0 gtk4 libadwaita
```

**Ubuntu / Debian / Linux Mint:**
```bash
sudo apt update && sudo apt install -y dotnet-sdk-8.0 libgtk-4-1 libadwaita-1-0
```

**Arch Linux:**
```bash
sudo pacman -S dotnet-sdk gtk4 libadwaita
```

---

## Quick Start

1. **Clone the repository:**
   ```bash
   git clone https://github.com/beaka/SingleLayer.git
   cd SingleLayer
   ```

2. **Run the unit test suite (`SingleLayer.Core.Tests`):**
   ```bash
   dotnet test
   ```

3. **Launch SingleLayer:**
   ```bash
   dotnet run --project SingleLayer.Gtk
   ```

---

## Controls & Keyboard Shortcuts

| Action | Shortcut / Control |
| :--- | :--- |
| **Place / Select / Drag Control Point** | `Left Click` / `Left Drag` |
| **Rubber-Band Multi-Select** | `Left Drag` on empty board space (in **Select** mode) |
| **Pan Canvas** | `Middle-Click Drag` |
| **Zoom In / Out** | `Mouse Scroll Wheel` |
| **Rotate Selected Part 90°** | `R` (or **Rotate** button) |
| **Delete Selected Item(s)** | `Delete` / `Backspace` (or **Delete** button) |
| **Undo** | `Ctrl + Z` (or **Undo** button) |
| **Cancel Active Line / Clear Selection** | `Escape` |
| **Save Project** | `Ctrl + S` (or **Save** button) |
| **Open Project** | `Ctrl + O` (or **Open** button) |

---

## Custom XML Parts (`~/SingleLayer/parts`)

SingleLayer automatically loads any `.xml` footprint files placed in **`~/SingleLayer/parts/`** (and `./parts/` in the application folder). You can create parts visually inside the app using **Save as Part**, or write/tweak them directly in any text editor using the internal `200 DPI` grid (`20` units = `0.1"` = `2.54 mm`):

```xml
<?xml version="1.0" encoding="utf-8"?>
<PartDefinition Id="to92-transistor" Name="TO-92" Category="Transistors">
  <Pin X="0" Y="0" PadMm="1.9" HoleMm="0.8" />
  <Pin X="20" Y="0" PadMm="1.9" HoleMm="0.8" />
  <Pin X="40" Y="0" PadMm="1.9" HoleMm="0.8" />
  <Circle X="20" Y="-4" Radius="18" Color="#2a2a2e73" Fill="true" />
  <Line X1="4" Y1="6" X2="36" Y2="6" Width="2.5" Color="#b0b0b5e6" />
</PartDefinition>
```

---

## Architecture

* **`SingleLayer.Core`:** UI-agnostic engine containing `200 DPI` unit conversions, board templates, Z-ordered component rendering (`IGraphicsContext`), custom XML part parsing/creation, undo snapshots, 1:1 PDF scaling math, and project XML serialization.
* **`SingleLayer.Core.Tests`:** `xUnit` test suite covering coordinate snapping, Z-order layering, rotation math, custom part normalization, PDF scaling, and XML round-trips.
* **`SingleLayer.Gtk`:** Native Wayland GTK4 + `libadwaita` interface backed by a `Cairo` rendering adapter (`CairoGraphicsAdapter`).

---

## License

This project is open source under the [MIT License](LICENSE).
