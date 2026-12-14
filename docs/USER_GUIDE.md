# User Guide

## First run

1. Download the latest release zip and extract it anywhere.
2. Run `TraceEngineer.exe`. No .NET installation is required.

## Loading a session

1. Click **Open .duckdb file**.
2. Select a file from `Le Mans Ultimate/UserData/Telemetry/`.
3. The session is parsed automatically: the lap list appears on the left, with
   the detected **track name and date** shown above it.

## Selecting laps (the comparison model)

- **Click a lap** in either list to add it to the comparison: the row gets a
  **colored bar** (cyan = lap 1, orange = lap 2).
- **Click a barred lap again** to remove it from the comparison.
- The comparison holds **at most 2 laps**: clicking a third lap shows a message
  and does nothing. Deselect one first.
- The colored bars are the only selection indicator: what you see barred is
  exactly what is being compared.
- **Clear selection** (above the session laps, visible when at least one lap is selected)
  deselects all the compared laps at once, also when a selected lap has scrolled out of view.

## The five tabs

The chart area is organized in five tabs, each focused on one subsystem or
analysis mode:

### Car tab (default)
Vehicle dynamics and powertrain channels, grouped in four sub-tabs (**Driver**, **Energy**,
**Chassis**, **Dynamics**): only the checkboxes of the selected group are shown. The number in
brackets in a sub-tab title is how many lanes are active in that group, so nothing stays on by
accident in a group you are not looking at. Option checkboxes (Axles, Smooth, Hide shift cuts)
appear only when a lane they apply to is selected.
- **Speed, Throttle, Brake** (on by default)
- **Steering, RPM** (optional)
- **Gear**: step lane with the selected gear (R = reverse, N = neutral)
- **TC**: traction control activity, drawn as a shaded band where it is intervening (one strip per lap when comparing), in a shorter lane
- **Hide shift cuts** (on by default): removes gear-shift throttle cuts and
  downshift blips for readability
- **SoC** (State of Charge) and **ERS power** (deploy/regen) for hybrid analysis
- **Regen rate**: hybrid energy recovery rate (unit as declared in the file)
- **Susp. travel** (mm): suspension travel per wheel
- **Ride height** (mm): per wheel by default, useful for aero platform and bottoming analysis
  - **Axles**: shows the front and rear axle averages (2 traces) instead of 4 wheels
  - **Rake**: separate lane with rear minus front ride height (positive = nose down)
  - **Smooth** (on by default): 0.25 s moving average on the ride height, rake and suspension travel lanes to tame
    kerb noise; display-only, CSV and saved laps stay raw
- **G-force** (Lat, Long, Vert): acceleration in g, one lane per component
- **Wheel speed** (km/h): one trace per wheel; compare it with the Speed lane to spot
  wheelspin and lock-ups
- **Fuel** (L) and **Virtual energy** (%): level along the lap

### Tyres tab
Automatically shows **four compound lanes**, one per wheel (FL, FR, RL, RR).
Each compound lane has two stacked panels:
- **Top panel — temperature (°C)**: carcass (thick white), inner (red),
  centre (yellow), outer (green), rim (dashed orange)
- **Bottom panel — pressure / wear**: pressure (cyan) and wear (dashed magenta)

This is the "one lane per tyre" view: everything about a single wheel lives
together, so you can correlate temperature, pressure and wear at a glance.
In comparison mode (2 laps) the top panel shows carcass for both laps
(cyan/orange) and the bottom panel shows pressure + wear for both laps.

### Brakes tab
- **Brake temp** per wheel (FL/FR/RL/RR, 4 overlapping lines)
- **Brake wear** per wheel (only when LMU logs dynamic wear)
- **Brake force** per wheel (only when the file contains the channel)

Tabs that have no data in the current session are automatically disabled
(greyed out).

