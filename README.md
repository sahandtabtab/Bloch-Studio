# Bloch Studio

Make a Bloch-sphere figure or animation from measured or simulated XYZ trajectories. Overlay datasets with different time grids, inspect the vector components and export the result offline.

**Bloch Studio requires Windows with .NET Framework 4.8 or newer.** The framework must be installed on each PC where you run the app.

MP4 export also uses the [Windows Media Foundation H.264 encoder](https://learn.microsoft.com/en-us/windows/win32/medfound/h-264-video-encoder). GIF, PNG sequences and still exports work without that encoder.

![The default editor with a synthetic comparison and a slim scrubber](docs/editor.png)

## Run the Windows app

Copy **`dist/BlochStudio.exe`** to the PC and double-click it. This is the only file you need to copy. The app uses Windows desktop libraries and system fonts. It has no installer, package downloads, server or Blender dependency. The executable is unsigned.

If you have the source checkout, [build it locally](#build-and-check) to create the executable. Build outputs are excluded from Git.

1. Press **Space** to animate the built-in synthetic example. One full pass takes five seconds. Drag the sphere to orbit, scroll to zoom and click the zoom percentage to fit. **Home** above the figure resets the camera.
2. Drag the slim time bar to scrub. Select **Import** or drop a CSV onto the editor. Check the column mapping and timing. The first import replaces the example. Further imports add overlays.
3. Select a dataset to edit its name, color, vector, tip, trail, scale, interpolation or time offset. The eye toggles visibility. **Reload** lets you pick a new CSV while retaining the layer’s styling.
4. Set **Duration** in seconds and press **Enter**. Open **Plots** beside it to choose one or more synchronized panels.
5. Use **Save** to write a portable `.bloch` project. **Export** can include the visible plots below the sphere.

## Live angles

In **Data**, select a visible trajectory. Under **Figure**, check **(θ, φ)** to show each angle in degrees on its matching arc. The numbers stay upright as you orbit. When an arc is too short to fit its number, the value sits just beside its midpoint. Select another trajectory to move the annotation to it.

- **θ** (amber) measures the angle from +Z, from 0° to 180°.
- **φ** (teal) measures the azimuth in the XY plane from +X toward +Y, from 0° up to 360°.

At either pole, φ is undefined. At zero magnitude, both angles are undefined. The sphere omits undefined angles. Orbiting, zooming and changing the display scale leave the measurements unchanged.

The overlay is off by default. Projects remember your choice. When enabled, both angles appear in still and animated exports. Each frame uses the vector at that timestamp, including any XYZ interpolation. [View the overlay in dark mode](docs/angles.png).

## Synchronized plots

New figures open with the plots hidden. Check individual entries in **Plots** to stack them in selection order, or use **Show X, Y and Z** for three component panels. Drag anywhere on any plot to move the shared playhead. **Hide all plots** restores the slim time bar. Projects remember the selection. Older projects reopen with their previous single panel.

![Three synchronized component panels beneath the sphere](docs/plots.png)

Choose **θ · Polar angle** or **φ · Azimuth** in **Plots** to chart either or both angles in degrees. These panels work with a single trajectory and are independent of the **(θ, φ)** checkbox. Their axis labels match the arc colors. Each trace uses the dataset’s own color and line or point style, just like the component and magnitude panels.

The plots follow the same XYZ sampling as the sphere. Lines break where an angle is undefined. When φ crosses 0°/360°, the trace continues at the opposite edge of the plot. [See both angle plots with the sphere labels](docs/angle-plots.png).

Vector separation (|ΔM|) and angular deviation (α) compare the first two visible trajectories in list order. The deviation is undefined when either vector has zero length.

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
- New CSV imports start with **Linear XYZ**, which interpolates each component between neighboring timestamps. **Hold samples** keeps the last supplied value until the next timestamp. A solid or dashed trail connects the sample positions in order. Choose **Points** with **Hold samples** to keep measured points distinct.
- Time offsets shift whole trajectories. The timeline spans the union of the layer ranges, including hidden layers. Outside a layer’s range its nearest endpoint is held. **Display scale** affects drawing only. Readouts, comparisons and saved samples retain the supplied magnitudes.
- The current limits are 16 layers and 250,000 samples per layer. Large point clouds and long trails can slow preview. The sphere uses a right-handed frame with +Z up.

The version 1 project is XML with embedded samples, style settings, camera keys and playback settings. It stores dataset display names, which initially come from the filenames. Review the names and embedded data before sharing. Original source paths are omitted.

## Camera and playback

Move the playhead, orbit or zoom and press **K** to record the view. Repeat at another time, then play. Click a diamond on the scrubber or above the plots to return to a key. Press **K** again to update it after changing the view. Use **Camera** (the diamond button on narrow windows) to remove keys, change easing or create a 360° orbit. The orbit replaces existing keys and can be undone.

**Duration** sets the elapsed seconds for one complete pass, including any camera motion. Enter a positive number such as `3.75` and press **Enter** or click away. The playhead stays in place. The example covers ten seconds of data in five seconds. The `t` readout, plot axes and saved samples keep their original scientific timestamps.

The first CSV import starts with the full data range as the playback duration. Until you edit **Duration**, it follows changes to that range. Projects remember your setting. Older projects convert their saved speed to seconds when opened.

Changing the theme, editing a layer, showing plots, undoing an edit or scrubbing keeps playback running. Use **Space** or the playback button to pause. With looping off, playback stops at the end. The preview follows elapsed time and smooths out uneven display updates. With a stationary camera, completed sections of a long trail are reused. **Hold samples** intentionally moves in steps.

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

By default every format exports the square sphere view. Select panels under **Plots**, then check **Include visible plots** in **Export** to add them with a shared time axis and playhead. The cursor follows the animation in GIF, MP4 and PNG sequences. The requested width stays fixed and the height grows with each panel. The dialog shows the final dimensions. Editor controls, camera key diamonds and the editor legend stay out of the file.

| Format | Options |
| --- | --- |
| SVG | Physical width in mm, editable paths and text |
| PDF | Physical width in mm, vector geometry and outlined glyphs |
| PNG | 64–6000 pixels wide |
| Animated GIF | 64–1600 pixels wide, 1–50 fps, opaque background, loop or play once |
| ZIP of PNG frames | 64–4096 pixels wide, 1–120 fps, numbered from zero |
| MP4 video | H.264, 1–120 fps, even width from 64 to 4096 pixels, maximum height 4096 pixels, opaque background |

Transparent backgrounds are available for SVG, PDF, PNG and PNG sequences. SVG text uses installed fonts, so spacing can vary across machines. Use PDF to preserve glyph shapes. MP4 pads the bottom edge to an even height when needed. The Windows encoder can limit which sizes and rates are available on a given PC.

### Animation timing

Choose GIF, ZIP or MP4 to set **Duration (s)** and **Target fps**. The initial duration comes from the timeline. Editing it here affects only this export. The dialog shows the frame count, duration and effective frame rate.

The exporter rounds duration × target fps to the nearest whole frame, with halves rounded up and at least one frame. It distributes those frames across the requested duration. For example, 15 seconds at 60 fps gives 900 frames. A 1.25-second clip at a target of 7 fps gives 9 frames at 7.2 fps. When importing a PNG sequence into another editor, use the displayed effective rate. The limit is 100,000 frames.

**Interpolate XYZ between samples** is enabled by default. Each output frame samples the original trajectory at its own time, linearly interpolating the components before projection and drawing. Point-only measurements stay discrete. Clear the checkbox to respect each layer’s sampling setting, including **Hold samples**. Camera motion, plot cursors and trails use the same timestamp. Preview performance has no effect on the encoded frames.

The first frame samples the start of the data range. The last frame occupies the interval just before the end. Use a still export for the exact final boundary. GIF stores delays in hundredths of a second, so the exporter rounds the total time and distributes the delays across the clip. GIF players may impose their own playback limits.

## Build and check

Use 64-bit Windows with Windows PowerShell and .NET Framework 4.8. Run from the repository root.

```powershell
.\build.ps1 -Test
```

On a machine that requires signed scripts, review the local script first. A process-scoped invocation for a trusted checkout is available without changing the machine policy.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Test
```

The script uses the Windows Framework C# compiler and embeds the editor layout and icon. It writes the standalone app to `dist` and local test images and compiler output to `out`. Omit `-Test` for a build only. Use `-TestOnly` to run the checks while keeping the current executable open. After a test build, run `.\out\Checks.exe --windows` from the repository root in an interactive session to check menus in both themes, dialogs and the animation worker with synthetic data.

Run `.\out\Checks.exe --benchmark` after a test build to measure offscreen frame preparation for the example, an orbit, a dense trajectory and the three-panel layout. Use `.\out\Checks.exe --live` in a desktop session to measure update intervals in a real window. Neither test measures physical monitor output. Run `.\out\Checks.exe --video` to verify native MP4 encoding, frame counts, duration and cancellation.

## Current scope

This Windows build supports one sphere with CSV overlays and up to eight synchronized plots. Multi-sphere layouts, spatial ensembles, NPY/NPZ import, LaTeX typesetting and WebM output remain future work. Physics simulations and experimental processing happen upstream.
