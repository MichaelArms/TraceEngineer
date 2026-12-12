using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;   // ← Line, Rectangle, Polyline, Ellipse, Canvas, TextBlock
using System.Windows.Shapes;
using System.Windows.Media;       // ← Color, SolidColorBrush, Brush
using TraceEngineer.Models;
using TraceEngineer.Services;
namespace TraceEngineer;

public partial class MainWindow : Window
{
    
    private void DrawChart(List<ComparisonEntry> entries)
    {
        if (ChartCanvas is null) return;

        ChartCanvas.Children.Clear();
        _hoverLanes = new List<HoverLane>();
        _hoverCompound = new List<HoverCompound>();
        _hoverEntries = entries ?? new List<ComparisonEntry>();

        // Il tab Lines usa un canvas proprio sopra quello dei grafici
        bool linesTab = _activeTab == "lines";
        LinesCanvas.Visibility = linesTab ? Visibility.Visible : Visibility.Collapsed;
        ChartCanvas.Visibility = linesTab ? Visibility.Hidden : Visibility.Visible;
        if (linesTab)
        {
            HideHover();
            DrawLines();
            RenderMonitor();
            return;
        }
        if (_activeTab == "stint")
        {
            CursorSlider.Visibility = Visibility.Collapsed;
            RenderMonitor();
            DrawStintChart();
            return;
        }    

        double W = ChartCanvas.ActualWidth;
        double H = ChartCanvas.ActualHeight;
        if (W < 80 || H < 80) return;

        if (entries == null || entries.Count == 0)
        {
            Center(W, H, "Select laps from the session or from the saved library", 14, "#FFFFFF");
            return;
        }

        // Stile MoTeC: in confronto (2 giri) un colore unico per giro su tutte le corsie.
        // Coppia colorblind-safe ad alto contrasto su sfondo scuro.
        bool compareMode = entries.Count == 2;
        

        var lanes = new List<Lane>();
        var compoundWheels = new List<int>();

        if (_activeTab == "car")
        {
            if (ChkSpeed.IsChecked == true)
                lanes.Add(new Lane("Speed", "km/h", p => p.Speed, Color.FromRgb(255, 255, 255)));
            if (ChkThrottle.IsChecked == true)
                lanes.Add(new Lane("Throttle", "%", p => p.Throttle * 100.0, Color.FromRgb(0, 214, 255)));
            if (ChkBrake.IsChecked == true)
                lanes.Add(new Lane("Brake", "%", p => p.Brake * 100.0, Color.FromRgb(255, 82, 82)));
            if (ChkSteering.IsChecked == true)
                lanes.Add(new Lane("Steering", "raw", p => p.Steering, Color.FromRgb(150, 255, 130)));
            if (ChkRpm.IsChecked == true)
                lanes.Add(new Lane("Engine RPM", "rpm", p => p.RPM, Color.FromRgb(255, 205, 60)));
            // Marcia (valori interi: -1 retro, 0 folle) e controllo di trazione (0/1)
            if (ChkGear.IsChecked == true)
                lanes.Add(new Lane("Gear", "gear", p => p.Gear, Color.FromRgb(255, 241, 118)));
            if (ChkTc.IsChecked == true)
                lanes.Add(new Lane("Traction control", "", p => p.Tc, Color.FromRgb(240, 98, 146)) { IsState = true });
            if (ChkSoC.IsChecked == true)
                lanes.Add(new Lane("SoC", "%", p => p.SoC, Color.FromRgb(186, 104, 255)));
            if (ChkErs.IsChecked == true)
                lanes.Add(new Lane("ERS power", "%/s", p => p.ErsPower, Color.FromRgb(0, 230, 118)));
            if (ChkRegen.IsChecked == true)
                lanes.Add(new Lane("Regen rate", _reader.ChannelUnits.GetValueOrDefault("Regen", ""),
                    p => p.Regen, Color.FromRgb(105, 240, 174)));
            // Corsa delle sospensioni (4 ruote, mm)
            if (ChkSusp.IsChecked == true)
                lanes.Add(WheelLane("Susp. travel", "mm",
                    p => p.SuspFL, p => p.SuspFR, p => p.SuspRL, p => p.SuspRR));
            if (ChkRideHeight.IsChecked == true)
            {
                if (ChkRhAxles.IsChecked == true)
                    lanes.Add(AxleLane("Ride height", "mm",
                        p => (p.RideHeightFL + p.RideHeightFR) / 2.0,
                        p => (p.RideHeightRL + p.RideHeightRR) / 2.0));
                else
                    lanes.Add(WheelLane("Ride height", "mm",
                        p => p.RideHeightFL, p => p.RideHeightFR, p => p.RideHeightRL, p => p.RideHeightRR));
            }
            // Rake = altezza posteriore - anteriore (positivo = muso piu' basso)
            if (ChkRake.IsChecked == true)
                lanes.Add(new Lane("Rake (rear - front)", "mm",
                    p => (p.RideHeightRL + p.RideHeightRR) / 2.0 - (p.RideHeightFL + p.RideHeightFR) / 2.0,
                    Color.FromRgb(255, 121, 198)));

            // Accelerazioni (g)
            if (ChkGLat.IsChecked == true)
                lanes.Add(new Lane("G lateral", "g", p => p.GLat, Color.FromRgb(79, 195, 247)));
            if (ChkGLong.IsChecked == true)
                lanes.Add(new Lane("G longitudinal", "g", p => p.GLong, Color.FromRgb(255, 138, 101)));
            if (ChkGVert.IsChecked == true)
                lanes.Add(new Lane("G vertical", "g", p => p.GVert, Color.FromRgb(176, 190, 197)));

            // Velocità delle quattro ruote (km/h)
            if (ChkWheelSpeed.IsChecked == true)
                lanes.Add(WheelLane("Wheel speed", "km/h",
                    p => p.WheelSpeedFL, p => p.WheelSpeedFR, p => p.WheelSpeedRL, p => p.WheelSpeedRR));

            // Carburante e energia virtuale
            if (ChkFuel.IsChecked == true)
                lanes.Add(new Lane("Fuel", "L", p => p.Fuel, Color.FromRgb(239, 108, 0)));
            if (ChkVE.IsChecked == true)
                lanes.Add(new Lane("Virtual energy", "%", p => p.VirtualEnergy, Color.FromRgb(38, 198, 218)));
        }
        else if (_activeTab == "tyres")
        {
            compoundWheels = new List<int> { 0, 1, 2, 3 };
        }
        else // brakes
        {
            lanes.Add(WheelLane("Brake temp", "°C",
                p => p.BrakeTempFL, p => p.BrakeTempFR, p => p.BrakeTempRL, p => p.BrakeTempRR));
            lanes.Add(WheelLane("Brake wear", "mm",
                p => p.BrakeWearFL, p => p.BrakeWearFR, p => p.BrakeWearRL, p => p.BrakeWearRR));
            // Forza frenante: solo se il canale esiste (sessione corrente o giri salvati con dati)
            bool hasBrakeForce = _reader.AvailableChannels.Contains("BrakeForce")
                || entries.Any(en => en.Points.Any(p => p.BrakeForceFL != 0 || p.BrakeForceFR != 0));
            if (hasBrakeForce)
                lanes.Add(WheelLane("Brake force", _reader.ChannelUnits.GetValueOrDefault("BrakeForce", "N"),
                    p => p.BrakeForceFL, p => p.BrakeForceFR, p => p.BrakeForceRL, p => p.BrakeForceRR));
        }


        if (lanes.Count == 0 && compoundWheels.Count == 0)
        {
            Center(W, H, "Select at least one channel", 14, "#FFFFFF");
            return;
        }

        // Delta: solo con esattamente 2 giri (l'asse X è sempre la distanza)
        var deltaData = new List<(double X, double Y)>();
        bool showDelta = entries.Count == 2;
        if (showDelta)
        {
            deltaData = ComputeDelta(entries[0].Points, entries[1].Points);
            if (deltaData.Count < 2) showDelta = false;
        }

        // ---- CALCOLO MICROSETTORI (per sfondo dinamico) ----
        var microsectors = new List<(double StartDist, double EndDist, double Delta, double SpeedDiff)>();
        if (showDelta && entries.Count == 2 && deltaData.Count > 2)
        {
            // Dividi in ~25 microsettori
            double sectorLength = deltaData[^1].X / 25.0;
            double currentStart = 0;
            double deltaAtStart = deltaData[0].Y;
            
            for (int di = 0; di < deltaData.Count; di++)
            {
                var (dist, delta) = deltaData[di];
                if (dist - currentStart >= sectorLength && di < deltaData.Count - 1)
                {
                    double deltaAtEnd = delta;
                    double sectorDelta = deltaAtEnd - deltaAtStart;
                    
                    // Calcola velocità media nei due giri in questo settore
                    double refSpeedSum = 0, cmpSpeedSum = 0;
                    int refCount = 0, cmpCount = 0;
                    foreach (var p in entries[0].Points)
                    {
                        if (p.Distance >= currentStart && p.Distance < dist)
                        {
                            refSpeedSum += p.Speed;
                            refCount++;
                        }
                    }
                    foreach (var p in entries[1].Points)
                    {
                        if (p.Distance >= currentStart && p.Distance < dist)
                        {
                            cmpSpeedSum += p.Speed;
                            cmpCount++;
                        }
                    }
                    double speedDiff = 0;
                    if (refCount > 0 && cmpCount > 0)
                    {
                        speedDiff = (cmpSpeedSum / cmpCount) - (refSpeedSum / refCount);
                    }
                    
                    microsectors.Add((currentStart, dist, sectorDelta, speedDiff));
                    currentStart = dist;
                    deltaAtStart = delta;
                }
            }
            // Ultimo settore
            if (currentStart < deltaData[^1].X)
            {
                double sectorDelta = deltaData[^1].Y - deltaAtStart;
                microsectors.Add((currentStart, deltaData[^1].X, sectorDelta, 0));
            }
        }


        double plotW = W - LeftPad - RightPad;
        double plotH = H - TopPad - BottomPad;
        if (plotW < 30 || plotH < 30) return;

        // Altezze delle corsie: quelle on/off (stato) pesano meno delle altre
        var slotW = new List<double>();
        if (showDelta) slotW.Add(1.0);
        foreach (var slLane in lanes) slotW.Add(slLane.IsState ? 0.45 : 1.0);
        for (int sj = 0; sj < 2 * compoundWheels.Count; sj++) slotW.Add(1.0);
        int totalLanes = slotW.Count;
        double laneH = plotH / slotW.Sum();          // altezza di una corsia "normale"
        var slotTop = new double[totalLanes];
        var slotH = new double[totalLanes];
        double slotAcc = TopPad;
        for (int si = 0; si < totalLanes; si++)
        {
            slotTop[si] = slotAcc;
            slotH[si] = laneH * slotW[si];
            slotAcc += slotH[si];
        }
        int laneOffset = showDelta ? 1 : 0;   // il delta occupa la corsia 0

        // Asse X comune: sempre la distanza percorsa (m)
        Func<TelemetryPoint, double> selX = p => p.Distance;
        _hoverSelX = selX;
        _hoverCompare = compareMode;
        double xMax = 0;
        foreach (var e in entries)
        {
            if (e.Points.Count == 0) continue;
            double last = selX(e.Points[^1]);
            if (last > xMax) xMax = last;
        }
        // Zoom: intervallo visibile scelto dall'utente (m). Se cambia la lunghezza dei giri
        // (altra sessione / altro circuito) lo zoom si azzera.
        if (Math.Abs(xMax - _xFull) > 0.05 * Math.Max(xMax, 1))
        {
            if (_viewHi > _viewLo) AppLog.Info($"[Zoom] chart zoom {_viewLo:F0}..{_viewHi:F0} m reset: lap length {xMax:F0} m vs previous {_xFull:F0} m");
            _viewLo = _viewHi = 0;
        }
        _xFull = xMax;
        double xLo = 0, xHi = xMax;
        if (_viewHi - _viewLo > 5 && _viewLo < xMax)
        {
            xLo = Math.Max(0, _viewLo);
            xHi = Math.Min(xMax, _viewHi);
        }
        double xSpan = Math.Max(1e-6, xHi - xLo);
        _xLo = xLo;

        // Con lo zoom (confronto di 2 giri) tutta l'area visibile diventa un unico microsettore:
        // delta tempo e differenza di velocità media sono riferiti all'intera area zoomata.
        bool zoomSector = showDelta && xSpan < xMax - 1 && deltaData.Count > 2;
        if (zoomSector)
        {
            double zsDelta = DeltaAtX(deltaData, xHi) - DeltaAtX(deltaData, xLo);
            double zsRef = 0, zsCmp = 0; int zsRefN = 0, zsCmpN = 0;
            foreach (var zp in entries[0].Points)
                if (zp.Distance >= xLo && zp.Distance <= xHi) { zsRef += zp.Speed; zsRefN++; }
            foreach (var zp in entries[1].Points)
                if (zp.Distance >= xLo && zp.Distance <= xHi) { zsCmp += zp.Speed; zsCmpN++; }
            double zsSpeed = (zsRefN > 0 && zsCmpN > 0) ? zsCmp / zsCmpN - zsRef / zsRefN : 0;
            microsectors.Clear();
            microsectors.Add((xLo, xHi, zsDelta, zsSpeed));
        }

        // ---- Sfondo corsie ----
        for (int i = 0; i < totalLanes; i++)
        {
            var bg = new Rectangle
            {
                Width = plotW,
                Height = Math.Max(1, slotH[i] - 3),
                Fill = new SolidColorBrush(i % 2 == 0 ? Color.FromRgb(37, 37, 40) : Color.FromRgb(31, 31, 34)),
                Stroke = new SolidColorBrush(Color.FromRgb(58, 58, 62)),
                StrokeThickness = 1
            };
            Canvas.SetLeft(bg, LeftPad);
            Canvas.SetTop(bg, slotTop[i]);
            ChartCanvas.Children.Add(bg);
        }

        // ---- Griglia asse X ----
        for (int s = 0; s <= 10; s++)
        {
            double x = LeftPad + plotW * s / 10.0;
            var grid = new Line
            {
                X1 = x, Y1 = TopPad, X2 = x, Y2 = TopPad + plotH,
                Stroke = new SolidColorBrush(Color.FromRgb(50, 50, 54)),
                StrokeThickness = 1
            };
            ChartCanvas.Children.Add(grid);

            double xVal = xLo + xSpan * s / 10.0;
            string lab = xSpan < 300 ? $"{xVal:F1} m" : $"{xVal:F0} m";
            var labEl = Label(lab, 10, "#FFFFFF");
            Canvas.SetLeft(labEl, x - 20);
            Canvas.SetTop(labEl, TopPad + plotH + 6);
            ChartCanvas.Children.Add(labEl);
        }

        // ---- CORSIA DELTA (in alto, se attiva) ----
        if (showDelta)
        {
            double dTop = TopPad;
            double traceTop = dTop + 4;
            double traceH = Math.Max(6, laneH - 11);

            double dMin = deltaData.Min(p => p.Y);
            double dMax = deltaData.Max(p => p.Y);
            dMin = Math.Min(dMin, 0);   // forza lo zero visibile
            dMax = Math.Max(dMax, 0);
            double dSpan = dMax - dMin;
            if (dSpan < 1e-9) { dMin -= 0.5; dSpan = 1.0; }
            _hoverLanes.Add(new HoverLane
            {
                IsDelta = true,
                Delta = deltaData,
                TraceTop = traceTop,
                TraceH = traceH,
                VMin = dMin,
                VSpan = dSpan
            });

            // linea dello zero
            double zeroY = traceTop + traceH - ((0 - dMin) / dSpan) * traceH;
            var zeroLine = new Line
            {
                X1 = LeftPad, Y1 = zeroY, X2 = LeftPad + plotW, Y2 = zeroY,
                Stroke = new SolidColorBrush(Color.FromRgb(110, 110, 116)),
                StrokeThickness = 1,
                StrokeDashArray = new DoubleCollection { 2, 3 }
            };
            ChartCanvas.Children.Add(zeroLine);

            // Sfondo dinamico per microsettori nella lane delta
            if (microsectors.Count > 0)
            {
                foreach (var (startDist, endDist, sectorDelta, speedDiff) in microsectors)
                {
                    double cx1 = Math.Max(LeftPad, LeftPad + ((startDist - xLo) / xSpan) * plotW);
                    double cx2 = Math.Min(LeftPad + plotW, LeftPad + ((endDist - xLo) / xSpan) * plotW);
                    double width = cx2 - cx1;
                    if (width <= 0) continue;   // fuori dalla finestra di zoom
                    
                    if (Math.Abs(sectorDelta) < 0.01) continue;
                    
                    Color baseColor = sectorDelta > 0 ? LapColors[0] : LapColors[1];
                    double maxDelta = 0.5;
                    // In zoom lo sfondo è uniforme, nel colore del giro migliore dell'area
                    double opacity = zoomSector ? 0.20 : Math.Min(0.20, Math.Abs(sectorDelta) / maxDelta);
                    
                    var rect = new Rectangle
                    {
                        Width = width,
                        Height = traceH,
                        Fill = new SolidColorBrush(Color.FromArgb((byte)(opacity * 255), baseColor.R, baseColor.G, baseColor.B))
                    };
                    Canvas.SetLeft(rect, cx1);
                    Canvas.SetTop(rect, traceTop);
                    ChartCanvas.Children.Add(rect);
                    
                    // Etichetta con il delta tempo del microsettore
                    if (zoomSector || Math.Abs(sectorDelta) >= 0.03)
                    {
                        string label = zoomSector
                            ? (sectorDelta > 0 ? $"+{sectorDelta:F3} s" : $"{sectorDelta:F3} s")
                            : (sectorDelta > 0 ? $"+{sectorDelta:F2}s" : $"{sectorDelta:F2}s");
                        var txt = Label(label, zoomSector ? 11 : 9, Color.FromArgb(240, 255, 255, 255));
                        txt.FontWeight = FontWeights.SemiBold;
                        double centerX = cx1 + width / 2;
                        Canvas.SetLeft(txt, centerX - 15);
                        Canvas.SetTop(txt, traceTop + 2); // in alto
                        ChartCanvas.Children.Add(txt);
                    }
                }
            }

            // traccia delta
            var poly = new Polyline
            {
                Points = BuildTraceXY(deltaData, xLo, xSpan, dMin, dSpan, plotW, traceH, 2000),
                Stroke = new SolidColorBrush(Color.FromRgb(255, 77, 210)),
                StrokeThickness = 1.1,
                RenderTransform = new TranslateTransform(LeftPad, traceTop)
            };
            ChartCanvas.Children.Add(poly);

            // etichetta corsia delta: interamente nel gutter sinistro, su più righe
            double finalGap = deltaData[^1].Y;
            string gapTxt = finalGap >= 0 ? $"+{finalGap:F3}s" : $"{finalGap:F3}s";

            // se la corsia è bassa, togliamo la riga "final gap" per non sbordare
            bool tallEnough = laneH >= 58;
            string deltaLabel = tallEnough
                ? $"Δ Time\nlap2 − lap1\nfinal gap\n{gapTxt}"
                : $"Δ Time\nlap2 − lap1\n{gapTxt}";

            var name = new TextBlock
            {
                Text = deltaLabel,
                FontSize = tallEnough ? 10 : 8.5,
                Foreground = new SolidColorBrush(Color.FromRgb(255, 77, 210)),
                FontWeight = FontWeights.SemiBold,
                Width = Math.Max(40, LeftPad - 10),
                TextWrapping = TextWrapping.Wrap
            };
            Canvas.SetLeft(name, 5);
            Canvas.SetTop(name, dTop + 3);
            ChartCanvas.Children.Add(name);
        }

        // ---- TRACCE DEI CANALI ----
        for (int i = 0; i < lanes.Count; i++)
        {
            var lane = lanes[i];
            double laneTop = slotTop[laneOffset + i];
            double traceTop = laneTop + 4;
            double traceH = Math.Max(6, slotH[laneOffset + i] - 11);

            // Scala condivisa su tutta la corsia
            double vMin = double.MaxValue, vMax = double.MinValue;
            if (lane.Wheel != null)
            {
                foreach (var e in entries)
                    foreach (var p in e.Points)
                        foreach (var ws in lane.Wheel)
                        {
                            double v = ws.Sel(p);
                            if (v < vMin) vMin = v;
                            if (v > vMax) vMax = v;
                        }
            }
            else
            {
                foreach (var e in entries)
                    foreach (var p in e.Points)
                    {
                        double v = lane.Sel(p);
                        if (v < vMin) vMin = v;
                        if (v > vMax) vMax = v;
                    }
            }
            double vSpan = vMax - vMin;
            if (vSpan < 1e-9) { vMin -= 0.5; vSpan = 1.0; }
            // Unità rilevata dall'ordine di grandezza dei valori loggati
            if (lane.Name == "Tyre pressure")
            {
                lane.Unit = vMax < 10 ? "bar" : (vMax < 100 ? "psi" : "kPa");
            }
            if (!lane.IsState)   // le corsie on/off non hanno tooltip: il valore si legge dalla fascia colorata
            _hoverLanes.Add(new HoverLane
            {
                Lane = lane,
                TraceTop = traceTop,
                TraceH = traceH,
                VMin = vMin,
                VSpan = vSpan
            });

            // Sfondo dinamico per microsettori (solo lane velocità in compare mode)
            if (lane.Name == "Speed" && compareMode && microsectors.Count > 0)
            {
                foreach (var (startDist, endDist, sectorDelta, speedDiff) in microsectors)
                {
                    // Coordinate canvas
                    double cx1 = Math.Max(LeftPad, LeftPad + ((startDist - xLo) / xSpan) * plotW);
                    double cx2 = Math.Min(LeftPad + plotW, LeftPad + ((endDist - xLo) / xSpan) * plotW);
                    double width = cx2 - cx1;
                    if (width <= 0) continue;   // fuori dalla finestra di zoom
                    
                    // Ignora settori con delta trascurabile
                    if (Math.Abs(sectorDelta) < 0.01) continue;
                    
                    // Colore: verde/ciano se si guadagna (delta negativo = giro2 più veloce), rosso/arancio se si perde
                    // Nota: deltaData è (tCmp - tRef), quindi positivo = giro2 più lento = giro1 guadagna
                    Color baseColor = sectorDelta > 0 ? LapColors[0] : LapColors[1];
                    
                    // Opacità proporzionale all'ampiezza
                    double maxDelta = 0.5; // 0.5 secondi = opacità massima
                    // In zoom lo sfondo è uniforme, nel colore del giro migliore dell'area
                    double opacity = zoomSector ? 0.20 : Math.Min(0.20, Math.Abs(sectorDelta) / maxDelta);
                    
                    var rect = new Rectangle
                    {
                        Width = width,
                        Height = traceH,
                        Fill = new SolidColorBrush(Color.FromArgb((byte)(opacity * 255), baseColor.R, baseColor.G, baseColor.B))
                    };
                    Canvas.SetLeft(rect, cx1);
                    Canvas.SetTop(rect, traceTop);
                    ChartCanvas.Children.Add(rect);
                    
                    // Etichetta con la differenza di velocità media del microsettore
                    if (zoomSector || Math.Abs(speedDiff) >= 2.0) // soglia minima 2 km/h (non in zoom)
                    {
                        string label = zoomSector
                            ? (speedDiff > 0 ? $"+{speedDiff:F1} km/h" : $"{speedDiff:F1} km/h")
                            : (speedDiff > 0 ? $"+{speedDiff:F0} km/h" : $"{speedDiff:F0} km/h");
                        var txt = Label(label, zoomSector ? 11 : 8, Color.FromArgb(zoomSector ? (byte)240 : (byte)220, 255, 255, 255));
                        if (zoomSector) txt.FontWeight = FontWeights.SemiBold;
                        double centerX = cx1 + width / 2;
                        Canvas.SetLeft(txt, centerX - 15);
                        Canvas.SetTop(txt, traceTop + 2);
                        ChartCanvas.Children.Add(txt);
                    }
                }
            }


            if (lane.IsState)
            {
                // Corsia on/off: si colora lo sfondo dove il canale è attivo (> 0.5).
                // In confronto ogni giro ha la sua fascia (metà altezza) nel colore del giro.
                int stN = entries.Count;
                double stStripH = traceH / stN;
                for (int stG = 0; stG < stN; stG++)
                {
                    var stPts = entries[stG].Points;
                    var stCol = compareMode ? LapColors[stG] : lane.Color;
                    var stBrush = new SolidColorBrush(Color.FromArgb(215, stCol.R, stCol.G, stCol.B));
                    bool stOn = false;
                    double stRun = 0;
                    for (int stK = 0; stK <= stPts.Count; stK++)
                    {
                        bool stCur = stK < stPts.Count && lane.Sel(stPts[stK]) > 0.5;
                        if (stCur && !stOn) { stOn = true; stRun = selX(stPts[stK]); }
                        else if (!stCur && stOn)
                        {
                            stOn = false;
                            double stEnd = selX(stPts[stK - 1]);
                            if (stEnd < xLo || stRun > xHi) continue;   // fuori dalla finestra di zoom
                            double stA = Math.Max(stRun, xLo), stB = Math.Min(stEnd, xHi);
                            var stRect = new Rectangle
                            {
                                Width = Math.Max(1.5, (stB - stA) / xSpan * plotW),
                                Height = Math.Max(1, stStripH - (stN > 1 ? 1 : 0)),
                                Fill = stBrush
                            };
                            Canvas.SetLeft(stRect, LeftPad + (stA - xLo) / xSpan * plotW);
                            Canvas.SetTop(stRect, traceTop + stG * stStripH);
                            ChartCanvas.Children.Add(stRect);
                        }
                    }
                }
            }
            else if (lane.Wheel != null)
            {
                // Una serie per giro per ruota: in confronto i colori sono quelli
                // del giro (ciano/arancio), in singolo quelli della ruota.
                for (int gi = 0; gi < entries.Count; gi++)
                {
                    var entry = entries[gi];
                    int buckets = entry.Points.Count <= 15000 ? entry.Points.Count : 6000;

                    for (int w = 0; w < lane.Wheel.Count; w++)
                    {
                        var ws = lane.Wheel[w];
                        var col = compareMode ? LapColors[gi] : (ws.Color ?? WheelKey[w].Color);
                        var brush = new SolidColorBrush(Color.FromArgb(200, col.R, col.G, col.B));

                        var poly = new Polyline
                        {
                            Points = BuildTrace(entry.Points, selX, ws.Sel, xLo, xSpan, vMin, vSpan, plotW, traceH, buckets),
                            Stroke = brush,
                            StrokeThickness = 1.0,
                            RenderTransform = new TranslateTransform(LeftPad, traceTop)
                        };
                        ChartCanvas.Children.Add(poly);

                        // Etichetta ruota all'inizio della linea
                        double v0 = ws.Sel(entry.Points[0]);
                        double y0 = traceTop + traceH - ((v0 - vMin) / vSpan) * traceH;
                        var tag = Label(ws.Name, 9, col);
                        Canvas.SetLeft(tag, LeftPad + 2);
                        Canvas.SetTop(tag, gi == 0 ? y0 - 11 : y0 + 2);
                        ChartCanvas.Children.Add(tag);
                    }
                }
            }
            else
            {
                for (int gi = 0; gi < entries.Count; gi++)
                {
                    var entry = entries[gi];
                    var baseCol = compareMode ? LapColors[gi] : lane.Color;
                    int buckets = entry.Points.Count <= 15000 ? entry.Points.Count : 6000;
                    var poly = new Polyline
                    {
                        Points = BuildTrace(entry.Points, selX, lane.Sel, xLo, xSpan, vMin, vSpan, plotW, traceH, buckets),
                        Stroke = new SolidColorBrush(baseCol),
                        StrokeThickness = 1.0,
                        RenderTransform = new TranslateTransform(LeftPad, traceTop)
                    };
                    ChartCanvas.Children.Add(poly);
                }
            }

            // Scala numerica a sinistra per le corsie di temperatura
            if (lane.Unit == "°C")
            {
                double[] ticks = { vMax, (vMax + vMin) / 2, vMin };
                foreach (var tv in ticks)
                {
                    double ty = traceTop + traceH - ((tv - vMin) / vSpan) * traceH;
                    var t = Label(tv.ToString("0"), 9, Color.FromRgb(150, 150, 155));
                    Canvas.SetLeft(t, LeftPad + 4);
                    Canvas.SetTop(t, ty - 6);
                    ChartCanvas.Children.Add(t);
                }
            }
        }

        

        // ---- ETICHETTE CORSIE CANALI ----
        for (int i = 0; i < lanes.Count; i++)
        {
            var lane = lanes[i];
            double laneTop = slotTop[laneOffset + i];

            var name = Label(lane.Name, 11, compareMode ? Color.FromRgb(200, 200, 206) : lane.Color);
            name.FontWeight = FontWeights.SemiBold;
            Canvas.SetLeft(name, 5);
            Canvas.SetTop(name, laneTop + 3);
            ChartCanvas.Children.Add(name);

            var unit = Label(lane.Unit, 9, "#FFFFFF");
            Canvas.SetLeft(unit, 5);
            Canvas.SetTop(unit, laneTop + 18);
            ChartCanvas.Children.Add(unit);
        }

        // ---- COMPOUND LANES (una per ruota) ----
        int slotStart = laneOffset + lanes.Count;
        for (int j = 0; j < compoundWheels.Count; j++)
        {
            double top = slotTop[slotStart + 2 * j];
            DrawCompoundLane(compoundWheels[j], entries, compareMode, top, laneH,
                            plotW, selX, xSpan);
        }

        // ---- LEGENDA ----
        double legendY = TopPad + plotH + 26;
        double lx = LeftPad;

        if (compareMode)
        {
            for (int gi = 0; gi < entries.Count; gi++)
            {
                var col = LapColors[gi];
                var sw = new Line
                {
                    X1 = lx, Y1 = legendY + 7, X2 = lx + 30, Y2 = legendY + 7,
                    Stroke = new SolidColorBrush(col), StrokeThickness = 1.0
                };
                ChartCanvas.Children.Add(sw);

                var txt = Label(entries[gi].Label, 11, col);
                Canvas.SetLeft(txt, lx + 36);
                Canvas.SetTop(txt, legendY);
                ChartCanvas.Children.Add(txt);

                lx += 36 + entries[gi].Label.Length * 6.3 + 28;
            }
        }

        // Chiave ruote solo in singolo: in confronto il colore identifica il giro
        // e le etichette a inizio riga identificano la ruota.
        if (!compareMode && lanes.Any(l => l.Wheel != null))
        {
            var legendItems = new List<(string Name, Color Color)>();
            if (lanes.Any(l => l.Wheel != null && l.Wheel.Any(ser => ser.Color == null)))
                legendItems.AddRange(WheelKey);
            foreach (var ser in lanes.Where(l => l.Wheel != null).SelectMany(l => l.Wheel!))
                if (ser.Color.HasValue && !legendItems.Any(it => it.Name == ser.Name))
                    legendItems.Add((ser.Name, ser.Color.Value));

            foreach (var (lgName, lgColor) in legendItems)
            {
                var sw2 = new Line
                {
                    X1 = lx, Y1 = legendY + 7, X2 = lx + 18, Y2 = legendY + 7,
                    Stroke = new SolidColorBrush(lgColor), StrokeThickness = 1.0
                };
                ChartCanvas.Children.Add(sw2);

                var t2 = Label(lgName, 11, lgColor);
                Canvas.SetLeft(t2, lx + 22);
                Canvas.SetTop(t2, legendY);
                ChartCanvas.Children.Add(t2);

                lx += 22 + lgName.Length * 6.3 + 24;
            }
        }

        // Nota sulla sovrapposizione delle tracce per-ruota
        if (lanes.Any(l => l.Wheel != null))
        {
            var note = Label("Overlapping wheel traces blend: higher saturation = coincident lines",
                            10, Color.FromRgb(140, 140, 145));
            Canvas.SetLeft(note, lx + 10);
            Canvas.SetTop(note, legendY);
            ChartCanvas.Children.Add(note);
        }


        // Suggerimento zoom (in basso a destra, riga della legenda): sempre visibile,
        // in giallo con l'intervallo quando lo zoom è attivo
        bool zoomOn = xSpan < xMax - 1;
        var zn = Label(zoomOn
                ? $"Zoom {xLo:F0}–{xHi:F0} m  ·  double-click or right-click to reset"
                : "Drag on the chart to zoom into a range",
            10, zoomOn ? Color.FromRgb(255, 205, 60) : Color.FromRgb(140, 140, 145));
        zn.Width = 380;
        zn.TextAlignment = TextAlignment.Right;
        Canvas.SetLeft(zn, LeftPad + plotW - 380);
        Canvas.SetTop(zn, TopPad + plotH + 26);
        ChartCanvas.Children.Add(zn);

        // ---- CURSORE VERTICALE ----
        _plotW = plotW;
        _plotH = plotH;
        _xSpan = xSpan;

        // Rientro da Lines/Stint: il cursore torna alla distanza che aveva (memoria condivisa fra le schede)
        if (_cursorRestore >= 0 && xSpan > 0)
        {
            CursorSlider.Value = Math.Clamp((_cursorRestore - _xLo) / xSpan, 0, 1) * 1000.0;
            _cursorRestore = -1;
        }

        if (entries.Count > 0)
        {
            _cursorLine = new Line
            {
                Stroke = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)),
                StrokeThickness = 0.6
            };
            ChartCanvas.Children.Add(_cursorLine);

