using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;       // Polyline, Ellipse per la mappa
using TraceEngineer.Models;
using TraceEngineer.Services;

namespace TraceEngineer;

public partial class MainWindow : Window
{

    // Proietta i punti GPS sulle dimensioni reali del riquadro, così il circuito lo riempie tutto.
    // Ricalcola solo se le dimensioni sono cambiate.
    private void RebuildMapProfile()
    {
        if (_mapRawSampled == null || _mapRawSampled.Count < 2) return;

        double w = TrackMapCanvas.ActualWidth, h = TrackMapCanvas.ActualHeight;
        if (w < 40 || h < 40) { w = 218; h = 176; }   // layout non ancora pronto: dimensioni attese
        if (Math.Abs(w - _mapProfW) < 0.5 && Math.Abs(h - _mapProfH) < 0.5 && _mapProfile != null) return;
        _mapProfW = w; _mapProfH = h;

        const double pad = 10;
        double areaH = h - 8;   // spazio in basso riservato all'etichetta della lunghezza
        double dx = _mapRawMaxX - _mapRawMinX, dy = _mapRawMaxY - _mapRawMinY;
        double s = Math.Min((w - 2 * pad) / dx, (areaH - 2 * pad) / dy);
        double ox = pad + ((w - 2 * pad) - dx * s) / 2;
        double oy = pad + ((areaH - 2 * pad) - dy * s) / 2;

        _mapProfile = _mapRawSampled.Select(p => new Point(
            ox + (p.X - _mapRawMinX) * s,
            oy + (_mapRawMaxY - p.Y) * s)).ToList();   // Y flip: nord in alto
        _mapOutline = _mapProfile;

        // Lunghezze cumulate per PointAtArcFraction
        _mapCumLen = new List<double> { 0 };
        double acc = 0;
        for (int i = 1; i < _mapProfile.Count; i++)
        {
            acc += Point.Subtract(_mapProfile[i], _mapProfile[i - 1]).Length;
            _mapCumLen.Add(acc);
        }
        _mapTotalLen = acc;
        _mapHasGps = true;
    }

