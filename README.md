# TraceEngineer

Desktop telemetry analysis tool for sim racing.

It reads DuckDB telemetry logs (as produced by Le Mans Ultimate and other
simulators), renders lap-by-lap channel traces in MoTeC-style lanes, lets you
build a personal library of reference laps, and compares laps across sessions
and cars — against distance, with automatic time-delta
computation.

> ⚠️ **Disclaimer:** this is an unofficial, community-made tool.
> It is not affiliated with, endorsed by, or supported by any game developer.
> Use at your own risk.

## Features

### Session analysis
- Opens DuckDB telemetry files directly (no export step needed)
- Automatic session parsing with lap list and lap times (`hh:mm:ss.fff`)
- Session header showing detected track name, date and car name

### Five-tab layout
- **Car**: channels grouped in four sub-tabs (Driver, Energy, Chassis, Dynamics), each with only its own checkboxes:
  speed, throttle, brake, steering, RPM, gear, traction control, SoC, ERS power, regen rate, fuel, virtual energy,
  suspension travel, ride height (per wheel or per axle), rake, G-force, wheel speed
- **Tyres**: four compound lanes (one per wheel), each with a temperature
  panel (carcass + inner/centre/outer zones + rim temp) and a pressure/wear panel
- **Brakes**: per-wheel brake temp, brake wear and brake force
- **Stint**: lap-by-lap analysis across the entire session (Lap time, Tyre temp, 
  Tyre pressure, Tyre wear, SoC, Brake temp, Speed, Fuel used,
  Virtual energy used), with the same sub-tab layout as Car (Driver, Energy, Tyres, Brakes)
- **Circuit**: the racing lines of the compared laps on a detailed map of the circuit (see below)
- Tabs with unavailable channels are automatically disabled

### Visualization
![Track map with moving dots](docs/gifs/car-tab.gif)
- MoTeC-style lane chart drawn with pure WPF — no charting dependencies,
  no native-renderer pitfalls
- **Distance X-axis**: the X-axis is always the distance travelled, which aligns
  braking points and corner exits across laps
- **Vertical cursor**: slider-driven reference line across all lanes with
  metres and lap-time readout for precise event alignment
- **Track map**: GPS-based track reconstruction in the top-right corner (fixed-size box, circuit scaled to fill it) with
  colored dots (one per compared lap) that move along the track in sync with
  the cursor. Automatic detection of GPS tables (lat/lon or multi-axis).
  Each circuit's map is stored in `%APPDATA%\TraceEngineer\TrackMaps`, so it is also
  shown when you analyse saved laps without loading a session
- **X-axis zoom**: drag on the chart to select a range and zoom into it; the
  selected section is highlighted in yellow on the track map (double-click or
  right-click to reset). The cursor keeps its position when entering or leaving
  a zoom, and a hint at the bottom right of the chart always explains how to use it
- **Hover probe**: move the mouse over any trace to read the exact value
  at that point, with a snapping dot and overlay showing lap/wheel/channel
- Peak-preserving downsampling (min/max bucketing): brake spikes and rev
  limiter cuts are never lost in the rendered trace

### Telemetry channels