            _cursorLabel = Label("", 10, Color.FromRgb(230, 230, 235));
            ChartCanvas.Children.Add(_cursorLabel);

            UpdateCursorVisual();
        }
        else
        {
            _cursorLine = null;
            _cursorLabel = null;
        }

    }


    // Indici [first, last] dei punti con X nella finestra [lo, hi], più un punto per lato
    // (così la linea arriva fino al bordo). X crescente: ricerca binaria.
    private static void VisibleRange(int count, Func<int, double> x, double lo, double hi,
                                     out int first, out int last)
    {
        first = 0; last = count - 1;
        if (count < 3) return;
        int a = 0, b = count - 1;
        while (a < b) { int m = (a + b) / 2; if (x(m) < lo) a = m + 1; else b = m; }
        first = Math.Max(0, a - 1);
        a = 0; b = count - 1;
        while (a < b) { int m = (a + b + 1) / 2; if (x(m) > hi) b = m - 1; else a = m; }
        last = Math.Min(count - 1, a + 1);
        if (last < first) last = first;
    }

    private PointCollection BuildTrace(
        List<TelemetryPoint> points,
        Func<TelemetryPoint, double> selX,
        Func<TelemetryPoint, double> selY,
        double xMin, double xSpan,
        double vMin, double vSpan,
        double width, double height,
        int buckets)
    {
        // Solo i punti visibili nella finestra di zoom: con lo zoom il dettaglio aumenta
        VisibleRange(points.Count, vi => selX(points[vi]), xMin, xMin + xSpan, out int first, out int last);
        int n = last - first + 1;
        var pc = new PointCollection(Math.Min(n, buckets * 2) + 4);

        double MapX(double x) => Math.Clamp((x - xMin) / xSpan * width, 0, width);
        double MapY(double v) => height - ((v - vMin) / vSpan) * height;

        if (n <= buckets)
        {
            for (int pi = first; pi <= last; pi++)
                pc.Add(new Point(MapX(selX(points[pi])), MapY(selY(points[pi]))));
            return pc;
        }

        double step = (double)n / buckets;
        for (int b = 0; b < buckets; b++)
        {
            int i0 = first + (int)(b * step);
            int i1 = first + (int)((b + 1) * step);
            if (i1 > last + 1) i1 = last + 1;
            if (i1 <= i0) continue;

            int iLo = i0, iHi = i0;
            double vLo = selY(points[i0]), vHi = vLo;

            for (int i = i0 + 1; i < i1; i++)
            {
                double v = selY(points[i]);
                if (v < vLo) { vLo = v; iLo = i; }
                if (v > vHi) { vHi = v; iHi = i; }
            }

            if (iLo <= iHi)
            {
                pc.Add(new Point(MapX(selX(points[iLo])), MapY(vLo)));
                pc.Add(new Point(MapX(selX(points[iHi])), MapY(vHi)));
            }
            else
            {
                pc.Add(new Point(MapX(selX(points[iHi])), MapY(vHi)));
                pc.Add(new Point(MapX(selX(points[iLo])), MapY(vLo)));
            }
        }
        return pc;
    }

    // Variante generica per il delta (lista di coppie X,Y)
    private PointCollection BuildTraceXY(
        IReadOnlyList<(double X, double Y)> data,
        double xMin, double xSpan,
        double yMin, double ySpan,
        double width, double height,
        int buckets)
    {
        VisibleRange(data.Count, vi => data[vi].X, xMin, xMin + xSpan, out int first, out int last);
        int n = last - first + 1;
        var pc = new PointCollection(Math.Min(n, buckets * 2) + 4);

        double MapX(double x) => Math.Clamp((x - xMin) / xSpan * width, 0, width);
        double MapY(double y) => height - ((y - yMin) / ySpan) * height;

        if (n <= buckets)
        {
            for (int pi = first; pi <= last; pi++)
                pc.Add(new Point(MapX(data[pi].X), MapY(data[pi].Y)));
            return pc;
        }

        double step = (double)n / buckets;
        for (int b = 0; b < buckets; b++)
        {
            int i0 = first + (int)(b * step);
            int i1 = first + (int)((b + 1) * step);
            if (i1 > last + 1) i1 = last + 1;
            if (i1 <= i0) continue;

            int iLo = i0, iHi = i0;
            double vLo = data[i0].Y, vHi = vLo;

            for (int i = i0 + 1; i < i1; i++)
            {
                double v = data[i].Y;
                if (v < vLo) { vLo = v; iLo = i; }
                if (v > vHi) { vHi = v; iHi = i; }
            }

            if (iLo <= iHi)
            {
                pc.Add(new Point(MapX(data[iLo].X), MapY(vLo)));
                pc.Add(new Point(MapX(data[iHi].X), MapY(vHi)));
            }
            else
            {
                pc.Add(new Point(MapX(data[iHi].X), MapY(vHi)));
                pc.Add(new Point(MapX(data[iLo].X), MapY(vLo)));
            }
        }
        return pc;
    }    
    // Calcola la distanza percorsa integrando la velocità (m/s) sul tempo
    private static void ComputeDistance(List<TelemetryPoint> pts)
    {
        if (pts.Count == 0) return;
        pts[0].Distance = 0;
        for (int i = 1; i < pts.Count; i++)
        {
            double dt = pts[i].Time - pts[i - 1].Time;
            if (dt < 0) dt = 0;
            double avgSpeed = (pts[i - 1].Speed + pts[i].Speed) / 2.0 / 3.6; // speed è in km/h, converti in m/s
            pts[i].Distance = pts[i - 1].Distance + avgSpeed * dt;
        }
    }

    // Finestra (s) della media mobile su altezza da terra e corsa delle sospensioni. Aumenta per levigare di piu'.
    private const double RideHeightSmoothSec = 0.25;

    // Levigatura delle 4 altezze da terra
    private static void SmoothRideHeight(List<TelemetryPoint> pts, double windowSec) =>
        SmoothWheelSeries(pts, windowSec,
            new Func<TelemetryPoint, double>[]
                { p => p.RideHeightFL, p => p.RideHeightFR, p => p.RideHeightRL, p => p.RideHeightRR },
            new Action<TelemetryPoint, double>[]
                { (p, v) => p.RideHeightFL = v, (p, v) => p.RideHeightFR = v,
                  (p, v) => p.RideHeightRL = v, (p, v) => p.RideHeightRR = v });

    // Levigatura delle 4 corse delle sospensioni (segnale a 100 Hz, rumoroso sui cordoli come l'altezza da terra)
    private static void SmoothSuspension(List<TelemetryPoint> pts, double windowSec) =>
        SmoothWheelSeries(pts, windowSec,
            new Func<TelemetryPoint, double>[]
                { p => p.SuspFL, p => p.SuspFR, p => p.SuspRL, p => p.SuspRR },
            new Action<TelemetryPoint, double>[]
                { (p, v) => p.SuspFL = v, (p, v) => p.SuspFR = v,
                  (p, v) => p.SuspRL = v, (p, v) => p.SuspRR = v });

    // Media mobile centrata su finestra temporale, applicata a 4 serie (una per ruota).
    // Basata sul tempo (non sul numero di campioni): vale anche per i giri salvati
    // con meno punti. Solo visivo: CSV e salvataggi restano a piena risoluzione.
    private static void SmoothWheelSeries(List<TelemetryPoint> pts, double windowSec,
        Func<TelemetryPoint, double>[] get, Action<TelemetryPoint, double>[] set)
    {
        int n = pts.Count;
        if (n < 3 || windowSec <= 0) return;

        double half = windowSec / 2.0;
        var prefix = new double[n + 1];
        var dst = new double[n];

        for (int c = 0; c < 4; c++)
        {
            for (int i = 0; i < n; i++) prefix[i + 1] = prefix[i] + get[c](pts[i]);

            int a = 0, b = 0;   // finestra [a, b)
            for (int i = 0; i < n; i++)
            {
                double t = pts[i].Time;
                while (pts[a].Time < t - half) a++;
                while (b < n && pts[b].Time <= t + half) b++;
                dst[i] = (prefix[b] - prefix[a]) / (b - a);
            }

            for (int i = 0; i < n; i++) set[c](pts[i], dst[i]);
        }
    }

    // Filtro a mediana su finestra temporale: rimuove le escursioni brevi
    // (cut di cambiata, blip di doppietta) preservando rampe e plateau.
    // Solo visivo: CSV e salvataggi restano grezzi.
    private static void MedianFilter(
        List<TelemetryPoint> pts,
        Func<TelemetryPoint, double> get,
        Action<TelemetryPoint, double> set,
        double windowSec)
    {
        int n = pts.Count;
        if (n < 3) return;

        double dur = pts[n - 1].Time - pts[0].Time;
        if (dur <= 0) return;

        int rate = Math.Max(1, (int)Math.Round(n / dur));
        int half = Math.Max(1, (int)Math.Round(windowSec * rate) / 2);

        var src = new double[n];
        for (int i = 0; i < n; i++) src[i] = get(pts[i]);

        var dst = new double[n];
        var buf = new double[2 * half + 1];

        for (int i = 0; i < n; i++)
        {
            int a = Math.Max(0, i - half);
            int b = Math.Min(n - 1, i + half);
            int m = b - a + 1;

            for (int k = 0; k < m; k++) buf[k] = src[a + k];
            Array.Sort(buf, 0, m);
            dst[i] = buf[m / 2];
        }

        for (int i = 0; i < n; i++) set(pts[i], dst[i]);
    }

    // Interpola il tempo a una data distanza (pts ordinati per Distance crescente)
    private static double InterpTimeAtDistance(List<TelemetryPoint> pts, double d, ref int idx)
    {
        while (idx < pts.Count - 1 && pts[idx + 1].Distance < d) idx++;
        if (idx >= pts.Count - 1) return double.NaN;

        var p0 = pts[idx];
        var p1 = pts[idx + 1];
        double span = p1.Distance - p0.Distance;
        if (span < 1e-9) return p0.Time;
        double frac = (d - p0.Distance) / span;
        return p0.Time + frac * (p1.Time - p0.Time);
    }

    // Calcola il delta temporale tra due giri in funzione della distanza
    // Delta alla distanza x (interpolazione lineare sulla serie del delta, X crescente)
    private static double DeltaAtX(List<(double X, double Y)> d, double x)
    {
        if (d.Count == 0) return 0;
        if (x <= d[0].X) return d[0].Y;
        if (x >= d[^1].X) return d[^1].Y;
        int lo = 0, hi = d.Count - 1;
        while (hi - lo > 1) { int m = (lo + hi) / 2; if (d[m].X < x) lo = m; else hi = m; }
        double span = d[hi].X - d[lo].X;
        double t = span > 1e-9 ? (x - d[lo].X) / span : 0;
        return d[lo].Y + (d[hi].Y - d[lo].Y) * t;
    }

    private static List<(double X, double Y)> ComputeDelta(List<TelemetryPoint> refLap, List<TelemetryPoint> cmpLap, int numPoints = 1200)
    {
        var result = new List<(double, double)>();
        if (refLap.Count < 2 || cmpLap.Count < 2) return result;

        double refLen = refLap[^1].Distance;
        double cmpLen = cmpLap[^1].Distance;
        double maxDist = Math.Min(refLen, cmpLen);
        if (maxDist <= 1) return result;

        int iRef = 0, iCmp = 0;
        for (int k = 0; k <= numPoints; k++)
        {
            double d = maxDist * k / numPoints;
            double tRef = InterpTimeAtDistance(refLap, d, ref iRef);
            double tCmp = InterpTimeAtDistance(cmpLap, d, ref iCmp);
            if (double.IsNaN(tRef) || double.IsNaN(tCmp)) continue;
            result.Add((d, tCmp - tRef));   // positivo = giro2 più lento
        }
        return result;
    }

    private static int IndexAtX(List<TelemetryPoint> pts, Func<TelemetryPoint, double> selX, double x)
    {
        if (pts.Count == 0) return -1;
        int lo = 0, hi = pts.Count - 1;
        if (x <= selX(pts[lo])) return lo;
        if (x >= selX(pts[hi])) return hi;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (selX(pts[mid]) < x) lo = mid; else hi = mid;
        }
        return (x - selX(pts[lo]) < selX(pts[hi]) - x) ? lo : hi;
    }

 
    private static int IndexAtDeltaX(List<(double X, double Y)> data, double x)
    {
        int lo = 0, hi = data.Count - 1;
        if (x <= data[lo].X) return lo;
        if (x >= data[hi].X) return hi;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (data[mid].X < x) lo = mid; else hi = mid;
        }
        return (x - data[lo].X < data[hi].X - x) ? lo : hi;
    }       



}