    // Se il riquadro cambia dimensione (es. finestra ridimensionata) riproietta e ridisegna.
    private void TrackMapCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_activeTab == "lines" || _activeTab == "stint") { RenderMonitor(); return; }
        if (_mapRawSampled == null) return;
        RebuildMapProfile();
        RefreshTrackMap();
    }

    // Senza una mappa della sessione corrente, usa quella archiviata per il circuito dei giri selezionati
    // (permette di vedere la mappa analizzando giri salvati senza caricare una sessione).
    private void EnsureStoredTrackMap()
    {
        string track = CurrentRefTrack();

        if (_mapStoreTrack != null)
        {
            // La mappa attuale viene dall'archivio: vale solo per quel circuito
            if (SavedLapStore.SameTrack(track, _mapStoreTrack)) return;
            _mapRawSampled = null; _mapProfile = null; _mapStoreTrack = null; _mapHasGps = false;
        }
        else if (_mapRawSampled != null) return;   // c'è già la mappa della sessione

        if (string.IsNullOrWhiteSpace(track)) return;
        var d = _mapStore.Load(track);
        if (d == null) return;

        var raw = d.Xs.Zip(d.Ys, (x, y) => (X: x, Y: y)).ToList();
        double minX = raw.Min(p => p.X), maxX = raw.Max(p => p.X);
        double minY = raw.Min(p => p.Y), maxY = raw.Max(p => p.Y);
        if (maxX - minX <= 1e-9 || maxY - minY <= 1e-9) return;

        _mapRawSampled = raw;
        _mapRawMinX = minX; _mapRawMaxX = maxX; _mapRawMinY = minY; _mapRawMaxY = maxY;
        _mapStoreTrack = track;
        if (_trackLengthMeters <= 0) _trackLengthMeters = d.LengthMeters;
        _mapProfW = _mapProfH = 0;   // forza la proiezione sul riquadro
        _mapProfile = null;
        RebuildMapProfile();
    }

    private Polyline? _mapZoomPoly;

    // Posizione lungo il profilo della mappa (0..1) alla distanza x del giro: il profilo è
    // proporzionale alla distanza percorsa, NON all'indice dei campioni (il campionamento è a tempo,
    // quindi nelle zone lente l'indice avanza più della distanza).
    private double MapFractionAtDistance(List<TelemetryPoint> pts, double dist)
    {
        if (pts.Count < 2) return 0;
        double d0 = _hoverSelX(pts[0]), d1 = _hoverSelX(pts[^1]);
        if (d1 - d0 < 1e-6) return 0;
        return Math.Clamp((dist - d0) / (d1 - d0), 0, 1);
    }

    // Evidenzia sul tracciato il tratto visibile nello zoom (stessa mappatura dei pallini,
    // sul primo giro).
    private void UpdateMapZoomHighlight()
    {
        if (_mapZoomPoly != null) { TrackMapCanvas.Children.Remove(_mapZoomPoly); _mapZoomPoly = null; }

        bool zoomed = _xFull > 0 && _xSpan < _xFull - 1;
        if (!zoomed || _mapOutline == null || _mapOutline.Count < 2 || _hoverEntries.Count == 0) return;
        var pts = _hoverEntries[0].Points;
        if (pts.Count < 2) return;

        double fLo = MapFractionAtDistance(pts, _xLo);
        double fHi = MapFractionAtDistance(pts, _xLo + _xSpan);
        if (fHi <= fLo) return;

        var pc = new PointCollection { PointAtArcFraction(fLo) };
        double a = fLo * _mapTotalLen, b = fHi * _mapTotalLen;
        for (int i = 0; i < _mapOutline.Count; i++)
            if (_mapCumLen[i] > a && _mapCumLen[i] < b) pc.Add(_mapOutline[i]);
        pc.Add(PointAtArcFraction(fHi));

        _mapZoomPoly = new Polyline
        {
            Points = pc,
            Stroke = new SolidColorBrush(Color.FromRgb(255, 205, 60)),
            StrokeThickness = 4,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
        // subito sopra il profilo base: start/finish e pallini restano in primo piano
        TrackMapCanvas.Children.Insert(Math.Min(1, TrackMapCanvas.Children.Count), _mapZoomPoly);
    }

    // Il display della mappa resta sempre visibile (fisso sulla plancia); senza tracciato lo schermo è vuoto
    private void ClearTrackMapDisplay()
    {
        TrackMapCanvas.Children.Clear();
        TrackLenText.Text = "";
        SyncMonitorButton();
        UpdateTrackMapMessage();
    }

    private string? _mapBusy;   // stato mostrato sullo schermo (es. "LOADING..."); null = nessuno

    private void SetMapBusy(string? msg)
    {
        _mapBusy = msg;
        UpdateTrackMapMessage();
    }

    // Lo stato in corso ha la precedenza; senza mappa lo schermo mostra "NO SIGNAL"; con la mappa disegnata il messaggio sparisce
    private void UpdateTrackMapMessage()
    {
        bool empty = TrackMapCanvas.Children.Count == 0;
        if (_mapBusy == null && !empty) { TrackMapMsgBox.Visibility = Visibility.Collapsed; return; }
        bool busy = _mapBusy != null;
        TrackMapMsgTitle.Text = busy ? _mapBusy! : "NO SIGNAL";
        TrackMapMsgTitle.Foreground = new SolidColorBrush(busy ? Color.FromRgb(224, 184, 58) : Color.FromRgb(111, 124, 119));
        TrackMapMsgSub.Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
        TrackMapMsgBox.Visibility = Visibility.Visible;
    }

    private void RefreshTrackMap()
    {
        SyncMonitorButton();
        if (_activeTab == "lines") { RenderMonitor(); return; }
        if (_activeTab == "stint") { RenderMonitor(); return; }
        EnsureStoredTrackMap();
        TrackMapCanvas.Children.Clear();
        _mapDots.Clear();
        _mapZoomPoly = null;
        RebuildMapProfile();

        if (_mapProfile == null || _hoverEntries.Count == 0)
        { ClearTrackMapDisplay(); return; }

        // Disegna profilo cached
        var poly = new Polyline
        {
            Stroke = new SolidColorBrush(Color.FromRgb(120, 120, 128)),
            StrokeThickness = 2
        };
        foreach (var p in _mapProfile) poly.Points.Add(p);
        TrackMapCanvas.Children.Add(poly);

        // Start/finish: ora l'indice 0 è garantito essere la linea del traguardo
        var sf = new Ellipse
        {
            Width = 6, Height = 6,
            Fill = new SolidColorBrush(Color.FromRgb(255, 255, 255)),
            Stroke = new SolidColorBrush(Color.FromRgb(255, 80, 80)), // Bordo rosso per visibilità
            StrokeThickness = 1.5
        };
        Canvas.SetLeft(sf, _mapProfile[0].X - 3);
        Canvas.SetTop(sf, _mapProfile[0].Y - 3);
        TrackMapCanvas.Children.Add(sf);

        // Pallini per ogni giro confrontato
        for (int i = 0; i < _hoverEntries.Count; i++)
        {
            var dot = new Ellipse
            {
                Width = 7, Height = 7,
                Fill = new SolidColorBrush(LapColors[i % LapColors.Length]),
                Stroke = new SolidColorBrush(Colors.Black),
                StrokeThickness = 1
            };
            TrackMapCanvas.Children.Add(dot);
            _mapDots.Add(dot);
        }
        // Aggiorna etichetta lunghezza (forza refresh quando la mappa diventa visibile)
        TrackLenText.Text = $"{_trackLengthMeters:F0} m";
        TrackMapBorder.Visibility = Visibility.Visible;
        UpdateTrackMapMessage();
        UpdateMapZoomHighlight();
        UpdateCursorVisual();
    }

    private Point PointAtArcFraction(double f)
    {
        if (_mapOutline == null || _mapOutline.Count < 2) return new Point(0, 0);
        f = Math.Clamp(f, 0, 1);
        double target = f * _mapTotalLen;
        int lo = 0, hi = _mapCumLen.Count - 1;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (_mapCumLen[mid] < target) lo = mid; else hi = mid;
        }
        double seg = _mapCumLen[hi] - _mapCumLen[lo];
        double t = seg > 1e-9 ? (target - _mapCumLen[lo]) / seg : 0;
        var a = _mapOutline[lo]; var b = _mapOutline[hi];
        return new Point(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
    }

    private Point MapToCanvas(double rx, double ry)
    {
        double w = TrackMapCanvas.ActualWidth, h = TrackMapCanvas.ActualHeight;
        double pad = 6;
        double sx = (w - 2 * pad) / (_mapRawMaxX - _mapRawMinX);
        double sy = (h - 2 * pad) / (_mapRawMaxY - _mapRawMinY);
        double s = Math.Min(sx, sy);
        double ox = pad + ((w - 2 * pad) - (_mapRawMaxX - _mapRawMinX) * s) / 2;
        double oy = pad + ((h - 2 * pad) - (_mapRawMaxY - _mapRawMinY) * s) / 2;
        return new Point(ox + (rx - _mapRawMinX) * s,
                         oy + (_mapRawMaxY - ry) * s);   // Y flip: nord in alto
    }

    
}