using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using TraceEngineer.Models;

namespace TraceEngineer;

// Piccolo monitor da plancia (in alto a destra) nella scheda Circuit: pagine INFO / SPEED / PEDALS.
// Mostra le informazioni sui giri selezionati e due grafici di telemetria sullo stesso tratto di giro della mappa.
public partial class MainWindow : Window
{
    private int _monPage;
    private readonly List<(string Text, int Lap)> _monCursor = new();   // distanza e valori dei giri al cursore (compatti)
    private int _pitStops = -1;                                          // soste ai box della sessione (-1 = non disponibile)
    private static readonly string[] MonTitles = { "INFO", "SPEED", "PEDALS" };
    private static readonly Color MonDim = Color.FromRgb(111, 124, 119);

    private void MonPage_Click(object sender, RoutedEventArgs e)
    {
        _monPage = (_monPage + 1) % MonTitles.Length;
        RenderMonitor();
    }

    private void SyncMonitorButton() => MonPageBtn.Visibility = _activeTab == "lines" ? Visibility.Visible : Visibility.Collapsed;

    private void MonText(string text, double x, double y, Color col, double size = 10.5, bool bold = false, double maxW = 0)
    {
        var tb = new TextBlock { Text = text, FontFamily = new FontFamily("Consolas"), FontSize = size, Foreground = new SolidColorBrush(col),
                                 FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, IsHitTestVisible = false };
        if (maxW > 0) { tb.MaxWidth = maxW; tb.TextWrapping = TextWrapping.Wrap; }
        Canvas.SetLeft(tb, x); Canvas.SetTop(tb, y);
        TrackMapCanvas.Children.Add(tb);
    }

    // Disegna la pagina corrente del monitor (solo nella scheda Circuit)
    private void RenderMonitor()
    {
        SyncMonitorButton();
        if (_activeTab == "stint") { RenderStintMonitor(); return; }
        if (_activeTab != "lines") return;
        var entries = _hoverEntries;
        if (entries == null || entries.Count == 0 || entries[0].Points.Count < 2) { ClearTrackMapDisplay(); return; }
        double w = TrackMapCanvas.ActualWidth, h = TrackMapCanvas.ActualHeight;
        if (w < 60 || h < 50) return;
        TrackMapCanvas.Children.Clear();
        TrackLenText.Text = "";
        MonPageBtn.Content = $"{_monPage + 1}/{MonTitles.Length} \u25B8";
        MonText(MonTitles[_monPage], 8, 5, MonDim, 10, true);

        if (_monPage == 0) MonInfoPage(entries, w, h);
        else MonChartPage(entries, w, h, _monPage == 1);
        UpdateTrackMapMessage();
    }

    private void MonInfoPage(List<ComparisonEntry> entries, double w, double h)
    {
        var panel = new StackPanel { IsHitTestVisible = false, MaxWidth = w - 16 };
        for (int gi = 0; gi < entries.Count && gi < 2; gi++)
            panel.Children.Add(new TextBlock { Text = "\u2501 " + entries[gi].Label, FontFamily = new FontFamily("Consolas"), FontSize = 11.5, FontWeight = FontWeights.Bold,
                                               TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(LapColors[gi]), Margin = new Thickness(0, 0, 0, 3) });
        var note = new SolidColorBrush(Color.FromRgb(170, 178, 174));
        void Note(string t) => panel.Children.Add(new TextBlock { Text = t, FontFamily = new FontFamily("Consolas"), FontSize = 10, TextWrapping = TextWrapping.Wrap, Foreground = note, Margin = new Thickness(0, 2, 0, 0) });
        string? metric = _lnColorBy switch
        {
            "speed" => "Colour: speed (blue slow, red fast); thin centre line = lap colour", "throttle" => "Throttle (green)",
            "brake" => "Brake (red)", "pedals" => "Throttle (green), brake (red)", _ => null
        };
        if (metric != null) Note(_lnColorBy == "speed" ? metric : $"{metric}: solid = full pedal, dashed = partial, nothing = off; tags = lap");
        if (entries.Count == 2 && ChkLnDelta.IsChecked == true) Note("Delta time: track tinted by who gains in each microsector");
        // Cursore: distanza e valori di ciascun giro in quel punto
        if (_monCursor.Count > 0)
        {
            var cur = new StackPanel { Margin = new Thickness(0, 6, 0, 0), IsHitTestVisible = false };
            foreach (var (text, lap) in _monCursor)
                cur.Children.Add(new TextBlock { Text = text, FontFamily = new FontFamily("Consolas"), FontSize = 10.5, FontWeight = lap < 0 ? FontWeights.Bold : FontWeights.Normal,
                                                 Foreground = new SolidColorBrush(lap < 0 ? Color.FromRgb(213, 226, 220) : LapColors[Math.Min(lap, 1)]) });
            panel.Children.Add(cur);
        }
        Canvas.SetLeft(panel, 8); Canvas.SetTop(panel, 22);
        TrackMapCanvas.Children.Add(panel);
    }

