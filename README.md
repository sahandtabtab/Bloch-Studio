# Bloch Studio

Visualize XYZ trajectories, simulate spin dynamics and export Bloch-sphere figures and animations offline.

**[Download BlochStudio.exe](https://github.com/sahandtabtab/Bloch-Studio/releases/latest/download/BlochStudio.exe)** · [All releases](https://github.com/sahandtabtab/Bloch-Studio/releases)

Requires **Windows with .NET Framework 4.8 or newer**. Save the executable in a writable folder and double-click it. No installation is needed.

![Bloch Studio showing two trajectories on one sphere](docs/editor.png)

## Explore the sphere

- Press **Space** to play or pause the example. Drag the time bar or a plot to scrub.
- Drag the sphere to orbit, scroll to zoom and click **Home** above the figure to reset the view.
- Set **Duration** to the number of seconds for one playback. This leaves the data timestamps and pulse timing unchanged.
- Open **Plots** to show components, angles or comparisons. Under **Figure**, enable **(θ, φ)** to show angles in degrees on the sphere.
- To animate the camera, press **K** to record a view, move to another time, change the view and press **K** again.

## Import trajectories

Drop a CSV onto the editor or choose **Import** on the left. Check the column mapping. The first import replaces the example. Import another file to overlay a second trajectory.

```csv
time,x,y,z
0,0,0,1
0.25,0.6,0,0.8
0.8,0.8,0.6,0
1.5,0,0.5,0
```

Use one vector per row with strictly increasing times in seconds. For XYZ data without timestamps, choose **Use duration**. A single row makes a still figure.

Select a trajectory to adjust its appearance or time offset. **Linear XYZ** interpolates between samples. Choose **Hold samples** and **Points** to display discrete measurements.

## Simulate a pulse

1. Choose **Simulate** and select a preset such as **Spin echo · Finite**.
2. Set **Length** to the physical pulse duration. Draw on the X, Y and Z rows to change the fields. Right-drag to scrub.
3. Use **Probes** to follow three starting directions or **Ensemble** to vary RF gain and resonance offset. Open **Analysis** to inspect the response.
4. Choose **Pin waveform** before editing to compare your changes with the original pulse.

To load a waveform, use **Import** in the right-hand simulation panel. Use `t,bx,by,bz` for fields in rad/s or `t,ux,uy,uz` for normalized controls. Check the time and field units in the import dialog. **Save CSV** exports controls, fields or magnetization.

New simulations use $H/\hbar=-\mathbf b(t)\cdot\boldsymbol\sigma/2$. A positive X drive rotates +Z toward +Y. **Drive settings** lets you compare a linearly polarized drive with the rotating-wave approximation.

Under **Figure → Frame**, choose **Lab** and enter $\omega_0/(2\pi)$ in Hz to view lab-frame precession. **Rotating** displays imported coordinates as supplied. Leave it selected for data already in the lab frame to avoid applying the rotation twice.

## Save and export

- **Save** writes a portable `.bloch` project with embedded data, controls and figure settings. Automatic drafts and named pulses live in `BlochStudio-data` beside the executable. Copy that folder to bring your pulse library to another PC.
- **Export** creates SVG, PDF or PNG figures and GIF, MP4 or zipped PNG animations. Check **Include visible plots** to add the selected panels.
- For animations, set **Duration** and **Target fps**. Clear **Interpolate XYZ between samples** to preserve each imported trajectory’s sampling setting. MP4 requires the Windows Media Foundation H.264 encoder.

## License

[MIT License](LICENSE)

## Credits

Coding and documentation assistance by GPT-6.3 Astra.
