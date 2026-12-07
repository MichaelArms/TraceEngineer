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

The track outline is the GPS trace of the longest lap, rotated so that it starts at the
start/finish line and projected on the map box. Its arc length is proportional to the
distance travelled. A lap dot (or the yellow zoom highlight) is therefore placed at the
fraction `(d - d_start) / (d_end - d_start)` of the outline length, where `d` is the
distance of the lap at the cursor (or at the ends of the zoomed range). Using the sample
index instead would be wrong: samples are taken at constant time, so in slow zones such as
braking the index advances faster than the distance and the dot would lag behind the cursor.

Each circuit's outline is stored in `%APPDATA%\TraceEngineer\TrackMaps` the first time a
session on that track is loaded, so it can also be shown for saved laps (which contain no
GPS data).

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