Units are read from the file's channel registry (`channelsList`) when available and
otherwise deduced from the values (e.g. ride height in metres, G-force in m/s²); every
decision is written to the log (see [Diagnostics](#diagnostics)). Channels sampled at a
lower rate than the master clock are aligned to it with linear interpolation.

**Standard channels:**
- Speed (km/h)
- Throttle (%)
- Brake (%)
- Steering (raw)
- RPM
- Gear (step lane; R = reverse, N = neutral)
- Traction control activity (on/off, shown as shaded bands in a compact lane)

**Hybrid system (Hypercar only):**
- SoC (State of Charge, 0–100%)
- ERS power (derived from SoC slope: positive = deploy, negative = regen)
- Regen rate (hybrid energy recovery, unit as declared in the file)

**Per-wheel tyre channels:**
- Tyre temperature (carcass temp, °C) - FL/FR/RL/RR
- Tyre zones: inner / centre / outer (°C) - FL/FR/RL/RR
- Tyre rim temperature (°C) - FL/FR/RL/RR
- Tyre pressure - FL/FR/RL/RR (unit auto-detected: psi / bar / kPa)
- Tyre wear (tread wear) - FL/FR/RL/RR

**Per-wheel brake channels:**
- Brake temperature (disc/pad temp, °C) - FL/FR/RL/RR
- Brake wear (thickness, auto-detected when available) - FL/FR/RL/RR
- Brake force (unit as declared in the file, typically N) - FL/FR/RL/RR, shown when the channel exists

**Chassis channels:**
- Suspension travel (mm) - FL/FR/RL/RR
- Ride height (mm) - FL/FR/RL/RR, or front/rear axle averages with the **Axles** option
- Rake (rear minus front ride height, mm; positive = nose down) as a separate lane

**Dynamics channels:**
- G-force: lateral / longitudinal / vertical (g)
- Wheel speed (km/h) - FL/FR/RL/RR, to spot wheelspin and lock-ups against ground speed

**Energy channels:**
- Fuel level (L)
- Virtual energy (%)

**Display features:**
- Ride height / rake / suspension travel smoothing: 0.25 s moving average (**Smooth**, on by default), display-only
- Hide shift cuts filter (removes gear-shift throttle cuts and downshift blips)
- °C scale on temperature lanes
- Overlapping wheel traces with color blending (higher saturation = coincident lines)
- Wheel labels (FL/FR/RL/RR) at line start for easy identification

### Lap comparison
![Two Laps Comparison](docs/gifs/car-comparison.gif)
- Compare up to 2 laps: session vs session, session vs saved, saved vs saved
- **Automatic time-delta trace**: shows where lap 2 gains or
  loses time relative to lap 1, with final gap readout
- **Microsectors**: the lap is split into ~25 sectors; on the Δ Time and Speed lanes each
  one is shaded in the colour of the faster lap and labelled with its time delta and
  average speed difference. When you zoom, the whole zoomed range becomes a single
  microsector, so the total gain or loss over exactly that section is shown
- Track-name validation when mixing laps from different sources
- Click-to-toggle lap selection with colored bars; a third lap is rejected
  with clear feedback (no hidden selection state)

### Circuit tab (racing lines on the circuit)
- The circuit drawn in the style of a circuit map: a **white track ribbon with its real edges** (width reconstructed
  from the `Track Edge` / `Path Lateral` channels and merged over the sessions you load, stored per circuit) with a
  drop shadow, a chequered flag at the start/finish line, four red direction arrows beside the track and **corner badges (T1, T2, ...)**
  detected from the shape of the track
- The **racing lines** of the two selected laps on top of it, smoothed; wheel zoom, drag to pan, double-click to
  fit; click on a line to move the cursor, hover a line to read speed, gear, throttle, brake and the gap
- The lines have no outline and a continuous drop shadow, so they read on the white track and on the Delta tints;
  their width is about a car's width at the scale of the drawn track (with a minimum on screen at full view); both
  laps have the same width, lap 1 on top
- **Colour laps by** *Driving line* (each lap in its darker lap colour, blue and orange), *Speed*, *Throttle* or
  *Brake* (Throttle and Brake can be on together; all off shows only the track, e.g. to read the Delta time alone). Speed colours the line from blue (slow) to red (fast). Throttle
  and Brake draw it like the driving line of racing games, green for throttle and red for brake: **solid at full
  pedal, nothing when the pedal is off, dashed in proportion in between** (the dashes are arrows pointing in the
  direction of travel, colour from pale to full with the pressure); the pedal lines are thicker with rounded arrows; with two
  laps, a thin stripe in the lap colour runs inside the drawn parts and small tags with the lap number (e.g. L42) in the
  lap colour along each line tell them apart (more appear as you zoom in). With Speed,
  a thin line in the lap colour along the centre tells the laps apart
- **Delta time** tints the track by who gains in each microsector, as in the Delta lane
- **Flags** mark where the two laps differ most in the chosen channel, over the whole lap (the most important first,
  more as you zoom in); with Brake on, one flag per braking zone shows the braking point (metres earlier or
  later), duration and peak pressure
- **Rebuild track** rebuilds the stored outline of the circuit from the selected (clean, complete) lap
- The cursor position (in metres) and the zoom are shared with the other tabs: the stretch of lap zoomed in a chart
  is the stretch shown on the map, and the other way round

### Dashboard look
- The top area (buttons, tabs and options) has a diamond-plate texture; the buttons and tabs look like console keys
  (the active tab is backlit in amber) and the small track map is a **monitor** with a bezel
- The monitor shows the track map with the cursor dots on the chart tabs; in the Circuit tab it shows the selected laps
  with the values at the cursor and, with the page button, speed and throttle/brake traces; in the Stint tab it shows
  laps, pit stops, tyre sets and the best lap. It reads NO SIGNAL when there is nothing to show

### Reference lap library
- Save reference laps to a local JSON library with track / car / class / date
  metadata. The car class is suggested (deduced from the data: hybrid = Hypercar, no hybrid but
  virtual energy = GT3; if the data is inconclusive, reused from earlier laps of the same car)
  and can be changed in the save dialog
- Saved-laps list automatically filtered to the current track and sorted from fastest to slowest; with no session
  loaded, selecting a saved lap limits the list to the laps of the same track
- Collapsible search (magnifier next to the title): filter the saved laps by car, track, date, lap time or lap number
- Delete saved laps you no longer need
- Saved laps are stored in `%APPDATA%\TraceEngineer\SavedLaps` and are
  **automatically migrated** from the previous location on first launch

## Stint Analysis (Stint tab)
![Stint analysis with multiple metrics](docs/gifs/stint-tab.gif)
Lap-by-lap view of the entire session, ideal for analyzing degradation, fuel consumption and strategy.
- One lane per metric, with the checkboxes grouped in sub-tabs like in the Car tab:
  **Driver** (Lap time, Speed), **Energy** (SoC, Fuel used, Virtual energy used),
  **Tyres** (temp, pressure, wear), **Brakes** (temp, wear)
- Fuel and virtual energy are shown as consumption per lap (refuelling and refills are ignored)
- **Trim session** drops the first and last lap (out-lap / in-lap) when the session has more than 3 laps
- Hover over a point to read the exact value for that lap

## Export
- **Export Session (CSV)**: the entire session with 70 columns: lap and time, driver inputs
  (speed, throttle, brake, steering, RPM, gear, traction control), hybrid (SoC, ERS, regen rate),
  all per-wheel tyre and brake data (including brake force), suspension travel, ride height, rake,
  G-force, wheel speed, fuel and virtual energy. The full column list is in the
  [User guide](docs/USER_GUIDE.md)
- Semicolon-separated for Excel compatibility in European locales
- UTF-8 encoding with proper formatting (0.## for most values, 0.#### for time/steering)

## UI polish
- Channels and options are toggle buttons in three shades of yellow (tabs, sub-tabs, options), lit when active;
  channels are grouped in small sub-tabs with an active-lane counter; option buttons
  (Axles, Smooth, Hide shift cuts) appear only when they apply
- "Clear selection" link above the session laps to deselect the compared laps in one click
- Fixed-height header, so the layout never jumps between tabs
- Thin (6px) scrollbars that appear on hover over lap lists, invisible at rest for a cleaner UI
- Custom dark theme matching the app's palette

## Diagnostics
TraceEngineer writes a small log file to `%APPDATA%\TraceEngineer\TraceEngineer.log`
(rotated at 512 KB). It records which optional channels were found, the units that were
read from the file or deduced from the values, statistics of the track-geometry channels
(`Track Edge`, `Path Lateral`, `SurfaceTypes`, lines starting with `[TrackGeometry]`), and any read error. If a lane looks
wrong, attach this file when reporting an issue.

## Typical workflows

**Find where a setup change helped:** save a reference lap with the old setup,
load the new session, click both laps, and use the
vertical cursor + hover probe to pinpoint exactly where you gain or lose time.

**Analyse a tyre (Tyres tab):** read one compound lane top-to-bottom.
If inner runs much hotter than outer, camber is too negative; if centre is
cooler than shoulders, pressure is too low. High rim temp with high carcass
suggests brake heat transfer (check ducting), not just cornering load.
Pressure climbing too much over the lap indicates cold pressure too high or
excessive carcass heating. Correlate wear with temperature spikes to find
abusive corners.

**Compare LMH vs LMDh:** save a lap from each class on the same track, click
both to see where each prototype is stronger. Use the
Tyres tab to compare thermal management and the Car tab (SoC/ERS) to compare
deployment strategy.

**Energy management (Hypercar):** in the Car tab, open the **Energy** sub-tab and
enable SoC, ERS power and Regen rate to see where you deploy (positive ERS, SoC dropping)
and where you regen (negative ERS, SoC rising). Compare laps to optimize deployment strategy.

**Traction and braking:** in the Car tab enable **Wheel speed** next to **Speed** (Dynamics
sub-tab): a driven wheel faster than the ground speed is wheelspin, a wheel slower than it
under braking is a lock-up. Add **TC** (Driver sub-tab) to see where the traction control
steps in, shown as shaded bands, and **Brake force** in the Brakes tab to compare braking
effort per wheel.

**Check the car platform:** in the **Chassis** sub-tab combine **Ride height** (try **Axles**
for a cleaner front/rear view), **Rake** and **Susp. travel** to see how the car pitches under
braking and acceleration and where the floor gets close to the ground. Compare two laps to
see the effect of a setup change.

**Analyse a stint (Stint tab):** load a session, switch to Stint tab, enable "Tyre temp" and "Tyre pressure" to see how temperatures and pressures evolve lap-by-lap. Use "Trim session" to drop the first and last lap (out-lap / in-lap). Hover over any point to read exact values for that lap.

**Analyse a single corner (zoom):** compare two laps, then drag on the chart across the braking zone, apex and exit of one corner. The chart zooms on that section, the stretch is highlighted in yellow on the track map, and the Δ Time and Speed lanes show how much time and average speed one lap gains or loses over exactly that section. Double-click (or right-click) to go back to the full lap.

**Track position analysis:** the track map appears automatically when GPS data is available (or from the stored map of the circuit when you analyse saved laps without a session). Drag the cursor slider to see where each lap is on the circuit. Compare two laps to see if one driver brakes earlier or carries more speed through specific corners.

See the [docs folder](docs/) for the full documentation:
- [DuckDB schema](docs/LMU_DUCKDB_SCHEMA.md)
- [Analysis techniques](docs/ANALYSIS_TECHNIQUES.md)
- [User guide](docs/USER_GUIDE.md)

## Requirements

- Windows 10 / 11 (64-bit)
- .NET 10 SDK (to build) **or** just download the release zip (no .NET needed)
- A simulator that exports DuckDB telemetry (e.g. Le Mans Ultimate)

## Download (no build required)

Go to [Releases](https://github.com/MichaelArms/TraceEngineer/releases),
download the latest `TraceEngineer-vX.Y.Z-win-x64.zip`, extract it anywhere
and run `TraceEngineer.exe`. The build is self-contained: no .NET
installation required.

**Upgrading from LMU Telemetry:** on first launch, TraceEngineer
automatically moves your saved laps from
`%APPDATA%\LmuTelemetry\SavedLaps` to `%APPDATA%\TraceEngineer\SavedLaps`.
No action needed on your side.

## Build from source

```bash
git clone https://github.com/MichaelArms/TraceEngineer.git
cd TraceEngineer
dotnet build
dotnet run
```
