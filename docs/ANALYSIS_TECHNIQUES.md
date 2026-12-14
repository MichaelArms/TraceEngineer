# Analysis Techniques

How TraceEngineer processes the raw DuckDB data.

## 1. Multi-rate alignment

LMU samples each channel at its own rate. To plot channels together, the tool
aligns them onto the full-rate timeline:

- **Full-rate channels** (31719 samples) are aligned by row index against
  `GPS Time`.
- **Half-rate channels** (Throttle, Brake — 15860 samples) are expanded so each
  sample covers two consecutive master ticks.

## 2. Distance integration

Instead of using the low-rate `Lap Dist` table (~10 Hz), the tool integrates
`Ground Speed` (km/h, full rate, converted to m/s by dividing by 3.6) over time
with the trapezoidal rule:

dist[i] = dist[i-1] + 0.5 * (speed[i-1] + speed[i]) * dt


This yields a per-sample distance accurate to within a few centimetres, used as
the X-axis of every chart. It aligns braking points and corner
exits across laps even when drivers brake at different spots.

## 3. Peak-preserving downsampling

Rendering 30k+ points per channel is wasteful and slow. Naive decimation,
however, can drop narrow spikes (brake peaks, rev-limiter cuts). The tool uses
**min/max bucketing**:

- Traces of up to 15000 points are drawn in full; longer ones are split into 6000 buckets
  (when the chart is zoomed, only the visible samples are bucketed: see section 8).
- For each bucket, both the minimum and maximum samples are kept, in time order.

This preserves the envelope of the signal — including sharp peaks — while
reducing the point count by more than an order of magnitude.

## 4. Lap time delta

When two laps are compared, the tool computes the time delta
as a function of distance:

delta(d) = t_lap2(d) - t_lap1(d)


