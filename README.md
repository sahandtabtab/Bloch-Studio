# Bloch Studio

Make a Bloch-sphere figure or animation from measured or simulated XYZ trajectories. Overlay datasets with different time grids, inspect the vector components and export the result offline.

**Bloch Studio requires Windows with .NET Framework 4.8 or newer.** The framework must be installed on each PC where you run the app.

![The editor with a synthetic comparison and the X component over time](docs/editor.png)

## Run the Windows app

Copy **`dist/BlochStudio.exe`** to the PC and double-click it. This is the only file you need to copy. The app uses Windows desktop libraries and system fonts. It has no installer, package downloads, server or Blender dependency. The executable is unsigned.

If you have the source checkout, [build it locally](#build-and-check) to create the executable. Build outputs are excluded from Git.

1. Press **Space** to animate the built-in synthetic example. Drag the sphere to orbit, scroll to zoom and click the zoom percentage to fit. **Home** above the figure resets the camera.
2. Drag along the graph to scrub. Select **Import** or drop a CSV onto the editor. Check the column mapping and timing. The first import replaces the example. Further imports add overlays.
3. Select a dataset to edit its name, color, vector, tip, trail, scale, interpolation or time offset. The eye toggles visibility. **Reload** lets you pick a new CSV while retaining the layer’s styling.
4. Choose a component, magnitude, vector separation or angular deviation above the graph. Comparisons use the first two visible trajectories in list order. Angles are undefined when either vector has zero length.
5. Use **Save** to write a portable `.bloch` project. **Export** writes the square figure without the editor, graph or legend.

## CSV data

Use a comma-separated table with one sample per row. The following example has irregular timing in seconds.

```csv
time,x,y,z
0,0,0,1
0.25,0.6,0,0.8
0.8,0.8,0.6,0
1.5,0,0.5,0
```

- Three columns default to **X, Y, Z**. Four default to **time, X, Y, Z**. Common headers such as `t,Mx,My,Mz` are detected. For other names, select the header checkbox and map the columns. Extra columns can be left unused.
- Use finite real numbers with decimal points. Timestamps must increase strictly. Blank lines and lines starting with `#` are ignored. Each row must have the same number of fields.
- Without timestamps, choose **Use duration**. Samples span zero through the specified duration, including both endpoints. The initial suggestion is five seconds. A single row makes a still.
- **Hold samples** keeps the last supplied value until the next timestamp. **Linear XYZ** interpolates components. A solid or dashed trail connects the sample positions in order. Choose **Points** with **Hold samples** to keep measured points distinct.
- Time offsets shift whole trajectories. The timeline spans the union of the layer ranges, including hidden layers. Outside a layer’s range its nearest endpoint is held. **Display scale** affects drawing only. Readouts, comparisons and saved samples retain the supplied magnitudes.
- The current limits are 16 layers and 250,000 samples per layer. Large point clouds and long trails can slow preview. The sphere uses a right-handed frame with +Z up.

The version 1 project is XML with embedded samples, style settings, camera keys and playback settings. It stores dataset display names, which initially come from the filenames. Review the names and embedded data before sharing. Original source paths are omitted.

## Camera and playback

Move the playhead, orbit or zoom and press **K** to record the view. Repeat at another time, then play. Click a diamond along the graph to return to a key. Press **K** again to update it after changing the view. Use **Camera** (the diamond button on narrow windows) to remove keys, change easing or create a 360° orbit. The orbit replaces existing keys and can be undone.

The camera follows the shortest azimuth change between keys and interpolates zoom multiplicatively. Add intermediate keys for a longer turn. A manual view change between keys stays in effect until the next seek. Record the view to keep it in an animation.

| Shortcut | Action |
| --- | --- |
| Space | Play or pause |
| Left / Right | Step through the selected dataset |
| Home / End | Seek to the timeline boundaries |
| K | Add or update a camera key |
| F / Esc | Toggle or leave presentation view |
| Ctrl+I / Ctrl+O | Import data or open a project |
| Ctrl+S / Ctrl+E | Save a project or export the figure |
| Ctrl+Z / Ctrl+Y | Undo or redo edits |

## Export

| Format | Options |
| --- | --- |
| SVG | Physical width in mm, editable paths and text |
| PDF | Physical width in mm, vector geometry and outlined glyphs |
| PNG | 64–6000 pixels per side |
| Animated GIF | 64–1600 pixels, opaque background, loop or play once |
| ZIP of PNG frames | 64–4096 pixels, 1–120 fps, numbered from zero |

Transparent backgrounds are available for all formats except GIF. SVG text uses installed fonts, so spacing can vary across machines. Use PDF to preserve glyph shapes.

Animations use the full timeline and the selected playback speed. Frame *i* samples the start time plus *i* times speed divided by fps. The last boundary is excluded. A 15-second range at 1× and 60 fps gives 900 frames. Partial frame counts round up. The still exporter can capture the exact final boundary. GIF supports 1, 2, 4, 5, 10, 20, 25 and 50 fps so each frame lasts a whole number of centiseconds. Players may impose their own playback limits. Animation exports are limited to 100,000 frames.

## Build and check

Use 64-bit Windows with Windows PowerShell and .NET Framework 4.8. Run from the repository root.

```powershell
.\build.ps1 -Test
```

On a machine that requires signed scripts, review the local script first. A process-scoped invocation for a trusted checkout is available without changing the machine policy.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Test
```

The script uses the Windows Framework C# compiler and embeds the editor layout and icon. It writes the standalone app to `dist` and local test images and compiler output to `out`. Omit `-Test` for a build only. After a test build, run `.\out\Checks.exe --windows` from the repository root in an interactive session to exercise native dialogs and the animation worker with synthetic data.

## Current scope

This first Windows build supports one sphere with CSV overlays. Multi-panel layouts, spatial ensembles, NPY/NPZ import, LaTeX typesetting and MP4/WebM output remain future work. Physics simulations and experimental processing happen upstream.
