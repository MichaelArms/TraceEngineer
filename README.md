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

### Four-tab layout
- **Car**: channels grouped in four sub-tabs (Driver, Energy, Chassis, Dynamics), each with only its own checkboxes:
  speed, throttle, brake, steering, RPM, gear, traction control, SoC, ERS power, regen rate, fuel, virtual energy,
  suspension travel, ride height (per wheel or per axle), rake, G-force, wheel speed
- **Tyres**: four compound lanes (one per wheel), each with a temperature
  panel (carcass + inner/centre/outer zones + rim temp) and a pressure/wear panel
- **Brakes**: per-wheel brake temp, brake wear and brake force
- **Stint**: lap-by-lap analysis across the entire session (Lap time, Tyre temp, 
  Tyre pressure, Tyre wear, SoC, Brake temp, Speed, Fuel used,
  Virtual energy used), with the same sub-tab layout as Car (Driver, Energy, Tyres, Brakes)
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
  Fallback to session lap profile when comparing saved laps (no GPS available)
- **Hover probe**: move the mouse over any trace to read the exact value
  at that point, with a snapping dot and overlay showing lap/wheel/channel
- Peak-preserving downsampling (min/max bucketing): brake spikes and rev
  limiter cuts are never lost in the rendered trace

### Telemetry channels

**Standard channels:**
- Speed (km/h)
- Throttle (%)
- Brake (%)
- Steering (raw)
- RPM

**Hybrid system (Hypercar only):**
- SoC (State of Charge, 0–100%)
- ERS power (derived from SoC slope: positive = deploy, negative = regen)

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

**Driver channels:**
- Gear (step lane; R = reverse, N = neutral)
- Traction control activity (on/off, shown as shaded bands in a compact lane)

**Energy channels:**
- Regen rate (hybrid energy recovery, unit as declared in the file)
- Fuel level (L)
- Virtual energy (%)

**Display features:**
- Ride height / rake smoothing: 0.25 s moving average (**Smooth**, on by default), display-only
- Hide shift cuts filter (removes gear-shift throttle cuts and downshift blips)
- °C scale on temperature lanes
- Overlapping wheel traces with color blending (higher saturation = coincident lines)
- Wheel labels (FL/FR/RL/RR) at line start for easy identification

### Lap comparison
![Two Laps Comparison](docs/gifs/car-comparison.gif)
- Compare up to 2 laps: session vs session, session vs saved, saved vs saved
- **Automatic time-delta trace**: shows where lap 2 gains or
  loses time relative to lap 1, with final gap readout
- Track-name validation when mixing laps from different sources
- Click-to-toggle lap selection with colored bars; a third lap is rejected
  with clear feedback (no hidden selection state)

### Reference lap library
- Save reference laps to a local JSON library with track / car / class / date
  metadata
- Saved-laps list automatically filtered to the current track
- Delete saved laps you no longer need
- Saved laps are stored in `%APPDATA%\TraceEngineer\SavedLaps` and are
  **automatically migrated** from the previous location on first launch

## Stint Analysis (Stint tab)
![Stint analysis with multiple metrics](docs/gifs/stint-tab.gif)
The Stint tab provides a lap-by-lap view of the entire session, ideal for analyzing degradation, fuel consumption, and strategy.

### Export
![Entire Session Export](docs/gifs/export-session.gif)
- **Export Session (CSV)**: exports the entire session with 70 columns
- Correct column alignment (Lap, Time, Speed, Throttle, Brake, Steering, RPM, SoC, ERS, then all tyre/brake data grouped by metric)
- Semicolon-separated for Excel compatibility in European locales
- UTF-8 encoding with proper formatting (0.## for most values, 0.#### for time/steering)

### UI polish
- Thin (6px) scrollbars that appear on hover over lap lists, invisible at rest for a cleaner UI
- Custom dark theme matching the app's palette
- Stint metrics use checkbox selection instead of dropdown for faster toggling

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

**Energy management (Hypercar):** enable SoC and ERS power in the Car tab to
see where you deploy (positive ERS, SoC dropping) and where you regen
(negative ERS, SoC rising). Compare laps to optimize deployment strategy.

**Analyse a stint (Stint tab):** load a session, switch to Stint tab, enable "Tyre temp" and "Tyre pressure" to see how temperatures and pressures evolve lap-by-lap. Use "Exclude anomalous" to filter out out-laps and pit stops. Hover over any point to read exact values for that lap.

**Track position analysis:** enable the track map (appears automatically when GPS data is available). Drag the cursor slider to see where each lap is on the circuit. Compare two laps to see if one driver brakes earlier or carries more speed through specific corners.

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