Both laps' time-vs-distance curves are linearly interpolated onto a common
distance axis (limited to the shorter lap's length).

- **Positive** values → lap 2 is slower at that point.
- **Negative** values → lap 2 is faster.
- The **final sample** gives the total lap-time gap.

The delta is drawn as a dedicated lane with a zero reference line.

**Microsectors.** For the background shading, the lap is split into about 25 sectors of equal
length. For each one the tool computes the time gained or lost (the change of `delta(d)`
across the sector) and the difference of the mean speed of the two laps. The sector is
shaded in the colour of the faster lap, with an opacity proportional to the time difference,
on the Δ Time and Speed lanes.

## 5. Ride height normalisation

`RideHeights` is a full-rate, four-wheel table (`value1..value4` = FL/FR/RL/RR).
Its unit is not documented, so the tool reads it from `channelsList`. If the unit
is missing or unknown, values whose maximum is below 1 are assumed to be metres
and converted to millimetres. Everything downstream (lane, saved laps, CSV) is
in mm. The unit that was used is written to the log file
(`%APPDATA%\TraceEngineer\TraceEngineer.log`).

## 6. Ride height smoothing and rake

Ride height is a noisy signal (kerbs, bumps), and min/max bucketing would draw
all that noise as a thick envelope. Suspension travel (also sampled at ~100 Hz) behaves
the same way. For the ride height, rake and suspension travel lanes the tool
applies a **centred moving average over a 0.25 s window**:

smooth[i] = mean(x[j]) for all j with |t[j] - t[i]| <= 0.125 s

The window is defined in time, not in samples, so it behaves the same on session
laps (~100 Hz) and on saved laps (fewer points). It is display-only: CSV export
and saved laps keep the raw data.

The two axle averages are `front = (FL + FR) / 2` and `rear = (RL + RR) / 2`.
**Rake** is `rear - front`: positive values mean the nose is lower than the
tail. Rake is computed from the already smoothed wheel values.

## 7. Normalisation of the other channels

The unit of several channels is not documented, so each one is read from
`channelsList` and converted. The unit that was used is written to the log file.

- **G-force** (`G Force Lat/Long/Vert`): converted to g. If the unit is missing,
  peaks above 8 are assumed to be m/s^2 and divided by 9.80665.
- **Wheel speed** (`Wheel Speed`): converted to km/h. If the unit is missing or
  unknown (for example rad/s), the tool calibrates it against `Ground Speed`: the
  median ratio between ground speed and the mean wheel speed, over the samples above
  50 km/h, gives the scale factor (snapped to 1 or 3.6 when very close).
- **Virtual energy**: values in 0..1 are treated as a fraction and shown as a
  percentage.
- **Fuel level**: used as litres (unit assumed).

In the Stint tab, **fuel used** and **virtual energy used** per lap are the sum of
the decreases of the signal during the lap. Increases (refuelling, refills) are
ignored, so a pit-stop lap is not reported as negative consumption.

## 8. X-axis zoom

The chart X axis is the distance in metres. Dragging on the chart selects a distance range
`[lo, hi]` and every lane is redrawn for that range only:

- Only the samples inside the range (plus one on each side, so the line reaches the edges)
  are drawn, and the min/max bucketing of section 3 is applied to those samples, so zooming
  shows real detail instead of a stretched version of the full-lap trace.
- With two laps, the zoomed range is treated as **one microsector**: the time delta is
  `delta(hi) - delta(lo)` (linear interpolation on the delta series), and the speed
  difference is the mean speed of lap 2 minus the mean speed of lap 1 over the samples
  with `lo <= distance <= hi`. The background of the Δ Time and Speed lanes is uniform and
  takes the colour of the lap that is faster over the range.
- The cursor is stored as a fraction of the visible range; when the range changes, the
  fraction is recomputed so that the cursor stays at the same distance in metres (clamped to
  the nearest edge if it falls outside the new range).

## 9. Track map positioning

The track outline is the GPS trace of a typical lap (see section 11), rotated so that it starts at the
start/finish line and projected on the map box. Its arc length is proportional to the
distance travelled. A lap dot (or the yellow zoom highlight) is therefore placed at the
fraction `(d - d_start) / (d_end - d_start)` of the outline length, where `d` is the
distance of the lap at the cursor (or at the ends of the zoomed range). Using the sample
index instead would be wrong: samples are taken at constant time, so in slow zones such as
braking the index advances faster than the distance and the dot would lag behind the cursor.

Each circuit's outline is stored in `%APPDATA%\TraceEngineer\TrackMaps` the first time a
session on that track is loaded, so it can also be shown for saved laps without loading a session.
Laps saved since the Circuit tab was added also carry their own GPS position.

## 10. Car class suggestion

The telemetry file does not contain the car class, so the save dialog suggests one:

1. If the state of charge varies during the lap the car is a hybrid and is
   labelled Hypercar (LMDh for Porsche, Cadillac, BMW, Alpine, Acura, Lamborghini and
   Genesis, LMH otherwise).
2. A car without hybrid but with a varying virtual energy is labelled GT3.
3. If neither applies, the class of an earlier saved lap of the same car is reused, otherwise "Other".

The data comes first because laps saved with versions before 0.8.1 mostly carry "Hypercar LMH"
by mistake, and reusing that would repeat the error.

The decision is written to the log file. The suggestion is only a starting point and can be
changed in the dialog.

## 11. Track edges

The edges of the circuit are reconstructed from the `Track Edge` and `Path Lateral` channels (10 Hz, same row count
as the GPS position). `Track Edge` is the distance from the centre path to the edge on the side where the car is,
with the sign of `Path Lateral` (positive = right of travel, calibrated on five circuits by correlating the offset of
the car from the stored outline with `Path Lateral`). The boundary seen by a sample is at `edge - lateral` from the
car along the normal to the path, i.e. at an offset `o + sign * (edge - lateral)` from the outline, where `o` is the
signed offset of the car from the outline.

Each sample is assigned to the nearest segment of the closed outline (samples farther than 20 m, with a step under
0.8 m, in the pits according to the `In Pits` event table, or with `|edge - lateral| > 30 m` are discarded). The
boundary offsets are accumulated per outline vertex, the median is taken (at least 3 samples) and the result is stored
in the circuit file (`Lefts`/`Rights` in metres along the left normal, plus the sample counts) and merged, weighted by
the counts, with the edges of later sessions (each session is merged once). The outline itself is the typical lap of
the session (the lap of median length among the laps of at least 90% of the longest, preferring laps whose outline has no defects), not the longest one, which
could include the pit lane.

When drawing, missing sides are filled with the local median width (window of +-25 vertices), widths below 5 m or above
22 m are discarded and interpolated circularly, and the offsets are lightly smoothed.

## 12. Circuit tab rendering

- **Frame**: GPS positions are converted to metres (degrees x 111195, with X already scaled by `cos(latitude)`) and
  drawn north up. The racing lines are smoothed with a 1-2-3-2-1 weighted average on the positions and drawn as a
  Catmull-Rom spline, subdivided according to the length of the segments on screen.
- **Track width**: from far away the real width (about 12 m) would be thinner than the lines, so the ribbon is
  widened around the outline to a minimum width on screen, proportional to the size of the window, and the edges are
  averaged over about 5 px to avoid jagged outlines; at high zoom the real width is used.
- **Outline sanitising**: before drawing, spikes (a direction reversal, dot product of consecutive segments below
  -0.2) and small self-intersection loops (under 80 m) are removed from the stored outline. The same defects are
  counted when an outline is stored: a defective stored outline is replaced by a clean one, and a clean one is never
  replaced by a defective one. *Rebuild track* replaces the stored outline from the selected lap.
- **Corners**: the curvature of the outline is computed along the lap; runs with a radius under 200 m are merged when
  they have the same sign and the gap is under 20 m, and kept if the total turning is at least 28 degrees. The apex
  is the point of maximum curvature, the corners are numbered from the start/finish line, and the badge sits on the
  outer side of the corner.
- **Metric colouring**: both laps are coloured by the same scale (speed from the minimum to the maximum of the two
  laps; throttle + brake as a signed value, braking has priority), with an outline in the colour of the lap.
- **Delta tint**: the same ~25 microsectors as the Delta lane, mapped to the outline by the fraction of the lap
  distance.
- **Cursor and slider**: the cursor is a distance in metres shared by all tabs; the slider covers the whole lap, or,
  when the map is zoomed, the stretch of lap 1 that is visible on screen (the longest one, or the one containing the
  cursor).
- **Zoom hand-over**: going from a chart to the map, the map is fitted to the stretch of lap 1 inside the zoomed
  X range (at least 80 m per side); going back, the X range of the chart becomes the stretch visible on the map. The
  zoom is reset by *Clear selection* and when the track changes.
- **Flags**: the two laps are compared every 5 m on the chosen channel (speed, or, for Driving line, the lateral
  gap: the distance from lap 1's position to the nearest point of lap 2's line, so a shift along the track does not count). Speed and throttle are also compared at the same point of the track:
  lap 2 is read at the point of its line nearest to lap 1, because the distance travelled of two laps can drift by
  several metres; local maxima over +-40 m above a threshold (4 km/h, 0.8 m) are kept, at least 30 m
  apart, and sorted by importance. They are then placed greedily on screen, skipping a flag that is closer than about
  95 px (scaled with the window) to one already placed, so more flags appear as you zoom in. With Brake on,
  braking zones (brake above 10 % of the maximum, at least 0.3 s, gaps under 0.2 s ignored) are paired by the nearest
  start within 120 m (the braking point of lap 2 is first moved onto the distance of lap 1 at the same point of the
  track); the flag reports the difference of the braking point, the durations and the peak pressures, and
  zones with less than 3 m and 15 % of difference are skipped.
- **Monitor pages**: speed and throttle/brake traces are drawn over the same stretch of lap visible on the map (about
  160 points per lap); the Stint summary counts pit stops from the `In Pits` event table (an exit preceded by an entry)
  and estimates the tyre sets from jumps of the mean tyre wear against the normal wear trend.