    // Pagina della scheda Stint: giri, soste ai box, treni di gomme usati, miglior giro
    private void RenderStintMonitor()
    {
        if (_lapInfos == null || _lapInfos.Count == 0) { ClearTrackMapDisplay(); return; }
        double w = TrackMapCanvas.ActualWidth, h = TrackMapCanvas.ActualHeight;
        if (w < 60 || h < 50) return;
        TrackMapCanvas.Children.Clear();
        TrackLenText.Text = "";
        MonText("STINT", 8, 5, MonDim, 10, true);
        // Miglior giro: il tempo minore fra i giri che hanno percorso l'intera distanza (esclude giri parziali, rientri ai box, ecc.)
        double fullDist = _lapStats.Count > 0 ? _lapStats.Max(l => l.Distance) : 0;
        var best = _lapStats.Where(l => l.LapTime > 0 && l.Distance >= fullDist * 0.98).OrderBy(l => l.LapTime).FirstOrDefault();
        int sets = CountTyreSets();
        var rows = new (string Label, string Value, Color Col)[]
        {
            ("LAPS", _lapInfos.Count.ToString(), Color.FromRgb(213, 226, 220)),
            ("PIT STOPS", _pitStops >= 0 ? _pitStops.ToString() : "n/a", Color.FromRgb(213, 226, 220)),
            ("TYRE SETS", sets > 0 ? sets.ToString() : "n/a", Color.FromRgb(213, 226, 220)),
            ("BEST LAP", best == null ? "n/a" : $"L{best.LapNumber}  {TimeSpan.FromSeconds(best.LapTime):m\\:ss\\.fff}", Color.FromRgb(224, 184, 58)),
            ("AVG SPEED (BEST LAP)", best == null ? "n/a" : $"{best.AvgSpeed:F1} km/h", Color.FromRgb(224, 184, 58)),
        };
        double y = 24, step = Math.Min(30, (h - 30) / rows.Length);
        foreach (var (label, value, col) in rows)
        {
            MonText(label, 8, y, MonDim, 9);
            MonText(value, 8, y + 9, col, 14, true);
            y += step;
        }
        UpdateTrackMapMessage();
    }

    // Treni di gomme usati: 1 + cambi rilevati come salti di usura (media delle 4 ruote a fine giro) in senso opposto al consumo normale
    private int CountTyreSets()
    {
        var m = _lapStats?.Select(s => (s.TyreWearFL + s.TyreWearFR + s.TyreWearRL + s.TyreWearRR) / 4.0).ToList();
        if (m == null || m.Count < 2) return m == null || m.Count == 0 ? 0 : 1;
        double range = m.Max() - m.Min();
        if (range < 1e-9) return 0;   // canale usura assente
        var d = new List<double>();
        for (int i = 1; i < m.Count; i++) d.Add(m[i] - m[i - 1]);
        var sorted = d.OrderBy(v => v).ToList();
        double med = sorted[sorted.Count / 2];
        double sgn = med == 0 ? -1 : Math.Sign(med);
        double thr = Math.Max(5 * Math.Abs(med), 0.1 * range);
        int changes = d.Count(v => v * sgn < 0 && Math.Abs(v) > thr);
        return 1 + changes;
    }