### Circuit tab
The racing lines of the compared laps on a detailed map of the circuit: see [Circuit tab](#circuit-tab).

### Stint tab
Lap-by-lap analysis across the entire session, with one lane per metric
(Lap time, Tyre temp, Tyre pressure, Tyre wear, SoC, Brake temp, Speed, Fuel used,
Virtual energy used). Like the Car tab, the metric checkboxes are grouped in sub-tabs
(**Driver**: Lap time, Speed; **Energy**: SoC, Fuel used, Virtual energy used;
**Tyres**: temp, pressure, wear; **Brakes**: temp, wear); **Trim session** is global
and always visible next to them.
See the dedicated [Stint Analysis](#stint-analysis-stint-tab) section below
for full details on metrics, filters and use cases.

## Vertical cursor

A slider below the chart controls a vertical cursor line:
- Drag the slider to move the line across all lanes simultaneously
- The label at the top shows the exact position in **metres** and, for each
  selected lap, the **time** elapsed at that point
- Use this to align events (braking points, apexes, gear shifts) across all
  channels at once
- The cursor appears only when at least one lap is selected
- The cursor has a single position (in metres) shared by all tabs, including **Circuit**: it is
  kept when you switch tab

## Zoom on the X axis

Drag with the left mouse button across the chart to select a range of the lap
(a yellow band shows the selection); on release the chart zooms in so that the
selected section fills the whole width:
- The axis labels, all lanes, the delta and the corner bands are redrawn for the
  visible range only, so you see the real sampled detail of that section
- The part of the circuit contained in the zoom is **highlighted in yellow** on the
  track map
- You can zoom again inside a zoom. **Double-click** or **right-click** on the chart
  to go back to the full lap. A hint at the bottom right of the chart always explains
  how to zoom (and how to reset, with the visible range, while zoomed)
- When comparing two laps, the zoomed range becomes **one microsector**: the Δ Time and
  Speed lanes get a single uniform background in the colour of the faster lap, with the
  total time gained/lost (Δ Time lane) and the average speed difference (Speed lane)
  over the whole zoomed range
- The cursor keeps its position in metres when you enter or leave a zoom (it moves to
  the nearest edge if it falls outside the zoomed range)
- The cursor slider, the cursor label and the hover probe work on the zoomed range
- Zoom is available on the Car, Tyres and Brakes tabs (not on Stint) and is reset by
  *Clear selection* and when the track changes (it is kept when you move to the Circuit tab and back)

## Hover probe

Move the mouse over any trace to read the exact value at that point:
- A colored dot snaps to the nearest trace and an overlay shows
  **lap · wheel · channel**, the distance (m) and elapsed time (s) of the point, and the value with unit
- On compound lanes the probe identifies the specific series
  (e.g. `FL inner`, `RR pressure`)
- On the Δ Time lane the probe shows the signed gap (e.g. `+0.142 s`)
- Moving away from traces hides the probe

## Track Map

When a session with GPS data is loaded, a track map appears in the top-right corner of the window, in a box of fixed size (reserved even when empty, so the header never changes height between tabs; the circuit is scaled to fill it). The map is hidden on the Stint tab. It shows:

- **Track profile**: a polyline representing one complete lap, reconstructed from GPS coordinates
- **Start/Finish marker**: a white dot at the start of the lap
- **Lap position dots**: colored dots (one per compared lap) that move along the track in sync with the cursor slider
- **Zoom highlight**: when the chart is zoomed on a range, that part of the circuit is drawn in yellow

### How it works

The app automatically detects GPS tables in the DuckDB file. For Le Mans Ultimate, it reads `GPS Latitude` and `GPS Longitude` tables and applies a `cos(latitude)` correction to make X/Y proportional to metres.

The track profile is built from a typical complete lap of the session (out-laps and pit laps are excluded). Laps saved with this version contain their GPS position (used by the Circuit tab), but the map shown next to the chart is the stored one of the circuit; it is stored the first time a session on that track is loaded, in `%APPDATA%\TraceEngineer\TrackMaps` (one small file per circuit). When you select saved laps without loading a session, the app uses the stored map of their circuit and positions the dots by the distance travelled along the lap (the same quantity as the chart's X axis). A stored map is replaced only when a later session gives a longer lap (by more than 0.5%), when the stored one has defects (spikes or small loops) and the new one is clean, or when the stored one was built by an older method; if no map has been stored yet for a circuit, load one session on it once. Each time a session is loaded, the **track edges** of the circuit (distance to the left and right edge at each point of the outline) are reconstructed from the `Track Edge` and `Path Lateral` channels and merged into the same file; they are used by the Circuit tab.

### Use cases

- **Corner analysis**: drag the cursor to a specific corner and see where each lap is on the circuit
- **Sector comparison**: compare two laps and watch the dots diverge in sectors where one driver is faster
- **Zoomed section**: zoom on a corner or a straight and see which part of the circuit it is, highlighted in yellow

## Circuit tab

The **Circuit** tab compares the racing lines of the selected laps on a detailed map of the circuit. Select
two laps (one lap works too, without the comparison features), then click **Circuit**.

- **The track**: drawn as a ribbon with its real edges, reconstructed from the telemetry and stored per circuit
  (the more sessions you load on a circuit, the more complete the edges; load one session on a circuit at
  least once). Without edges only the lines are drawn, with a message.
- **Look**: the track is a white ribbon with a drop shadow on the dark background, with a chequered flag at the
  start/finish line and four red arrows beside the track, evenly spaced (the first just after the line), showing the direction of travel;
  when the zoom leaves them all out of view, one more arrow appears in the visible stretch. With **Delta time** the ribbon turns light grey
  and each microsector takes the colour of the lap that gains there.
- **Corners** (toggle *Corners*): orange badges T1, T2, ... numbered from the start/finish line, placed on the outer
  side of each corner. They are detected from the shape of the track (radius under 200 m, at least 28 degrees of
  turning; two corners in the same direction less than 20 m apart count as one), so they may differ from the
  official numbering and miss fast chicanes or almost straight bends.
- **Rebuild track**: if the outline of a circuit looks wrong (for example it was stored from a lap with a spin), select
  ONE clean, complete lap of the loaded session and press *Rebuild track*; the stored outline of the circuit is
  replaced. The app also replaces by itself a stored outline that has defects (spikes or small loops) with a clean
  one, and prefers laps without defects when it builds the outline.
- **Laps without GPS position**: laps saved with an earlier version have none; a message tells you to save them
  again from the session.
- **Zoom and pan**: mouse wheel to zoom at the pointer (you cannot zoom out beyond the full circuit), drag to
  pan, double-click to go back to the full view. When zoomed, the track returns to its real width; from far away
  it is drawn wider than reality so that it stays readable.
- **Cursor**: the slider below moves one dot per lap along the lines; click on a line to put the cursor there.
  When the map is zoomed, the slider covers only the visible stretch, so the same movement is a few metres.
  The cursor position is the same in all tabs: if you leave the Circuit tab and return, it is where you left it.
  The zoom follows too: the stretch of lap zoomed in a chart is the stretch shown on the map, and zooming the
  map and going back to a chart zooms the chart on the visible stretch.
- **Monitor** (the small display at the top right, see also *Dashboard look* in the README): in the Circuit tab its first page shows the selected laps and,
  below, the values at the cursor (distance, and for each lap speed, throttle, brake and time). With the page
  button (1/3 ▸) it shows the speed and the throttle/brake traces of the stretch of lap visible on the map, with
  the cursor. In the Stint tab it shows the number of laps, the pit stops, the tyre sets used (estimated from the
  jumps in tyre wear), the best lap and its average speed. When there is nothing to show it reads NO SIGNAL; while a file is
  loading it reads LOADING...
- **Hover**: pass over a line to read, for both laps at that distance, speed, gear, throttle, brake, time and the
  gap between the laps.
- **Colour laps by**: *Driving line* (blue = lap 1, orange = lap 2), *Speed*, *Throttle*, *Brake*. Driving line
  and Speed are exclusive; Throttle and Brake can be on together; with all four off only the track is drawn (with
  the Delta time tint, if on), with no lines, hover or flags. *Speed* colours the line from blue (slow) to red
  (fast), same scale for both laps, with a thin line in the lap colour along the centre to tell the laps apart.
  *Throttle* and *Brake* draw it like the driving line of racing games, green for throttle and red for brake (brake
  wins when both are pressed): a solid line at full pedal, nothing when the pedal is off, and in between a dashed
  line in proportion to the pressure (on each step of about one and a half line widths, the dash covers the fraction equal to
  the pressure), with dashes shaped as arrows pointing in the direction of travel (at full pedal the line is simply solid) and colour from pale to full; each dash has its own shadow. The pedal and Driving line lines are a bit thicker than the Speed line, with rounded ends and arrows.
  Both laps stay green and red: with two laps a thin stripe in the lap colour runs along the centre of the drawn
  parts only (nothing where the pedal is off), and small tags with the lap number (e.g. L42) in the lap colour are placed beside each line every few hundred pixels,
  lap 1 on the left and lap 2 on the right of the direction of travel, so more appear as you zoom in.
  The lines have no outline, a drop shadow, and are about as wide as a car at the scale of the drawn
  track (with a minimum width at full view); both laps have the same width, lap 1 drawn on top, so where the lines
  coincide only lap 1 is visible.
- **Delta time** (two laps): tints the track in each microsector with the colour of the lap that gains there,
  as in the Delta lane.
- **Flags** (two laps): the points of largest difference between the laps in the chosen channel, over the whole
  lap: speed difference (km/h), throttle difference (%), or, with Driving line, the distance between the two lines. The most important
  flags are shown first and the others appear as you zoom in, so they never pile up. With **Brake** on there is one flag per braking zone with *who brakes later and by how
  many metres*, the duration of the braking and the peak pressure of each lap.

## X axis

The X-axis is the distance in metres from the start/finish line. It aligns
braking points and corner exits across laps. The time elapsed is shown in the
cursor label and in the hover probe. Drag on the chart to zoom on a range (see
[Zoom on the X axis](#zoom-on-the-x-axis)).

## Comparing two laps

- Each lap is drawn in its own color on every lane (cyan = lap 1,
  orange = lap 2), MoTeC-style.
- Temperature channels show **°C scale** on the left side of the lane.
- The legend under the chart shows a line sample and the lap time for each lap
  (e.g. `L5 • 00:01:44.812`).
- With 2 laps, an extra **Δ Time** lane (magenta) appears at the top: positive =
  lap 2 slower at that point; the header shows the final gap.
- **Microsectors**: the lap is split into about 25 sectors. On the Δ Time and Speed lanes each
  sector is shaded in the colour of the faster lap (stronger colour = bigger difference) and labelled
  with its time delta (Δ Time lane) or average speed difference (Speed lane). When the chart is
  zoomed, the whole zoomed range becomes a single microsector (see
  [Zoom on the X axis](#zoom-on-the-x-axis)).

## Saving a reference lap

1. Click the session lap you want to save (it gets a colored bar). Keep only
   one session lap in the comparison for saving.
2. Click **Save selected lap**.
3. Confirm/edit track, car, class, date and notes, then click **Save**. The class is
   suggested for you, deduced from the data (a varying battery SoC means a Hypercar, LMH or
   LMDh by manufacturer; no hybrid but virtual energy means GT3); if the data is
   inconclusive, the class of an earlier saved lap of the same car is reused, otherwise "Other".
   The suggestion can be wrong for unusual cars, so check it before saving. Laps saved with
   an earlier version may carry the wrong class: edit `CarClass` in the JSON file to fix it.
4. The lap is stored as JSON in `%APPDATA%/TraceEngineer/SavedLaps/` and appears
   in the **Saved laps** list, filtered to the current track and sorted from fastest to slowest. All channels
   (including hybrid, tyre, brake and ride height data) are preserved in the saved file.
   Laps saved with an earlier version lack the channels added since (ride height,
   G-force, wheel speed, fuel, virtual energy, tyre rim/zone temperatures, suspension travel,
   brake force, regen, TC, gear, GPS position): save
   them again from the session to get these channels.

## Searching the saved laps

Click the **magnifier** next to the "Saved laps (library)" title to open a search box (it takes no space when
closed). Type to filter the list by car, track, date, lap time or lap number (e.g. `L8` or `1:34`); with
several words, all must match. **Esc**, or a second click on the magnifier, closes the box and clears the
filter. The magnifier turns yellow while a filter is active. Laps already in the comparison stay selected even if
the filter hides them.

## Deleting a saved lap

1. Click the saved lap(s) you want to delete (they get colored bars; max 2).
2. Click **Delete selected lap** and confirm. The JSON file is permanently
   removed.

## Stint Analysis (Stint tab)

The Stint tab provides a lap-by-lap view of the entire session, ideal for analyzing degradation, fuel consumption, and strategy.

### Available metrics

Enable one or more metrics with the checkboxes:

- **Lap time**: total time for each lap (white line)
- **Tyre temp**: average carcass temperature per lap, one line per wheel (FL=cyan, FR=yellow, RL=green, RR=red)
- **Tyre pressure**: average pressure per lap, one line per wheel
- **Tyre wear**: wear at end of lap, one line per wheel
- **SoC**: State of Charge at start and end of lap (purple=start, green=end)
- **Brake temp**: average brake temperature per lap, one line per wheel
- **Speed**: average and maximum speed per lap (yellow=avg, cyan=max)
- **Fuel used**: litres consumed in each lap (refuelling is ignored)
- **Virtual energy used**: percentage of virtual energy consumed in each lap (refills are ignored)

### Lane layout

Each metric gets its own horizontal lane with:
- Independent Y-axis scale (shown on the left)
- Title and unit label
- Alternating background colors for visual separation
- Legend at the bottom showing color coding

### Trim session

Enable "Trim session" to drop the first and the last lap of the session
(out-lap / in-lap / pit entry). It only applies when the session has more
than 3 laps. This leaves mostly "flying laps" for cleaner trend analysis.

### Hover probe

Move the mouse over any lane to see the exact value for that lap, including:
- Metric name and wheel position (e.g., "Tyre temp FL")
- Lap number
- Formatted value with unit (e.g., "96.4 °C" or "1:42.385")

### Use cases

**Tyre degradation**: enable "Tyre temp" and "Tyre wear" to see how temperatures and wear evolve over a stint. If temps rise while wear accelerates, the compound is overheating.

**Fuel effect on lap time**: enable "Lap time" and "Fuel used" (or "Tyre wear") to see if lap times improve as fuel burns off (lighter car) or worsen due to tyre degradation.

**Brake management**: enable "Brake temp" to monitor brake temperatures across a stint. If temps climb lap after lap, consider brake duct adjustments or lifting points.   

## Export Session (CSV)

Click "Export Session (CSV)" in the toolbar to export the entire session as a semicolon-separated CSV file, optimized for Excel in European locales.

### Column structure (70 columns total)

| Group | Columns |
|-------|---------|
| Identifiers | `Lap`, `Time_s` |
| Dynamics | `Speed_kmh`, `Throttle_pct`, `Brake_pct`, `Steering`, `RPM` |
| Hybrid | `SoC_pct`, `ERS_pct_s` |
| Tyre carcass | `TyreTempFL/FR/RL/RR` |
| Tyre zones | `TyreIn/Ct/Ot` + `FL/FR/RL/RR` (12 columns) |
| Tyre rim | `TyreRimFL/FR/RL/RR` |
| Tyre pressure | `TyrePressFL/FR/RL/RR` |
| Tyre wear | `TyreWearFL/FR/RL/RR` |
| Brake temp | `BrakeTempFL/FR/RL/RR` |
| Brake wear | `BrakeWearFL/FR/RL/RR` |
| Ride height | `RideHeightFL/FR/RL/RR_mm` |
| Rake | `Rake_mm` (rear minus front axle average) |
| G-force | `GLat_g`, `GLong_g`, `GVert_g` |
| Wheel speed | `WheelSpeedFL/FR/RL/RR_kmh` |
| Energy | `Fuel_L`, `VirtualEnergy_pct` |
| Suspension | `SuspFL/FR/RL/RR_mm` |
| Brake force | `BrakeForceFL/FR/RL/RR` (unit as in the file) |
| Hybrid / driver aids | `RegenRate`, `TC_active` (0/1), `Gear` (-1 = reverse, 0 = neutral) |

### Excel usage

1. Open Excel → Data → From Text/CSV
2. Select the exported file
3. Set delimiter to semicolon (`;`)
4. Excel will recognize the structure and create a table

You can then use pivot tables, charts, or conditional formatting to analyze trends.

## Typical workflows

### Find where a setup change helped
Save a reference lap with the old setup, load the new-setup session, click both
laps: the Δ Time lane shows exactly where the new
setup gains or loses. Use the cursor and the probe to pinpoint the exact corner
and the exact channel involved.

### Analyse a single corner (zoom)
Compare two laps and drag on the chart across one corner (braking zone, apex, exit).
The chart zooms on that section and the same stretch is highlighted in yellow on the track
map. The Δ Time lane then shows the total time gained or lost by lap 2 over exactly that
range, and the Speed lane the difference in average speed, both on a single uniform
background in the colour of the faster lap. Use the cursor to read the exact braking point
and apex speed. Double-click or right-click to go back to the full lap.

### Compare racing lines and braking points (the Circuit tab)
Select two laps and open **Circuit**. Turn on *Brake* (with or without *Throttle*) and **Flags**: each flag
at a braking zone tells who brakes later and by how many metres, and the duration and peak pressure of the braking.
Zoom on the corner, click on a line to place the cursor, and go back to the Car tab to read the same point in the
channels (the cursor is kept). With *Speed* the flags show where one lap is faster and by how much; with
*Driving line* they show where the two lines are farthest apart.

### Analyse a tyre (the Tyres tab)
Open the Tyres tab and read one compound lane top-to-bottom:
- **Carcass vs zones**: if inner runs much hotter than outer, camber is too
  negative; if centre is cooler than shoulders, pressure is too low.
- **Rim temp**: high rim temp with high carcass suggests brake heat transfer
  (check ducting), not just cornering load.
- **Pressure rise**: pressure climbing too much over the lap indicates cold
  pressure too high or excessive carcass heating.
- **Wear**: the dashed magenta line shows tread wear accumulating; correlate
  with temperature spikes to find abusive corners.

### Compare LMH vs LMDh
Save a lap from each class on the same track, click both to
see where each prototype is stronger. Use the Tyres tab to compare thermal
management and the Car tab (SoC/ERS) to compare deployment strategy.

### Energy management (Hypercar)
In the Car tab, open the **Energy** sub-tab and enable SoC, ERS power (and Regen rate): see where you deploy (positive ERS,
SoC dropping) and where you regen (negative ERS, SoC rising). Compare laps to
optimize deployment strategy and avoid running out of battery before the finish.

### Aero platform and rake
In the Car tab enable **Ride height** to see all four wheels, or add **Axles** to
reduce it to the front and rear averages. Enable **Rake** for a single line with
rear minus front ride height. Compare two laps to see where the
car runs lower (bottoming, kerbs) or where the platform pitches under braking and
acceleration. Leave **Smooth** on for readable traces, and switch it off to see
the raw signal.

### Traction and braking (wheel speed)
In the Car tab enable **Wheel speed** together with **Speed**: a driven wheel
running clearly above the ground speed is spinning, and a wheel well below it
under braking is locking. Add **G-force** (Long) to see how hard the car is
accelerating or braking at that point.