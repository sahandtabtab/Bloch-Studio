# Bloch Studio

Make a Bloch-sphere figure or animation from measured or simulated XYZ trajectories. Overlay datasets with different time grids, inspect vector components and export the result offline. The optional [simulation editor](#simulate-a-control-sequence) also lets you draw or import controls and study one spin or an ensemble.

**Bloch Studio requires Windows with .NET Framework 4.8 or newer.** The framework must be installed on each PC where you run the app.

MP4 export also uses the [Windows Media Foundation H.264 encoder](https://learn.microsoft.com/en-us/windows/win32/medfound/h-264-video-encoder). GIF, PNG sequences and still exports work without that encoder.

![The default editor with a synthetic comparison and a slim scrubber](docs/editor.png)

## Run the Windows app

Copy **`dist/BlochStudio.exe`** to the PC and double-click it. This is the only file you need to copy. Simulate creates a local `BlochStudio-data` folder beside the executable for recovery and named pulses. Copy it too if you want your library on another PC. The app uses Windows desktop libraries and system fonts. It has no installer, package downloads, server or Blender dependency. The executable is unsigned.

If you have the source checkout, [build it locally](#build-and-check) to create the executable. Build outputs are excluded from Git. To check a downloaded executable, compare the result of `Get-FileHash .\BlochStudio.exe -Algorithm SHA256` in PowerShell with the published `BlochStudio.exe.sha256` file.

**Privacy.** Bloch Studio processes data locally and has no telemetry. The automatic draft and named pulses can contain your control waveforms. On a shared PC, keep the executable and its data folder in a private location. Review embedded samples and dataset names before sharing a project.

1. Press **Space** to animate the built-in synthetic example. One full pass takes five seconds. Drag the sphere to orbit, scroll to zoom and click the zoom percentage to fit. **Home** above the figure resets the camera.
2. Drag the slim time bar to scrub. Select **Import** or drop a CSV onto the editor. Check the column mapping and timing. The first import replaces the example. Further imports add overlays.
3. Select a dataset to edit its name, color, vector, tip, trail, scale, interpolation or time offset. The eye toggles visibility. **Reload** lets you pick a new CSV while retaining the layer’s styling.
4. Set **Duration** in seconds and press **Enter**. Open **Plots** beside it to choose one or more synchronized panels.
5. Use **Save** to write a portable `.bloch` project. **Export** can include the visible plots below the sphere.

## Choose a theme

Open the theme menu in the top bar. **Classic Light** and **Classic Dark** retain the color palette. **[Minimal Light](docs/minimal-light.png)** and **[Minimal Dark](docs/minimal-dark.png)** use neutral backgrounds, gray tones and fewer rules. Use different strokes or points to distinguish overlapping trajectories in monochrome. Each project remembers its theme. The **Figure theme** menu in Export can override it for one export.

## Switch between rotating and lab frames

Under **Figure → Frame**, choose **Lab** and enter the signed Larmor frequency $\omega_0/(2\pi)$ in Hz. Press **Enter** to apply it. Select **Rotating** to return to the original view. The switch works in both Visualize and Simulate and preserves the playhead, playback state, camera and waveform.

Open **Simulate** from the built-in demo and select **Presets → (π)ₓ pulse**. Select **Lab**, enter `3 kHz`, and press **Enter**. Press **Home** on the keyboard and then **Space** to play from the start. The reference frame makes three turns during the 1 ms sequence. Toggle back to **Rotating** while it plays to see the same inversion along a meridian. [See the lab-frame result with component plots](docs/lab-frame.png).

- The default **Rotating** view shows imported XYZ values as supplied. **Lab** assumes that every layer starts with rotating-frame data. Leave already laboratory-frame measurements in their original view to avoid a second transformation.
- Each point uses $\mathbf M_\mathrm{lab}(t)=R_z(-\omega_0 t)\mathbf M_\mathrm{rot}(t)$. The frames coincide at source time zero. Positive frequencies turn +X toward −Y. Source timestamps are in seconds. Shifting a layer on the timeline moves its entire path without changing its phase.
- Linear XYZ interpolation and spin evolution happen before the change of frame. **Hold samples** keeps the last measured vector at its acquisition phase. Point markers retain their original sample times.
- The same frequency applies to the entire ensemble. The solver includes member offsets once, in the rotating frame. Vectors, the weighted mean, the end marker, angles, component plots and final response follow the selected frame.

Lab curves keep the original timestamps. Imported continuous curves use at least 64 intervals per turn. Dense simulation plots can reduce that target to eight to fit 250,000 points per curve. This display limit is independent of integration accuracy. For simulations with more than 256 turns or a dense integration grid, the sphere automatically displays turns near the playhead. The endpoint still shows the full evolution. Full time plots and imported curves must fit the point budget. If they exceed it, hide the plots and set imported trails to **Off**, or reduce the frequency or physical interval. Increasing playback **Duration** makes the motion easier to follow without changing the number of physical turns.

## Simulate a control sequence

Bloch Studio opens in the trajectory viewer. Choose **Simulate** in the top bar to open the three waveform rows. A single X pulse replaces the built-in demo. If you have imported measurements, the simulation is added as a separate layer. **Visualize** returns to the ordinary figure controls and keeps the result. Select the simulated layer and choose **Edit controls** to resume editing. Duplicate a simulated layer in Visualize for independent styles and absolute-time overlays. For a quick comparison while editing, click **Pin waveform**.

![A spin echo with a spread of resonance offsets and a common control pulse](docs/echo.png)

New simulations from the startup example use a resonant circular drive with $\omega_0/(2\pi)$ set to **10 MHz**. A recovered draft or saved project keeps its own frequency. A complete preset resets the simulation settings and sets 10 MHz in a single-layer figure. Overlays keep the figure's existing frequency.

### Compare linear polarization with the rotating-wave approximation

1. Choose **Simulate → Presets → Raised cosine**. Open **Drive settings** and select **Linearly polarized**.
2. Enter `1 MHz` for $\omega_0/(2\pi)$. Leave **Carrier follows the Larmor frequency** on, check **Show dashed RWA trajectory** and click **Apply**.
3. Choose **Plots → XYZ · Combined** and **RWA · Angular deviation**. Scrub near 0.91 µs. For this example, the solid trajectory is about 19.6° from the dashed prediction. **Analysis** gives the instantaneous angle in degrees.
4. Return to `10 MHz` with the same waveform to see how the discrepancy changes. Try different phases or uncheck the carrier lock and enter a separate drive frequency. **Lab** and **Rotating** show the same evolution in different coordinates.

![Linear drive and dashed RWA prediction with synchronized magnetization and angular deviation](docs/linear-drive.png)

The overlay and the plot are independent. Both compare the primary spin, the selected probe (+Z for **All**) or the weighted ensemble mean with its RWA prediction at the same time. The angle is undefined if either vector vanishes. The plot scales to the observed error. A separate pinned pulse remains available for comparisons.

### Try a spin echo

1. Choose **Simulate → Presets → Spin echo · Finite** and press **Space**. All 41 spins start at +X. Their additional Z offsets run from −8000 to +8000 rad/s. A 50 µs X pulse centered at 0.5 ms gives a π rotation on resonance. Off-resonance spins rotate about tilted axes. The final mean magnitude is about 0.99238.
2. Switch **Vectors and mean** to **Tips and mean** to see the distribution more clearly. The thicker vector and the readout show the weighted mean. The open ring marks the predicted end. Choose **Analysis** for a synchronized component graph while drawing.
3. Choose **Plots → X control** and **X component** to compare the applied pulse and the mean magnetization. Click **Edit waveforms** to go back. **Final response** plots the magnetization at the end of the sequence.
4. Select **Spin echo · Ideal**. The same spins refocus exactly to +X at 1 ms. The gold πₓ mark indicates an instantaneous rotation around rotating X at the midpoint. The pulse acts independently of RF gain and offset. Both examples end at the echo center.

The ideal operation is separate from the drawn fields. Toggle it under **Drive settings**. Its midpoint tracks the sequence length. Applying a new shape replaces the operation. Drawing on the existing waveform adds controls alongside it.

### Try a shaped inversion

1. From the startup example choose **Simulate → Presets → Raised cosine**. Choose **Lab** on the left and press **Space**. In a single-layer figure the example sets $\omega_0/(2\pi)$ to 10 MHz. With other layers present the existing figure frequency is preserved.
2. Choose **Analysis** to see the applied field, magnetization, measurement probabilities and propagator while keeping the waveforms on screen. **Edit fields** returns to the input controls.
3. Click **Pin waveform**, change the X pulse and compare the dashed reference. **Field vector** and **Rotation axis** respond to the field in the displayed frame. The field arrow is scaled to the run's peak field bound.
4. Press **F** to present the sphere with a synchronized waveform inset. Use **Esc** to return.

![Raised cosine in the lab frame with a synchronized magnetization graph](docs/pulse-analysis.png)

**10 kHz inversion** uses a 50 µs rectangular pulse. At 10 MHz the frame makes 500 turns. Enter `60 kHz` to see three full turns instead. **Shapes** applies a rectangular or raised-cosine π pulse, Gaussian, sinc, rotating transverse, chirped or composite XYX waveform at the current physical duration and sample count. It sets a uniform grid and **Hold field**. Changing length later stretches the samples. Reapply the shape to recalculate its amplitudes.

### Draw and edit

Drag across any row using **Draw**. **Line** joins the start and end of the stroke. **Pulse** assigns the starting height to the chosen interval, excluding the right boundary. Choose **Hold field** for rectangular edges. **Point** moves one sample vertically and **Erase** sets samples to zero. **Snap** rounds amplitudes to a selected interval and draws horizontal guides during a stroke. Click the step to choose a preset or a custom interval such as `0.2` or `250 Hz`. Each unit mode remembers its own step during the session.

- Right-drag to scrub, or choose **Scrub**. While paused, drawing previews the state under the pointer. During playback the sphere keeps advancing. Press **Esc** to cancel a stroke. Large ensembles preview 29 representative spins and retain the selected spin. Releasing recalculates the complete ensemble. A stroke adds one undo entry.
- Click a row label to focus it. Use **← / →** or **Home / End** to select samples, **↑ / ↓** to adjust the value, and **Delete** to zero it. **Sample editor** accepts exact X, Y and Z values at a sample index and offers scale, time reversal, inversion, smoothing and clearing for one or all rows. Smoothing uses weights ¼, ½, ¼.
- **Length** sets physical duration. **Samples** resamples on a uniform grid. With **Hold field**, the average over each new interval preserves the area of each component. Noncommuting rotations can still change the final state. **Linear field** samples the ramps at the new timestamps. Check narrow features after resampling.
- **Duration** by the play button sets the viewing time in seconds. You can play a 1 ms sequence over five seconds. **Replay** recalls the last completed pass. **Back to draft** returns to the edited pulse.
- **More settings** contains control units, interpolation, Hamiltonian sign, detuning, drawing range, channel switches, initial XYZ values, prediction and ensemble styling. **Show** controls row visibility. **Drive** temporarily excludes a channel from the Hamiltonian. Static detuning remains active. The drawing range expands to fit larger edits or pins.
- The solid path follows the playhead. A pale continuation and open ring show the predicted motion and endpoint. Turn off **Show predicted path** to hide the prediction. **Final marker** can keep the ring visible independently.

### Initial spin, probes and analysis

Choose a starting direction, type θ and φ in degrees or use **Pick on sphere** and click the visible hemisphere. Orbit first to expose the far side. Picking and angular edits preserve nonzero magnitude. Cartesian entries accept mixed and zero magnetization.

**Probes** evolves +Z, +X and +Y through the same pulse. Select a probe to isolate it. **All** shows three vectors with the +Z readout. **Analysis** shows a scrub-enabled plot of all three components, the applied field and z measurement probabilities for physical Bloch vectors. For individual spins it also shows the signed propagator $U(t)$ and, for pure inputs, complex amplitudes. Ensemble means have no single spinor.

**Pin waveform** keeps a dashed reference on the sphere and waveform rows. The pulses share fractional progress through their respective durations. Each pulse uses its own physical time for evolution and lab phase. For individual spins, gate match is $|\mathrm{Tr}(U_\mathrm{pin}^\dagger U)|/2$ and pure state match is $|\langle\psi_\mathrm{pin}|\psi\rangle|^2$ at the end of the pulses. **Unpin** drops the reference.

**Library** saves, loads, updates or duplicates named pulses. Entries are single-layer `.bloch` files, including controls, ensemble, reference and frame. Loading replaces the selected simulation and applies the saved frame. From the startup viewer **Simulate** reopens the last automatic draft. Named pulses and `Draft.bloch` are stored locally in `BlochStudio-data`. If the executable folder is read-only, use **Save** in a writable folder. Save the whole project to include imported datasets, camera animation and panel settings.

### Fields and conventions

New sequences use $H/\hbar=-\mathbf b(t)\cdot\boldsymbol\sigma/2$ and $d\mathbf M/dt=\mathbf M\times\mathbf b$. A positive X quarter turn sends +Z to +Y. The initial X, Y and Z entries set the magnetization without normalizing its length. Simulations saved in version 2 projects reopen with **H = +b · σ / 2 (legacy)** to preserve their original motion. You can change the sign under **More settings**. CSV files carry no sign setting.

**Drive settings** treats the calibrated transverse envelopes $x(t), y(t)$ as quadratures of the co-rotating field. For carrier phase $\psi(t)=\omega_c t+\varphi$ the lab-frame transverse components are

| Model | Lab X | Lab Y |
| --- | --- | --- |
| Circularly polarized | $x\cos\psi+y\sin\psi$ | $y\cos\psi-x\sin\psi$ |
| Linearly polarized | $2(x\cos\psi+y\sin\psi)$ | 0 |
| Linear · RWA only | $x\cos\psi+y\sin\psi$ | $y\cos\psi-x\sin\psi$ |

The linear X coil has twice the amplitude so its co-rotating part matches the circular drive. The full calculation retains the counter-rotating part, which oscillates at twice the Larmor frequency on resonance. **Linear · RWA only** uses the effective co-rotating field for both evolution and field display. The phase is in degrees at source time zero. A positive phase advances the circular field from +X toward −Y.

The solver works in coordinates rotating at the nominal Larmor frequency. Changing that frequency can change the physical evolution for a linear or independently tuned drive. It updates every affected simulation and pin. The carrier lock follows the nominal value. Static detuning and ensemble offsets independently shift spins along Z. The default Hamiltonian adds $+\omega_0$ to the lab Z field and the legacy convention adds $-\omega_0$.

- Choose **Normalized**, **Absolute · rad/s** or **Direct · Hz** under **More settings**. Switching units converts the fields while preserving the pulse. Frequency boxes accept values like `10 kHz`, `2*pi*1000` (rad/s) and `6283.185 rad/s`. A bare number uses the displayed unit. Times accept `50 us`, `50 µs` or `0.05 ms`.
- Normalized amplitudes multiply the channel calibrations. By default X, Y and Z are linked. Clear the Y or Z link to edit its multiplier independently. Changing a calibration rescales the corresponding programmed channels, including in direct units. The static offset Δω adds to Z after calibration.
- **Hold field** applies each row up to the next timestamp. **Linear field** uses linear ramps. The last row marks the end of the sequence. Constant fields use exact rotations. Unmodulated ramps use midpoint rotations over short subintervals. For a modulated transverse field the solver uses fourth-order commutator-free Magnus integration with two Gauss nodes. Automatic, High and Very high target at least 24, 48 and 96 internal steps per fastest active modulation cycle. The step size is also bounded by field strength and envelope changes. The solver grid is independent of drawing resolution, playback speed and export frame rate. The solver models coherent, independent spins without relaxation or coupling.

### Import and export controls

Use **Import** in the right-hand Simulation panel for controls. The left-hand Import remains for XYZ trajectories. For example, the following absolute field gives a positive X quarter turn from 0 to 250 µs with **Hold field** and zero detuning.

```csv
t,bx,by,bz
0,6283.185307179586,0,0
0.00025,0,0,0
0.001,0,0,0
```

Use `t,ux,uy,uz` for normalized inputs. The import dialog allows column mapping and time units. With no time column the samples span the current length. CSV times are in seconds on the layer's own clock.

**Save CSV → Control values** saves the programmed envelopes for editing and reimport. **Physical field**, **Magnetization XYZ** and **Final states** follow the current frame. The physical field includes calibration, carrier modulation and static offset. For an ideal midpoint pulse the controls and field CSVs include a leading comment identifying the instantaneous event. Studio recognizes it when importing controls. Other software must apply the event separately. Save a `.bloch` project to keep the full settings.

### Ensembles and response maps

Select **Ensemble**. Use the distribution button below it to change the setup. Sweep the RF gain, the additional Z offset, or both on a rectangular grid. A gain of 1 is the nominal RF amplitude. Gaussian weights put the endpoints at ±3 standard deviations. A custom CSV takes `gain,offset,weight` with optional header, offsets in rad/s and nonnegative weights with a positive sum. The weights affect the mean. Each individual marker shows one spin.

**Enter as** accepts endpoints or center and spread. Uniform spread is a half-width and Gaussian spread is one standard deviation. **RF + offset samples** pairs reproducible ranks across both distributions with the requested number of spins, using equal-weight quantiles for a truncated Gaussian. A full grid uses every combination. RF gain normally scales the transverse fields only. **Scale all three drives** includes the programmed Z drive while keeping static offsets independent.

**Inspect member** highlights one vector and its path alongside the weighted mean. **Fan and mean** combines every tip with representative spokes. In **Analysis**, hover over a response point or heatmap cell for the member number, gain, offset and final magnetization. The chart refreshes after each edit. [View the ensemble inspector](docs/ensemble-analysis.png).

**Final response** shows Mz, Mx, My or transverse magnitude against the swept parameter. A two-axis sweep gives a [response heatmap](docs/response.png). Save the result as SVG, PDF, PNG or CSV. Try an X inversion with a 15 × 15 grid over RF gain 0.4–1.6 and offsets from −5000 to +5000 rad/s.

A run supports up to 1024 members, up to 32 samples per grid axis, and up to 1.6 million cached member samples per evolution. Dense modulated runs store checkpoints and reconstruct intermediate states using the same rotations. While drawing, previews can use fewer members and a coarser integration grid. Release the mouse for the full calculation. Strong fields and long sequences can require more integration steps than control samples. The app reports oversize runs and keeps the previous figure.

## Live angles

In **Data**, select a visible trajectory. Under **Figure**, check **(θ, φ)** to show each angle in degrees on its matching arc. The numbers stay upright as you orbit. When an arc is too short to fit its number, the value sits just beside its midpoint. Select another trajectory to move the annotation to it.

- **θ** (amber) measures the angle from +Z, from 0° to 180°.
- **φ** (teal) measures the azimuth in the XY plane from +X toward +Y, from 0° up to 360°.

At either pole, φ is undefined. At zero magnitude, both angles are undefined. The sphere omits undefined angles. Orbiting, zooming and changing the display scale leave the measurements unchanged.

The overlay is off by default. Projects remember your choice. When enabled, both angles appear in still and animated exports. Each frame uses the vector at that timestamp, including any XYZ interpolation. [View the overlay in dark mode](docs/angles.png).

## Synchronized plots

New figures open with the plots hidden. Check individual entries in **Plots** to stack them in selection order, or use **Show X, Y and Z** for three component panels. Choose **XYZ · Combined** to overlay x, y and z in one panel. Drag anywhere on any plot to move the shared playhead. **Hide all plots** restores the slim time bar. Projects remember the selection. Older projects reopen with their previous single panel.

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

Portable projects are XML files with embedded data, style settings, camera keys and playback settings. Version 5 stores simulation drives, phase, accuracy, ideal pulse events and RWA overlay settings along with pinned references, probe and member selections and channels. Studio recomputes trajectories on open. It reads versions 1–4 and preserves their resonant circular drive convention. Viewer figures with a custom frame use at least version 3. Simple viewer projects keep version 1. Display names initially come from the filenames. Review names and embedded data before sharing. Original source paths are omitted.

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

By default every format exports the square sphere view. **Export → View** starts with the current frame. Choose **Rotating frame** or **Lab frame** and adjust $\omega_0/(2\pi)$ in Hz for that file without changing the editor. A frequency override recalculates affected simulations in the export copy. The dashed RWA overlay follows the layer setting. Movies with fewer than eight frames per Larmor turn or rapid drive cycle show a warning. Increase duration or frame rate to reduce apparent slow or reversed motion.

Select panels under **Plots**, then check **Include visible plots** in **Export** to add them with a shared time axis and playhead. For simulations, **Include all three controls** adds the nominal calibrated fields in the export frame in rad/s before member-specific gains and offsets. You can mix individual controls with magnetization rows in [one figure](docs/echo-plots.png).

Use **Waveforms → Below figure** or **Corner inset** to include the selected simulation’s visible programmed envelopes with the pin and cursor. This is independent of the physical field plots. Exporting in focus mode starts with the inset selected.

The cursor follows the animation in GIF, MP4 and PNG sequences. The requested width stays fixed and the height grows with each panel. The dialog shows the final dimensions. Editor controls, camera key diamonds and the editor legend stay out of the file.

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

**Interpolate XYZ between samples** is enabled by default for imported trajectories. Each output frame samples the original trajectory at its own time, linearly interpolating the components before projection and drawing. Point-only measurements stay discrete. Clear the checkbox to respect each layer’s sampling setting, including **Hold samples**. Simulations always use the spin evolution at the requested time, including any fractional rotation since the last integration step. Camera motion, plot cursors and trails use the same timestamp. Preview performance has no effect on the encoded frames.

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

The script uses the Windows Framework C# compiler and embeds the editor layout and icon. It writes the standalone app to `dist` and local test images and compiler output to `out`. Omit `-Test` for a build only. Use `-TestOnly` to run the checks while keeping the current executable open. After a test build, run `.\out\Checks.exe --windows` from the repository root in an interactive session to check theme menus, simulation dialogs, live drawing and the animation worker with synthetic data.

Run `.\out\Checks.exe --benchmark` after a test build to measure offscreen frame preparation for the example, an orbit, a dense trajectory and the three-panel layout. Use `.\out\Checks.exe --live` in a desktop session to measure update intervals in a real window. Neither test measures physical monitor output. Run `.\out\Checks.exe --video` to verify native MP4 encoding, frame counts, duration and cancellation.

### Prepare a portable release

Run `.\build.ps1 -Test -Release` to run the checks and prepare two release files. Upload only `artifacts/BlochStudio.exe` and `artifacts/BlochStudio.exe.sha256`. The executable includes the full license. Avoid archiving the working folder or `dist`, which may contain personal drafts and saved pulses.

## Current scope

This Windows build supports one sphere, CSV overlays, optional coherent spin simulation and ten trajectory plots including RWA angular deviation, plus three control fields. Multi-sphere layouts, spatial arrays, NPY/NPZ import, LaTeX typesetting and WebM output remain future work.

## License

Copyright (c) 2026 Bloch Studio contributors

Bloch Studio is available under the [MIT License](LICENSE). You may use, modify and redistribute it, including commercially. Keep the copyright and permission notices with copies or substantial portions of the software. Click **Bloch Studio** in the top left of the app to read the license offline.