    private void MonChartPage(List<ComparisonEntry> entries, double w, double h, bool speed)
    {
        double x0 = 8, x1 = w - 8, y0 = 24, y1 = h - 18;
        if (x1 - x0 < 30 || y1 - y0 < 20) return;
        double lo = _lnDLo, hi = _lnDHi;
        if (hi - lo < 5) { lo = 0; hi = Math.Max(entries.Max(en => en.Points.Count > 0 ? en.Points[^1].Distance : 0), 1); }
        int n = Math.Min(entries.Count, 2);
        double X(double d) => x0 + Math.Clamp((d - lo) / (hi - lo), 0, 1) * (x1 - x0);

        double vmin = double.MaxValue, vmax = double.MinValue;
        double[] pc = new double[n];
        for (int gi = 0; gi < n; gi++)
        {
            var pts = entries[gi].Points;
            pc[gi] = pts.Max(q => q.Throttle) > 1.5 ? 1.0 : 100.0;   // scala dei dati 0..100 o 0..1 -> percentuale
            if (!speed) continue;
            foreach (var q in pts) if (q.Distance >= lo && q.Distance <= hi) { vmin = Math.Min(vmin, q.Speed); vmax = Math.Max(vmax, q.Speed); }
        }
        if (speed)
        {
            if (vmax <= vmin) { vmin = 0; vmax = Math.Max(vmax, 1); }
            double pad = (vmax - vmin) * 0.06; vmin -= pad; vmax += pad;
        }
        double ymid = (y0 + y1) / 2;
        // griglia: bordo inferiore (e linea di mezzo per i pedali)
        var grid = new SolidColorBrush(Color.FromRgb(58, 66, 63));
        TrackMapCanvas.Children.Add(new Line { X1 = x0, Y1 = y1, X2 = x1, Y2 = y1, Stroke = grid, StrokeThickness = 1, IsHitTestVisible = false });
        if (!speed) TrackMapCanvas.Children.Add(new Line { X1 = x0, Y1 = ymid - 1, X2 = x1, Y2 = ymid - 1, Stroke = grid, StrokeThickness = 1, IsHitTestVisible = false });

        for (int gi = n - 1; gi >= 0; gi--)
        {
            var pts = entries[gi].Points;
            int cnt = 0; foreach (var q in pts) if (q.Distance >= lo && q.Distance <= hi) cnt++;
            int step = Math.Max(1, cnt / 160);
            if (speed)
            {
                var pl = new Polyline { Stroke = new SolidColorBrush(LapColors[gi]), StrokeThickness = 1.4, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false };
                int k = 0;
                foreach (var q in pts) { if (q.Distance < lo || q.Distance > hi) continue; if (k++ % step != 0) continue; pl.Points.Add(new Point(X(q.Distance), y1 - (q.Speed - vmin) / (vmax - vmin) * (y1 - y0))); }
                TrackMapCanvas.Children.Add(pl);
            }
            else
            {
                var th = new Polyline { Stroke = new SolidColorBrush(LapColors[gi]), StrokeThickness = 1.3, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false };
                var br = new Polyline { Stroke = new SolidColorBrush(LapColors[gi]), StrokeThickness = 1.3, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false };
                int k = 0;
                foreach (var q in pts)
                {
                    if (q.Distance < lo || q.Distance > hi) continue; if (k++ % step != 0) continue;
                    double x = X(q.Distance);
                    th.Points.Add(new Point(x, (ymid - 3) - Math.Clamp(q.Throttle * pc[gi] / 100.0, 0, 1) * (ymid - 3 - y0)));
                    br.Points.Add(new Point(x, y1 - Math.Clamp(q.Brake * pc[gi] / 100.0, 0, 1) * (y1 - ymid - 1)));
                }
                TrackMapCanvas.Children.Add(th); TrackMapCanvas.Children.Add(br);
            }
        }
        if (!speed) { MonText("THR", x0 + 2, y0 - 1, MonDim, 9); MonText("BRK", x0 + 2, ymid, MonDim, 9); }
        else { MonText($"{vmax:F0}", x1 - 28, y0 - 2, MonDim, 9); MonText($"{vmin:F0}", x1 - 28, y1 - 13, MonDim, 9); }

        // Cursore e valori
        double cd = Math.Clamp(_lnCursorDist, lo, hi);
        TrackMapCanvas.Children.Add(new Line { X1 = X(cd), Y1 = y0, X2 = X(cd), Y2 = y1, Stroke = new SolidColorBrush(Color.FromArgb(210, 255, 255, 255)), StrokeThickness = 1, IsHitTestVisible = false });
        double tx = x0;
        for (int gi = 0; gi < n; gi++)
        {
            int ci = IndexAtX(entries[gi].Points, _hoverSelX, _lnCursorDist);
            if (ci < 0) continue;
            var q = entries[gi].Points[ci];
            string t = speed ? $"{q.Speed:F0}" : $"T{q.Throttle * pc[gi]:F0} B{q.Brake * pc[gi]:F0}";
            MonText(t, tx, y1 + 2, LapColors[gi], 10.5, true);
            tx += (speed ? 44 : 84);
        }
        if (speed) MonText("km/h", x1 - 30, y1 + 2, MonDim, 9);
    }
}
