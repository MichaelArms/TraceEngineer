using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using TraceEngineer.Models;
using TraceEngineer.Services;

namespace TraceEngineer;

// Scheda "Lines": pista disegnata come nastro (bordi ricostruiti dai dati) con sopra le traiettorie dei giri.
public partial class MainWindow : Window
{
    private const double LnMetersPerDegree = 111195.0;

    private double _lnS, _lnFitS, _lnOx, _lnOy;     // trasformazione mondo (m, Y su) -> schermo
    private double _lnWinLo, _lnWinHi;                // zoom del grafico da riprodurre sulla mappa (m, lo>=hi = nessuno)
    private bool _lnFit = true;                       // true: da ricalcolare l'adattamento alla finestra
    private bool _lnPan;
    private Point _lnPanStart;
    private double _lnPanOx, _lnPanOy;
    private string _lnColorBy = "lap";                // lap | speed | throttle | brake | pedals (gas e freno insieme) | none (solo pista)
    private readonly List<Ellipse> _lnDots = new();
    private TextBlock? _lnCursorText;
    private List<List<Point>> _lnTraj = new();        // traiettorie in metri (mondo) per giro
    private List<List<int>> _lnTrajIdx = new();       // indice del campione per ogni punto di _lnTraj
    private List<Point> _lnLeftEdge = new(), _lnRightEdge = new();
    private string _lnTrackShown = "";
    private TrackMapData? _lnMap;
    private double[] _lnCx = Array.Empty<double>(), _lnCy = Array.Empty<double>(), _lnNx = Array.Empty<double>(), _lnNy = Array.Empty<double>();
    private double[] _lnLo = Array.Empty<double>(), _lnRo = Array.Empty<double>();   // scostamenti sinistro/destro (m) dal profilo
    private double _lnMedW = 12;                                                      // larghezza mediana della pista (m)
    private const double LnMinRibbonPx = 12;                                          // larghezza minima del nastro a schermo (px) con finestra grande
    private double _lnK = 1;                                                          // fattore di dimensione della finestra (0.45..1): scala pista e linee
    private double _lnRibbonF = 1;                                                    // ingrandimento della larghezza della pista rispetto al vero (>=1)
    private double _lnLineW = 4;                                                      // larghezza a schermo della traiettoria più larga (px)
    private const double LnCarWidthM = 2.0;                                           // larghezza di una vettura (m): larghezza delle traiettorie in scala
    // Colori dei giri nella scheda Circuit: versioni più scure di LapColors (pensati per i grafici su sfondo scuro),
    // leggibili sul nastro chiaro della pista e sulle tinte del delta
    private static readonly Color[] LnLapColors =
    {
        Color.FromRgb(10, 78, 196),    // Giro 1: blu
        Color.FromRgb(214, 90, 0)      // Giro 2: arancio scuro
    };
    private Ellipse? _lnHoverRing;
    private Border? _lnHoverBox;
    private TextBlock? _lnHoverText;
    private double[] _lnPct = new double[2];          // fattore per portare gas/freno in percentuale (dati 0..1 o 0..100)
    private double _lnSc = 1;                        // conversione coordinate GPS -> metri usata per le traiettorie
    private double _lnCursorDist = -1;                // posizione del cursore (m); <0 = da ricavare dallo slider
    private double _lnDLo, _lnDHi = 1;                // tratto di giro coperto dallo slider (tutto il giro, o la parte visibile con lo zoom)
    private double _cursorRestore = -1;                // >=0: distanza (m) a cui riportare lo slider al prossimo disegno dei grafici
    private bool _lnSetting;                          // true mentre lo slider viene aggiornato da codice

    // Modo di disegno delle traiettorie nella scheda Circuit. Driving line e Speed escludono gli altri; Throttle e Brake si
    // combinano; tutti spenti = solo la pista (con l'eventuale Delta time), senza traiettorie.
    private bool _lnLap = true, _lnThr, _lnBrk, _lnSpd;

    private void LinesColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender == RbLnLap) { _lnLap = !_lnLap; if (_lnLap) _lnSpd = _lnThr = _lnBrk = false; }
        else if (sender == RbLnSpeed) { _lnSpd = !_lnSpd; if (_lnSpd) _lnLap = _lnThr = _lnBrk = false; }
        else if (sender == RbLnThrottle) { _lnThr = !_lnThr; if (_lnThr) _lnLap = _lnSpd = false; }
        else if (sender == RbLnBrake) { _lnBrk = !_lnBrk; if (_lnBrk) _lnLap = _lnSpd = false; }
        RbLnLap.IsChecked = _lnLap; RbLnSpeed.IsChecked = _lnSpd; RbLnThrottle.IsChecked = _lnThr; RbLnBrake.IsChecked = _lnBrk;
        _lnColorBy = _lnLap ? "lap" : _lnSpd ? "speed" : _lnThr && _lnBrk ? "pedals" : _lnThr ? "throttle" : _lnBrk ? "brake" : "none";
        DrawLines();
    }

    private void LinesCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_activeTab == "lines") { _lnFit = true; DrawLines(); }
    }

    // ---------- Nastro della pista ----------

    // Costruisce i due bordi (in metri) dal profilo archiviato; false se non ci sono bordi utilizzabili.
    // Toglie dal profilo i difetti che deformano il nastro: punte (inversioni di direzione fra vertici vicini) e piccoli
    // anelli (un testacoda finito nel giro usato per il profilo). Gli anelli lunghi (oltre 80 m) restano: possono essere
    // incroci veri, come nei circuiti a otto. Le curve e i bordi seguono i vertici tenuti.
    private static TrackMapData LnSanitized(TrackMapData d, double sc)
    {
        int n = d.Xs.Length;
        if (n < 20 || d.Ys.Length != n || d.Lefts.Length != n || d.Rights.Length != n || d.LeftN.Length != n || d.RightN.Length != n) return d;
        double X(int i) => d.Xs[i] * sc;
        double Y(int i) => d.Ys[i] * sc;
        var idx = Enumerable.Range(0, n).ToList();

        // 1) punte
        for (int pass = 0; pass < 50; pass++)
        {
            bool removed = false;
            for (int k = 0; k < idx.Count && idx.Count > 20; k++)
            {
                int a = idx[(k + idx.Count - 1) % idx.Count], b = idx[k], c = idx[(k + 1) % idx.Count];
                double ux = X(b) - X(a), uy = Y(b) - Y(a), vx = X(c) - X(b), vy = Y(c) - Y(b);
                double lu = Math.Sqrt(ux * ux + uy * uy), lv = Math.Sqrt(vx * vx + vy * vy);
                if (lu < 0.3 || lv < 0.3) continue;
                if ((ux * vx + uy * vy) / (lu * lv) < -0.2) { idx.RemoveAt(k); removed = true; k--; }   // deviazione oltre ~100 gradi
            }
            if (!removed) break;
        }

        // 2) piccoli anelli (auto-intersezioni)
        static bool Cross(double ax, double ay, double bx, double by, double cx, double cy, double dx, double dy)
        {
            double d1 = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax), d2 = (bx - ax) * (dy - ay) - (by - ay) * (dx - ax);
            double d3 = (dx - cx) * (ay - cy) - (dy - cy) * (ax - cx), d4 = (dx - cx) * (by - cy) - (dy - cy) * (bx - cx);
            return d1 * d2 < 0 && d3 * d4 < 0;
        }
        for (int guard = 0; guard < 20; guard++)
        {
            bool changed = false;
            int m = idx.Count;
            for (int i = 0; i < m && !changed; i++)
            {
                int a = idx[i], b = idx[(i + 1) % m];
                double loopLen = 0;
                for (int j = i + 2; j < m && j - i < m / 2; j++)
                {
                    int p = idx[j - 1], q = idx[j];
                    loopLen += Math.Sqrt((X(q) - X(p)) * (X(q) - X(p)) + (Y(q) - Y(p)) * (Y(q) - Y(p)));
                    if (loopLen > 80) break;
                    int c = idx[j], e = idx[(j + 1) % m];
                    if (i == 0 && j == m - 1) continue;
                    if (Cross(X(a), Y(a), X(b), Y(b), X(c), Y(c), X(e), Y(e)))
                    {
                        idx.RemoveRange(i + 1, j - i);   // via i+1..j: l'anello fra i due passaggi
                        changed = true;
                        break;
                    }
                }
            }
            if (!changed) break;
        }
        if (idx.Count == n) return d;
        return new TrackMapData
        {
            Version = d.Version, TrackName = d.TrackName, LengthMeters = d.LengthMeters, SavedAtIso = d.SavedAtIso,
            Xs = idx.Select(i => d.Xs[i]).ToArray(), Ys = idx.Select(i => d.Ys[i]).ToArray(),
            Lefts = idx.Select(i => d.Lefts[i]).ToArray(), Rights = idx.Select(i => d.Rights[i]).ToArray(),
            LeftN = idx.Select(i => d.LeftN[i]).ToArray(), RightN = idx.Select(i => d.RightN[i]).ToArray(),
            MergedSessions = d.MergedSessions
        };
    }

    private bool BuildRibbon(TrackMapData d, double sc)
    {
        d = LnSanitized(d, sc);
        _lnLeftEdge = new List<Point>(); _lnRightEdge = new List<Point>();
        int n = d.Xs.Length;
        if (n < 20 || d.Lefts.Length != n || d.Rights.Length != n || d.LeftN.Length != n || d.RightN.Length != n) return false;

        var L = new double[n]; var R = new double[n];
        var hasL = new bool[n]; var hasR = new bool[n];
        for (int i = 0; i < n; i++)
        {
            hasL[i] = d.LeftN[i] > 0; hasR[i] = d.RightN[i] > 0;
            L[i] = d.Lefts[i]; R[i] = d.Rights[i];
        }
        // Larghezze incoerenti: il vertice torna "sconosciuto"
        for (int i = 0; i < n; i++)
            if (hasL[i] && hasR[i])
            {
                double w = L[i] - R[i];
                if (w < 5 || w > 22) { hasL[i] = hasR[i] = false; }
            }
        var widths = new List<double>();
        for (int i = 0; i < n; i++) if (hasL[i] && hasR[i]) widths.Add(L[i] - R[i]);
        if (widths.Count < 10) return false;
        widths.Sort();
        double gMed = widths[widths.Count / 2];
        _lnMedW = gMed;

        // Un solo lato noto: l'altro si ricava dalla larghezza mediana locale
        var okL = (bool[])hasL.Clone(); var okR = (bool[])hasR.Clone();
        for (int i = 0; i < n; i++)
        {
            if (hasL[i] == hasR[i]) continue;
            var loc = new List<double>();
            for (int k = -25; k <= 25; k++)
            {
                int j = ((i + k) % n + n) % n;
                if (hasL[j] && hasR[j]) loc.Add(L[j] - R[j]);
            }
            double w = gMed;
            if (loc.Count >= 3) { loc.Sort(); w = loc[loc.Count / 2]; }
            if (hasL[i]) { R[i] = L[i] - w; okR[i] = true; } else { L[i] = R[i] + w; okL[i] = true; }
        }
        // Vertici senza alcun dato: interpolazione circolare
        InterpCircular(L, okL); InterpCircular(R, okR);
        // Lisciatura leggera
        for (int pass = 0; pass < 3; pass++) { Smooth3(L); Smooth3(R); }

        _lnCx = new double[n]; _lnCy = new double[n]; _lnNx = new double[n]; _lnNy = new double[n];
        _lnLo = L; _lnRo = R;
        for (int i = 0; i < n; i++)
        {
            int a = (i + n - 1) % n, b = (i + 1) % n;
            double tx = (d.Xs[b] - d.Xs[a]) * sc, ty = (d.Ys[b] - d.Ys[a]) * sc;
            double len = Math.Sqrt(tx * tx + ty * ty);
            if (len < 1e-9) { tx = 1; ty = 0; len = 1; }
            double nx = -ty / len, ny = tx / len;           // normale sinistra
            double px = d.Xs[i] * sc, py = d.Ys[i] * sc;
            _lnCx[i] = px; _lnCy[i] = py; _lnNx[i] = nx; _lnNy[i] = ny;
            _lnLeftEdge.Add(new Point(px + nx * L[i], py + ny * L[i]));
            _lnRightEdge.Add(new Point(px + nx * R[i], py + ny * R[i]));
        }
        return true;
    }

    // Ricalcola i bordi con la larghezza moltiplicata per f (>1: pista ingrandita rispetto al vero, centrata sul profilo)
    private void LnApplyRibbonScale(double f)
    {
        int n = _lnCx.Length;
        if (n == 0 || _lnLeftEdge.Count != n) return;
        var lx = new double[n]; var ly = new double[n]; var rx = new double[n]; var ry = new double[n];
        double per = 0;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            per += Math.Sqrt((_lnCx[j] - _lnCx[i]) * (_lnCx[j] - _lnCx[i]) + (_lnCy[j] - _lnCy[i]) * (_lnCy[j] - _lnCy[i]));
            lx[i] = _lnCx[i] + _lnNx[i] * _lnLo[i] * f; ly[i] = _lnCy[i] + _lnNy[i] * _lnLo[i] * f;
            rx[i] = _lnCx[i] + _lnNx[i] * _lnRo[i] * f; ry[i] = _lnCy[i] + _lnNy[i] * _lnRo[i] * f;
        }
        // Da lontano i vertici sono a meno di un pixel l'uno dall'altro e il rumore dei bordi (amplificato dall'ingrandimento)
        // dà un contorno frastagliato: si media su una finestra di circa 5 px a schermo (nessuna media con lo zoom vicino).
        double spPx = per / n * _lnS;
        int r = spPx > 1e-6 && spPx < 5 ? (int)Math.Round(Math.Clamp(5.0 / spPx, 0, 14)) : 0;
        for (int i = 0; i < n; i++)
        {
            if (r == 0) { _lnLeftEdge[i] = new Point(lx[i], ly[i]); _lnRightEdge[i] = new Point(rx[i], ry[i]); continue; }
            double sax = 0, say = 0, sbx = 0, sby = 0;
            for (int k = -r; k <= r; k++)
            {
                int j = ((i + k) % n + n) % n;
                sax += lx[j]; say += ly[j]; sbx += rx[j]; sby += ry[j];
            }
            double w = 2 * r + 1;
            _lnLeftEdge[i] = new Point(sax / w, say / w); _lnRightEdge[i] = new Point(sbx / w, sby / w);
        }
    }

    private static void InterpCircular(double[] v, bool[] ok)
    {
        int n = v.Length;
        if (!ok.Any(x => x)) return;
        for (int i = 0; i < n; i++)
        {
            if (ok[i]) continue;
            int p = i, q = i, dp = 0, dq = 0;
            while (!ok[p]) { p = (p + n - 1) % n; dp++; }
            while (!ok[q]) { q = (q + 1) % n; dq++; }
            v[i] = (v[p] * dq + v[q] * dp) / (double)(dp + dq);
        }
    }

    private static void Smooth3(double[] v)
    {
        int n = v.Length;
        var c = (double[])v.Clone();
        for (int i = 0; i < n; i++) v[i] = (c[(i + n - 1) % n] + c[i] + c[(i + 1) % n]) / 3.0;
    }

    // ---------- Disegno ----------

    private Point LnToScreen(double x, double y) => new(_lnOx + x * _lnS, _lnOy - y * _lnS);

    // Colore per la velocità: blu (lento) -> verde -> rosso (veloce)
    private static Color LnSpeedColor(double t)
    {
        t = Math.Clamp(t, 0, 1);
        if (t < 0.5) { double u = t / 0.5; return Color.FromRgb((byte)(40 * (1 - u)), (byte)(120 + 135 * u), (byte)(255 * (1 - u) + 60 * u)); }
        double w = (t - 0.5) / 0.5; return Color.FromRgb((byte)(40 + 215 * w), (byte)(255 - 175 * w), 60);
    }

    // Colore di una metrica (t 0..1): velocità a gradiente; gas e freno da grigio (niente) a verde / rosso (a fondo);
    // pedali insieme: rosso (freno) / grigio (rilascio) / verde (gas)
    private static readonly Color LnNone = Color.FromRgb(128, 128, 136), LnGas = Color.FromRgb(20, 200, 60), LnBrk = Color.FromRgb(230, 20, 50);
    private static Color LnMetricColor(string mode, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return mode switch
        {
            "speed" => LnSpeedColor(t),
            "throttle" => LnLerp(LnNone, LnGas, t),
            "brake" => LnLerp(LnNone, LnBrk, t),
            _ => t < 0.5 ? LnLerp(LnNone, LnBrk, (0.5 - t) * 2) : LnLerp(LnNone, LnGas, (t - 0.5) * 2)
        };
    }

    // Pezzi della linea (a schermo) con l'indice del segmento di provenienza. on/off > 0: solo i tratti "accesi" di un
    // tratteggio misurato lungo la linea (lunghezza del trattino e dello spazio in px); on = 0: linea intera.
    private static List<(Point A, Point B, int Seg)> LnPieces(List<Point> sp, double on, double off)
    {
        var res = new List<(Point, Point, int)>();
        double period = on + off, pos = 0;
        for (int i = 1; i < sp.Count; i++)
        {
            Point a = sp[i - 1], b = sp[i];
            double len = (b - a).Length;
            if (on <= 0 || len < 1e-9) { if (len >= 1e-9 || on <= 0) res.Add((a, b, i)); pos += len; continue; }
            double t = 0;
            while (t < len)
            {
                double ph = (pos + t) % period;
                double step = ph < on ? Math.Min(on - ph, len - t) : Math.Min(period - ph, len - t);
                if (ph < on) res.Add((a + (b - a) * (t / len), a + (b - a) * ((t + step) / len), i));
                t += Math.Max(step, 1e-6);
            }
            pos += len;
        }
        return res;
    }

    // Pedali lungo la linea (a schermo): pedale a fondo = linea continua, pedale a zero = niente, in mezzo un tratteggio
    // proporzionale (su un passo fisso il trattino occupa la frazione pari alla pressione); i trattini sono frecce nel senso di marcia.
    // Il colore va dal tenue al pieno con la pressione: verde il gas, rosso il freno (che ha la precedenza).
    // Ogni trattino ha la sua ombra.
    private void LnDrawPedalTiles(List<Point> sp, Func<int, TelemetryPoint> at, string mode, double maxT, double maxB, double w, Color? stripe = null)
    {
        int n = sp.Count;
        if (n < 2) return;
        var cum = new double[n];
        for (int i = 1; i < n; i++) cum[i] = cum[i - 1] + (sp[i] - sp[i - 1]).Length;
        double total = cum[n - 1];
        if (total < 1) return;
        (int State, double I) Pedal(TelemetryPoint p)
        {
            double t = Math.Clamp(p.Throttle / maxT, 0, 1), b = Math.Clamp(p.Brake / maxB, 0, 1);
            if (mode == "throttle") return (0, t);
            if (mode == "brake") return (1, b);
            return b > 0.03 ? (1, b) : (0, t);
        }
        int SegAt(double d, int j) { while (j < n - 1 && cum[j] < d) j++; return j; }
        Point PointAt(double d, int j)
        {
            double seg = cum[j] - cum[j - 1];
            double u = seg < 1e-9 ? 0 : Math.Clamp((d - cum[j - 1]) / seg, 0, 1);
            return sp[j - 1] + (sp[j] - sp[j - 1]) * u;
        }
        const int L = 8;                          // livelli di colore per pedale
        double period = 1.6 * w;                  // passo del tratteggio
        var geos = new Dictionary<int, StreamGeometry>(); var ctxs = new Dictionary<int, StreamGeometryContext>();
        var solid = new Dictionary<int, StreamGeometry>(); var sctx = new Dictionary<int, StreamGeometryContext>();
        var solidEnd = new Dictionary<int, double>();
        double rr = 0.3 * w;                      // raggio degli spigoli delle frecce
        StreamGeometry? stripeGeo = null; StreamGeometryContext? stripeCtx = null;
        double pos = 0; int jj = 1;
        while (pos < total)
        {
            jj = SegAt(pos + period / 2, jj);
            var (state, inten) = Pedal(at(jj));
            if (inten < 0.03) { pos += period; continue; }                 // pedale a zero: niente
            if (inten >= 0.97)
            {
                // pedale a fondo: linea piena che segue la curva (i passi consecutivi continuano la stessa figura)
                double e0 = pos, e1 = Math.Min(total, pos + period);
                int k0 = SegAt(e0, Math.Max(1, jj - 3)); while (k0 > 1 && cum[k0 - 1] > e0) k0--;
                if (!solid.TryGetValue(state, out var sg)) { sg = new StreamGeometry(); solid[state] = sg; sctx[state] = sg.Open(); }
                if (!solidEnd.TryGetValue(state, out var se) || Math.Abs(se - e0) > 1e-6) sctx[state].BeginFigure(PointAt(e0, k0), false, false);
                int k = k0;
                while (k < n - 1 && cum[k] < e1) { if (cum[k] > e0) sctx[state].LineTo(sp[k], true, true); k++; }
                sctx[state].LineTo(PointAt(e1, k), true, true);
                solidEnd[state] = e1;
                pos += period;
                continue;
            }
            // freccia (chevron) da d0 a d1 nel senso di marcia: punta in avanti e coda incavata della stessa forma
            double on = Math.Max(0.35 * w, inten * period);
            double d0 = pos, d1 = Math.Min(total, pos + on);
            if (d1 - d0 < 0.2) { pos += period; continue; }
            int j0 = SegAt(d0, Math.Max(1, jj - 3)); while (j0 > 1 && cum[j0 - 1] > d0) j0--;
            int j1 = SegAt(d1, j0);
            var A = PointAt(d0, j0); var Bp = PointAt(d1, j1);
            var u = Bp - A; double len = u.Length;
            if (len < 0.2) { pos += period; continue; }
            u /= len; var v = new Vector(-u.Y, u.X);
            // forma ridotta di mezzo bordo: il bordo tondo dello stesso colore (rr) arrotonda gli spigoli
            double h = w / 2 - rr / 2, tip = Math.Min(0.8 * h, len * 0.45);
            var Ai = A + u * (rr / 2); var Bi = Bp - u * (rr / 2);
            if ((Bi - Ai).Length < 0.5) { Ai = A; Bi = Bp; }
            var shape = new[] { Ai + v * h, Bi - u * tip + v * h, Bi, Bi - u * tip - v * h, Ai - v * h, Ai + u * tip };
            if (stripe != null)
            {
                // riga del giro anche sulle frecce piccole: dal fondo dell'incavo a poco prima della punta (almeno un puntino)
                stripeCtx ??= (stripeGeo = new StreamGeometry()).Open();
                var s0 = Ai + u * (tip * 1.05); var s1 = Bi - u * (tip * 0.45);
                if (Vector.Multiply(s1 - s0, u) < 0.05) { var mid = Ai + (Bi - Ai) * 0.5; s0 = mid; s1 = mid + u * 0.05; }
                stripeCtx.BeginFigure(s0, false, false);
                stripeCtx.LineTo(s1, true, true);
            }
            int key = state * L + Math.Clamp((int)(inten * L), 0, L - 1);
            if (!geos.TryGetValue(key, out var g)) { g = new StreamGeometry(); geos[key] = g; ctxs[key] = g.Open(); }
            var ctx = ctxs[key];
            ctx.BeginFigure(shape[0], true, true);
            ctx.PolyLineTo(shape.Skip(1).ToList(), true, true);
            pos += period;
        }
        var light = new[] { Color.FromRgb(150, 215, 160), Color.FromRgb(240, 150, 158) };
        var full = new[] { LnGas, LnBrk };
        double sk = Math.Max(_lnK, 0.6), off = (0.9 + w * 0.12) * sk;
        foreach (var (key, g) in geos) { ctxs[key].Close(); g.Freeze(); }
        foreach (var (key, g) in solid) { sctx[key].Close(); g.Freeze(); }
        stripeCtx?.Close(); stripeGeo?.Freeze();
        var shadow = new SolidColorBrush(Color.FromArgb(105, 0, 0, 0));
        foreach (var g in geos.Values)
            LinesCanvas.Children.Add(new Path { Data = g, Fill = shadow, Stroke = shadow, StrokeThickness = rr, StrokeLineJoin = PenLineJoin.Round,
                RenderTransform = new TranslateTransform(off, off * 1.3), IsHitTestVisible = false });
        foreach (var g in solid.Values)
            LinesCanvas.Children.Add(new Path { Data = g, Stroke = shadow, StrokeThickness = w + 1.2 * sk, StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransform = new TranslateTransform(off, off * 1.3), IsHitTestVisible = false });
        foreach (var (key, g) in geos)
        {
            int st = key / L; double t = (key % L + 0.5) / L;
            var br = new SolidColorBrush(LnLerp(light[st], full[st], t));
            LinesCanvas.Children.Add(new Path { Data = g, Fill = br, Stroke = br, StrokeThickness = rr, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false });
        }
        foreach (var (st, g) in solid)
            LinesCanvas.Children.Add(new Path { Data = g, Stroke = new SolidColorBrush(full[st]), StrokeThickness = w, StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false });
        // riga centrale nel colore del giro: dentro le frecce e lungo i tratti pieni
        if (stripe != null)
        {
            var sb = new SolidColorBrush(stripe.Value); double sw = Math.Max(1.6, w * 0.24);
            if (stripeGeo != null)
                LinesCanvas.Children.Add(new Path { Data = stripeGeo, Stroke = sb, StrokeThickness = sw, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false });
            foreach (var g in solid.Values)
                LinesCanvas.Children.Add(new Path { Data = g, Stroke = sb, StrokeThickness = sw, StrokeLineJoin = PenLineJoin.Round,
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false });
        }
    }

    // Etichette dei giri (es. "L42") lungo le linee, a passo fisso sullo schermo (circa 260 px): con lo zoom ne compaiono
    // altre. Ogni etichetta sta di lato alla sua linea (giro 1 a sinistra, giro 2 a destra nel senso di marcia) e le due
    // serie sono sfalsate di mezzo passo, così non si sovrappongono dove le linee coincidono.
    private void LnDrawLapTags(List<List<Point>> sps, List<ComparisonEntry> entries, double w, double W, double H)
    {
        const double spacing = 260;
        for (int gi = 0; gi < sps.Count && gi < entries.Count && gi < 2; gi++)
        {
            var sp = sps[gi];
            string tag = entries[gi].Label; int sx = tag.IndexOf(' '); if (sx > 0) tag = tag[..sx];
            double side = gi == 0 ? 1 : -1, next = spacing * (0.25 + 0.5 * gi), acc = 0;
            for (int i = 1; i < sp.Count; i++)
            {
                var seg = sp[i] - sp[i - 1]; double len = seg.Length;
                if (len < 1e-9) continue;
                while (acc + len >= next)
                {
                    var p = sp[i - 1] + seg * ((next - acc) / len);
                    next += spacing;
                    var u = seg / len; var nrm = new Vector(u.Y, -u.X) * side;   // a schermo: sinistra del senso di marcia per il giro 1
                    var c = p + nrm * (w / 2 + 11);
                    if (c.X < 10 || c.X > W - 10 || c.Y < 10 || c.Y > H - 10) continue;
                    var b = new Border
                    {
                        Background = new SolidColorBrush(LnLapColors[gi]), CornerRadius = new CornerRadius(3), Padding = new Thickness(4, 0, 4, 1),
                        BorderBrush = new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)), BorderThickness = new Thickness(0.8), IsHitTestVisible = false,
                        Child = new TextBlock { Text = tag, FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = Brushes.White }
                    };
                    b.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    Canvas.SetLeft(b, c.X - b.DesiredSize.Width / 2); Canvas.SetTop(b, c.Y - b.DesiredSize.Height / 2);
                    LinesCanvas.Children.Add(b);
                }
                acc += len;
            }
        }
    }

    // Disegna i pezzi raggruppati per fascia di colore (una Path per fascia); i pezzi consecutivi della stessa fascia
    // formano una sola figura, così i giunti restano puliti
    private void LnAddBuckets(List<(Point A, Point B, int Seg)> pieces, int[] bucket, int nb, string mode, double th, byte alpha, PenLineCap cap)
    {
        var geos = new StreamGeometry?[nb]; var ctxs = new StreamGeometryContext?[nb];
        int lastB = -1; Point lastEnd = default;
        foreach (var (a, b, seg) in pieces)
        {
            int k = bucket[Math.Min(seg, bucket.Length - 1)];
            if (geos[k] == null) { geos[k] = new StreamGeometry(); ctxs[k] = geos[k]!.Open(); }
            if (k != lastB || (a - lastEnd).Length > 0.01) ctxs[k]!.BeginFigure(a, false, false);
            ctxs[k]!.LineTo(b, true, true);
            lastB = k; lastEnd = b;
        }
        for (int k = 0; k < nb; k++)
        {
            if (geos[k] == null) continue;
            ctxs[k]!.Close(); geos[k]!.Freeze();
            var c = LnMetricColor(mode, (k + 0.5) / nb);
            LinesCanvas.Children.Add(new Path
            {
                Data = geos[k], StrokeThickness = th, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = cap, StrokeEndLineCap = cap,
                Stroke = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B)), IsHitTestVisible = false
            });
        }
    }

    // Una figura aperta per ogni tratto (punti già a schermo)
    private static StreamGeometry LnPolyGeometry(IEnumerable<List<Point>> runs)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
            foreach (var r in runs)
            {
                if (r.Count < 2) continue;
                ctx.BeginFigure(r[0], false, false);
                ctx.PolyLineTo(r.Skip(1).ToList(), true, true);
            }
        g.Freeze();
        return g;
    }

    // Ombra sotto una traiettoria (spostata in basso a destra, come quella della pista): sempre continua, anche sotto
    // i tratti tratteggiati o a puntini, così appartiene alla linea intera; la linea resta leggibile anche sulle tinte del delta
    private void LnAddShadow(Geometry g, double th)
    {
        double sk = Math.Max(_lnK, 0.6), off = (0.9 + th * 0.12) * sk;
        LinesCanvas.Children.Add(new Path
        {
            Data = g, Stroke = new SolidColorBrush(Color.FromArgb(105, 0, 0, 0)), StrokeThickness = th + 1.2 * sk,
            StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            RenderTransform = new TranslateTransform(off, off * 1.3), IsHitTestVisible = false
        });
    }

    // Traiettoria con stile (dash = null: continua; dots: puntini tondi), con o senza la sua ombra
    private void LnAddStroke(Geometry g, Color col, double th, DoubleCollection? dash, bool shadow, bool dots = false)
    {
        if (shadow) LnAddShadow(g, th);
        LinesCanvas.Children.Add(new Path
        {
            Data = g, Stroke = new SolidColorBrush(col), StrokeThickness = th,
            StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            StrokeDashArray = dash, StrokeDashCap = dots ? PenLineCap.Round : PenLineCap.Flat, IsHitTestVisible = false
        });
    }

    // Bandierine nei punti di maggiore differenza fra i due giri rispetto al canale scelto
    // (velocità, gas, freno; con "Driving line": distanza fra le due traiettorie).
    // Bandierine su tutto il giro: si mostrano per ordine di importanza finché c'è spazio a schermo
    // (distanza minima fra le bandierine in pixel), quindi con lo zoom ne compaiono altre.
    private readonly List<Point> _lnFlagPlaced = new();
    private bool LnFlagRoom(Point sp)
    {
        double minD = 95 * Math.Max(_lnK, 0.7);
        foreach (var q in _lnFlagPlaced)
            if ((q.X - sp.X) * (q.X - sp.X) + (q.Y - sp.Y) * (q.Y - sp.Y) < minD * minD) return false;
        _lnFlagPlaced.Add(sp);
        return true;
    }

    // Punto più vicino (in metri) della traiettoria "other" al punto a, cercato fra i campioni entro 80 m di distanza
    // percorsa da quello di indice i (segmenti fra campioni consecutivi con posizione GPS)
    private (double Dist, double X, double Y, int K, double T) LnNearestOther(List<TelemetryPoint> other, int i, TelemetryPoint a)
    {
        double ax = a.MapX * _lnSc, ay = a.MapY * _lnSc, d0 = other[i].Distance;
        int lo = i, hi = i;
        while (lo > 0 && d0 - other[lo - 1].Distance < 80) lo--;
        while (hi < other.Count - 1 && other[hi + 1].Distance - d0 < 80) hi++;
        double best = double.MaxValue, bx = other[i].MapX * _lnSc, by = other[i].MapY * _lnSc, bt = 0; int bk = Math.Min(i, other.Count - 2);
        for (int k = lo; k < hi; k++)
        {
            var p = other[k]; var q = other[k + 1];
            if ((p.MapX == 0 && p.MapY == 0) || (q.MapX == 0 && q.MapY == 0)) continue;
            double px = p.MapX * _lnSc, py = p.MapY * _lnSc, qx = q.MapX * _lnSc, qy = q.MapY * _lnSc;
            double dx = qx - px, dy = qy - py, l2 = dx * dx + dy * dy;
            double t = l2 < 1e-12 ? 0 : Math.Clamp(((ax - px) * dx + (ay - py) * dy) / l2, 0, 1);
            double cx = px + t * dx, cy = py + t * dy, e = (ax - cx) * (ax - cx) + (ay - cy) * (ay - cy);
            if (e < best) { best = e; bx = cx; by = cy; bk = k; bt = t; }
        }
        return (best == double.MaxValue ? 0 : Math.Sqrt(best), bx, by, Math.Max(bk, 0), bt);
    }

    // Valore di un canale dell'altro giro nel punto più vicino (interpolato fra i due campioni del segmento)
    private static double LnLerpAt(List<TelemetryPoint> other, int k, double t, Func<TelemetryPoint, double> f)
        => k + 1 < other.Count ? f(other[k]) * (1 - t) + f(other[k + 1]) * t : f(other[k]);

    // Distanza percorsa su "to" corrispondente alla posizione del campione i di "from": i due giri si confrontano
    // nello stesso punto della pista e non alla stessa distanza (che fra due giri può essere sfalsata di metri)
    private double LnDistanceOn(List<TelemetryPoint> to, List<TelemetryPoint> from, int i)
    {
        int j = IndexAtX(to, _hoverSelX, from[i].Distance);
        if (j < 0) return from[i].Distance;
        var nq = LnNearestOther(to, j, from[i]);
        return LnLerpAt(to, nq.K, nq.T, p => p.Distance);
    }

    private void DrawLinesFlags(List<ComparisonEntry> entries)
    {
        _lnFlagPlaced.Clear();
        var p0 = entries[0].Points; var p1 = entries[1].Points;
        if (p0.Count < 5 || p1.Count < 5) return;
        if (_lnColorBy == "pedals" || _lnColorBy == "brake") { DrawBrakeFlags(entries); return; }
        double total = Math.Min(p0[^1].Distance, p1[^1].Distance);
        if (total < 200) return;
        const double step = 5;
        int m = (int)(total / step) + 1;
        double pc0 = _lnPct.Length > 0 ? _lnPct[0] : 100, pc1 = _lnPct.Length > 1 ? _lnPct[1] : 100;
        string mode = _lnColorBy;
        var raw = new double[m]; var sgn = new double[m];
        for (int k = 0; k < m; k++)
        {
            double d = k * step;
            int i0 = IndexAtX(p0, _hoverSelX, d), i1 = IndexAtX(p1, _hoverSelX, d);
            if (i0 < 0 || i1 < 0) continue;
            var a = p0[i0];
            // il giro 2 si legge nel punto della sua traiettoria più vicino a quello del giro 1, non alla stessa distanza
            // percorsa: fra due giri la distanza può essere sfalsata di metri (traiettoria diversa, deriva del dato)
            var nq = LnNearestOther(p1, i1, a);
            double v;
            switch (mode)
            {
                case "speed": v = a.Speed - LnLerpAt(p1, nq.K, nq.T, q => q.Speed); break;
                case "throttle": v = a.Throttle * pc0 - LnLerpAt(p1, nq.K, nq.T, q => q.Throttle) * pc1; break;
                default: v = nq.Dist; break;   // distanza laterale fra le traiettorie
            }
            raw[k] = Math.Abs(v); sgn[k] = v;
        }
        // media mobile a 3 punti
        var dif = new double[m];
        for (int k = 0; k < m; k++) dif[k] = (raw[Math.Max(k - 1, 0)] + raw[k] + raw[Math.Min(k + 1, m - 1)]) / 3.0;

        double thr = mode == "speed" ? 4 : mode == "lap" ? 0.8 : 15;     // sotto soglia non c'è niente da segnalare
        int win = (int)(40 / step);                                       // massimo locale su +-40 m
        var peaks = new List<int>();
        for (int k = 0; k < m; k++)
        {
            if (dif[k] < thr) continue;
            bool isMax = true;
            for (int j = Math.Max(0, k - win); j <= Math.Min(m - 1, k + win) && isMax; j++)
                if (dif[j] > dif[k] || (dif[j] == dif[k] && j < k)) isMax = false;
            if (isMax) peaks.Add(k);
        }
        peaks.Sort((x, y) => dif[y].CompareTo(dif[x]));
        var chosen = new List<int>();
        foreach (int k in peaks)
        {
            if (chosen.Count >= 80) break;
            if (chosen.All(c => Math.Abs(c - k) * step >= 30)) chosen.Add(k);
        }

        double W = LinesCanvas.ActualWidth, H = LinesCanvas.ActualHeight;
        foreach (int k in chosen)
        {
            double d = k * step;
            int i0 = IndexAtX(p0, _hoverSelX, d), i1 = IndexAtX(p1, _hoverSelX, d);
            var a = p0[i0];
            // a metà fra il punto del giro 1 e il punto più vicino dell'altra traiettoria
            var nq = LnNearestOther(p1, i1, a);
            var sp = LnToScreen((a.MapX * _lnSc + nq.X) / 2, (a.MapY * _lnSc + nq.Y) / 2);
            if (sp.X < -20 || sp.X > W + 20 || sp.Y < 0 || sp.Y > H + 40) continue;
            if (!LnFlagRoom(sp)) continue;

            int hi = sgn[k] >= 0 ? 0 : 1;                                  // giro con il valore maggiore
            Color col = mode == "lap" ? Color.FromRgb(232, 184, 30) : LapColors[hi];
            string tag = entries[hi].Label; int sx = tag.IndexOf(' '); if (sx > 0) tag = tag[..sx];
            string txt = mode == "speed" ? $"{tag} +{dif[k]:F0} km/h"
                       : mode == "lap" ? $"{dif[k]:F1} m apart"
                       : $"{tag} +{dif[k]:F0}%";

            double hgt = 30;
            LinesCanvas.Children.Add(new Line { X1 = sp.X, Y1 = sp.Y, X2 = sp.X, Y2 = sp.Y - hgt, Stroke = new SolidColorBrush(Color.FromRgb(20, 20, 22)), StrokeThickness = 3.6, IsHitTestVisible = false });
            LinesCanvas.Children.Add(new Line { X1 = sp.X, Y1 = sp.Y, X2 = sp.X, Y2 = sp.Y - hgt, Stroke = new SolidColorBrush(Color.FromRgb(232, 184, 30)), StrokeThickness = 1.8, IsHitTestVisible = false });
            var flag = new Polygon
            {
                Points = new PointCollection { new Point(sp.X, sp.Y - hgt), new Point(sp.X + 15, sp.Y - hgt + 5.5), new Point(sp.X, sp.Y - hgt + 11) },
                Fill = new SolidColorBrush(col), Stroke = new SolidColorBrush(Color.FromRgb(20, 20, 22)), StrokeThickness = 1, IsHitTestVisible = false
            };
            LinesCanvas.Children.Add(flag);
            var dot = new Ellipse { Width = 7, Height = 7, Fill = new SolidColorBrush(Color.FromRgb(232, 184, 30)), Stroke = new SolidColorBrush(Color.FromRgb(20, 20, 22)), StrokeThickness = 1, IsHitTestVisible = false };
            Canvas.SetLeft(dot, sp.X - 3.5); Canvas.SetTop(dot, sp.Y - 3.5);
            LinesCanvas.Children.Add(dot);
            var label = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(225, 24, 24, 26)), CornerRadius = new CornerRadius(3), Padding = new Thickness(5, 1, 5, 1), IsHitTestVisible = false,
                Child = new TextBlock { Text = txt, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(col) }
            };
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double lx = Math.Min(sp.X + 19, W - label.DesiredSize.Width - 4), ly = Math.Max(4, sp.Y - hgt - 3);
            Canvas.SetLeft(label, Math.Max(4, lx)); Canvas.SetTop(label, ly);
            LinesCanvas.Children.Add(label);
        }
    }

    private sealed class LnBrakeZone { public double StartD, EndD, StartT, EndT, Peak, RefD; public int StartI; public double Dur => EndT - StartT; }

    // Zone di frenata di un giro: tratti con freno oltre la soglia (almeno 0,3 s; interruzioni sotto 0,2 s non separano le zone)
    private static List<LnBrakeZone> LnBrakeZones(List<TelemetryPoint> pts, double thr, double pc)
    {
        var zones = new List<LnBrakeZone>();
        LnBrakeZone? cur = null; double lastOn = 0;
        for (int i = 0; i < pts.Count; i++)
        {
            var p = pts[i];
            bool on = p.Brake > thr;
            if (on)
            {
                if (cur == null) cur = new LnBrakeZone { StartD = p.Distance, RefD = p.Distance, StartI = i, StartT = p.Time, Peak = 0 };
                cur.EndD = p.Distance; cur.EndT = p.Time; lastOn = p.Time;
                cur.Peak = Math.Max(cur.Peak, p.Brake * pc);
            }
            else if (cur != null && p.Time - lastOn > 0.2)
            {
                if (cur.Dur >= 0.3) zones.Add(cur);
                cur = null;
            }
        }
        if (cur != null && cur.Dur >= 0.3) zones.Add(cur);
        return zones;
    }

    // Canale Brake: una bandierina per ogni staccata confrontabile, con il punto di staccata (m), la durata e l'intensità
    private void DrawBrakeFlags(List<ComparisonEntry> entries)
    {
        var p0 = entries[0].Points; var p1 = entries[1].Points;
        double pc0 = _lnPct.Length > 0 ? _lnPct[0] : 100, pc1 = _lnPct.Length > 1 ? _lnPct[1] : 100;
        double maxB = Math.Max(p0.Max(q => q.Brake), p1.Max(q => q.Brake));
        if (maxB < 1e-9) return;
        double thr = 0.10 * maxB;
        var z0 = LnBrakeZones(p0, thr, pc0); var z1 = LnBrakeZones(p1, thr, pc1);
        // punto di staccata del giro 2 riportato sulla distanza del giro 1 (stesso punto della pista): la distanza
        // percorsa dei due giri può essere sfalsata di metri e falserebbe il "frena N m dopo"
        foreach (var z in z1) z.RefD = LnDistanceOn(p0, p1, z.StartI);

        var pairs = new List<(LnBrakeZone A, LnBrakeZone B, double Score)>();
        foreach (var a in z0)
        {
            LnBrakeZone? best = null;
            foreach (var b in z1)
                if (Math.Abs(b.RefD - a.StartD) <= 120 && (best == null || Math.Abs(b.RefD - a.StartD) < Math.Abs(best.RefD - a.StartD))) best = b;
            if (best == null) continue;
            double dS = Math.Abs(best.RefD - a.StartD), dP = Math.Abs(best.Peak - a.Peak);
            if (dS < 3 && dP < 15) continue;                      // differenze trascurabili
            pairs.Add((a, best, dS + 0.3 * dP));
        }
        pairs.Sort((x, y) => y.Score.CompareTo(x.Score));
        double W = LinesCanvas.ActualWidth, H = LinesCanvas.ActualHeight;
        string t0 = entries[0].Label; int s0 = t0.IndexOf(' '); if (s0 > 0) t0 = t0[..s0];
        string t1 = entries[1].Label; int s1 = t1.IndexOf(' '); if (s1 > 0) t1 = t1[..s1];
        foreach (var (a, b, _) in pairs.Take(60))
        {
            double d = Math.Min(a.StartD, b.RefD);
            int i0 = IndexAtX(p0, _hoverSelX, d), i1 = IndexAtX(p1, _hoverSelX, d);
            if (i0 < 0 || i1 < 0) continue;
            var nq = LnNearestOther(p1, i1, p0[i0]);
            var sp = LnToScreen((p0[i0].MapX * _lnSc + nq.X) / 2, (p0[i0].MapY * _lnSc + nq.Y) / 2);
            if (sp.X < -20 || sp.X > W + 20 || sp.Y < 0 || sp.Y > H + 40) continue;
            if (!LnFlagRoom(sp)) continue;
            double diff = b.RefD - a.StartD;                        // >0: il secondo giro frena più tardi
            int later = diff > 0 ? 1 : 0;
            string head = Math.Abs(diff) < 1 ? "same brake point" : $"{(later == 1 ? t1 : t0)} brakes {Math.Abs(diff):F0} m later";
            LnAddFlag(sp, LapColors[later], new[]
            {
                head,
                $"{t0}  {a.Dur:F1} s · peak {a.Peak:F0}%",
                $"{t1}  {b.Dur:F1} s · peak {b.Peak:F0}%"
            }, W, H);
        }
    }

    // Bandierina con etichetta a più righe (la prima nel colore indicato)
    private void LnAddFlag(Point sp, Color col, string[] lines, double W, double H)
    {
        if (sp.X < -20 || sp.X > W + 20 || sp.Y < 0 || sp.Y > H + 40) return;
        double hgt = 30;
        LinesCanvas.Children.Add(new Line { X1 = sp.X, Y1 = sp.Y, X2 = sp.X, Y2 = sp.Y - hgt, Stroke = new SolidColorBrush(Color.FromRgb(20, 20, 22)), StrokeThickness = 3.6, IsHitTestVisible = false });
        LinesCanvas.Children.Add(new Line { X1 = sp.X, Y1 = sp.Y, X2 = sp.X, Y2 = sp.Y - hgt, Stroke = new SolidColorBrush(Color.FromRgb(232, 184, 30)), StrokeThickness = 1.8, IsHitTestVisible = false });
        LinesCanvas.Children.Add(new Polygon
        {
            Points = new PointCollection { new Point(sp.X, sp.Y - hgt), new Point(sp.X + 15, sp.Y - hgt + 5.5), new Point(sp.X, sp.Y - hgt + 11) },
            Fill = new SolidColorBrush(col), Stroke = new SolidColorBrush(Color.FromRgb(20, 20, 22)), StrokeThickness = 1, IsHitTestVisible = false
        });
        var dot = new Ellipse { Width = 7, Height = 7, Fill = new SolidColorBrush(Color.FromRgb(232, 184, 30)), Stroke = new SolidColorBrush(Color.FromRgb(20, 20, 22)), StrokeThickness = 1, IsHitTestVisible = false };
        Canvas.SetLeft(dot, sp.X - 3.5); Canvas.SetTop(dot, sp.Y - 3.5);
        LinesCanvas.Children.Add(dot);
        var panel = new StackPanel();
        for (int i = 0; i < lines.Length; i++)
            panel.Children.Add(new TextBlock { Text = lines[i], FontSize = i == 0 ? 11 : 10.5, FontWeight = i == 0 ? FontWeights.SemiBold : FontWeights.Normal, Foreground = i == 0 ? new SolidColorBrush(col) : Brushes.White });
        var label = new Border { Background = new SolidColorBrush(Color.FromArgb(225, 24, 24, 26)), CornerRadius = new CornerRadius(3), Padding = new Thickness(5, 2, 5, 2), IsHitTestVisible = false, Child = panel };
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double lx = Math.Min(sp.X + 19, W - label.DesiredSize.Width - 4), ly = Math.Max(4, sp.Y - hgt - 3);
        Canvas.SetLeft(label, Math.Max(4, lx)); Canvas.SetTop(label, ly);
        LinesCanvas.Children.Add(label);
    }


    // Lisciatura leggera delle posizioni GPS (media pesata 1-2-3-2-1) per togliere il rumore del campionamento
    private static List<Point> LnSmooth(List<Point> p)
    {
        int n = p.Count;
        if (n < 5) return p;
        var w = new[] { 1.0, 2.0, 3.0, 2.0, 1.0 };
        var r = new List<Point>(n);
        for (int i = 0; i < n; i++)
        {
            double sx = 0, sy = 0, sw = 0;
            for (int k = -2; k <= 2; k++)
            {
                int j = i + k;
                if (j < 0 || j >= n) continue;   // ai capi la finestra si accorcia
                sx += p[j].X * w[k + 2]; sy += p[j].Y * w[k + 2]; sw += w[k + 2];
            }
            r.Add(new Point(sx / sw, sy / sw));
        }
        return r;
    }

    // Percorso da disegnare: spline di Catmull-Rom fra i campioni, con più punti dove i segmenti sono lunghi a schermo.
    // Seg = indice del segmento originale (serve per il colore).
    private List<(Point P, int Seg)> LnRenderPath(List<Point> pts)
    {
        var res = new List<(Point P, int Seg)>();
        int n = pts.Count;
        if (n < 2) return res;
        for (int i = 0; i < n - 1; i++)
        {
            var p0 = pts[Math.Max(i - 1, 0)]; var p1 = pts[i]; var p2 = pts[i + 1]; var p3 = pts[Math.Min(i + 2, n - 1)];
            double len = Math.Sqrt((p2.X - p1.X) * (p2.X - p1.X) + (p2.Y - p1.Y) * (p2.Y - p1.Y)) * _lnS;
            int steps = Math.Clamp((int)Math.Ceiling(len / 4.0), 1, 8);
            for (int st = 0; st < steps; st++)
            {
                double t = (double)st / steps, t2 = t * t, t3 = t2 * t;
                double x = 0.5 * (2 * p1.X + (-p0.X + p2.X) * t + (2 * p0.X - 5 * p1.X + 4 * p2.X - p3.X) * t2 + (-p0.X + 3 * p1.X - 3 * p2.X + p3.X) * t3);
                double y = 0.5 * (2 * p1.Y + (-p0.Y + p2.Y) * t + (2 * p0.Y - 5 * p1.Y + 4 * p2.Y - p3.Y) * t2 + (-p0.Y + 3 * p1.Y - 3 * p2.Y + p3.Y) * t3);
                res.Add((new Point(x, y), i));
            }
        }
        res.Add((pts[n - 1], n - 2));
        return res;
    }

    private static Color LnLerp(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    }

    private void DrawLines()
    {
        if (LinesCanvas is null) return;
        LinesCanvas.Children.Clear();
        _lnDots.Clear(); _lnCursorText = null;
        // Il delta richiede due giri
        ChkLnDelta.IsEnabled = ChkLnFlags.IsEnabled = _hoverEntries != null && _hoverEntries.Count == 2;
        double W = LinesCanvas.ActualWidth, H = LinesCanvas.ActualHeight;
        if (W < 80 || H < 80) return;
        // Con la finestra stretta la mappa è piccola: pista e linee si assottigliano in proporzione (riferimento: altezza ~850 px)
        _lnK = Math.Clamp(Math.Min(W, H) / 850.0, 0.45, 1.0);

        // Sfondo bianco (impostato sul canvas), stile cartina del circuito

        var entries = _hoverEntries ?? new List<ComparisonEntry>();
        if (entries.Count == 0)
        {
            LnMessage(W, H, "Select laps from the session or from the saved library");
            return;
        }
        _hoverSelX = p => p.Distance;
        // Scala di gas/freno (dati 0..1 o 0..100): va calcolata prima delle bandierine, che la usano
        _lnPct = entries.Select(en => en.Points.Count > 0 && en.Points.Max(q => q.Throttle) > 1.5 ? 1.0 : 100.0).ToArray();

        // Traiettorie (metri); un giro senza GPS (salvato con una versione precedente) non si può disegnare
        _lnTraj = new List<List<Point>>(); _lnTrajIdx = new List<List<int>>();
        var missing = new List<string>();
        double sc = 1.0;
        bool anyGps = entries.Any(en => en.Points.Any(p => p.MapX != 0 || p.MapY != 0));
        if (anyGps)
        {
            var all = entries.SelectMany(en => en.Points).Where(p => p.MapX != 0 || p.MapY != 0).ToList();
            double spanX = all.Max(p => p.MapX) - all.Min(p => p.MapX), spanY = all.Max(p => p.MapY) - all.Min(p => p.MapY);
            sc = (spanX < 1.0 && spanY < 1.0) ? LnMetersPerDegree : 1.0;
        }
        _lnSc = sc;
        foreach (var en in entries)
        {
            var pl = new List<Point>(); var ix = new List<int>();
            for (int i = 0; i < en.Points.Count; i++)
            {
                var p = en.Points[i];
                if (p.MapX == 0 && p.MapY == 0) continue;
                pl.Add(new Point(p.MapX * sc, p.MapY * sc)); ix.Add(i);
            }
            if (pl.Count < 2) missing.Add(en.Label);
            _lnTraj.Add(LnSmooth(pl)); _lnTrajIdx.Add(ix);
        }
        if (missing.Count > 0)
        {
            LnMessage(W, H, "No GPS position in: " + string.Join(", ", missing)
                + "\nLaps saved with an earlier version have none: save them again from the session.");
            return;
        }

        // Nastro dal profilo archiviato del circuito (stessa conversione in metri)
        string track = CurrentRefTrack();
        bool ribbon = false;
        if (!string.IsNullOrWhiteSpace(track))
        {
            _lnMap = _mapStore.Load(track);
            if (_lnMap != null && _lnMap.Xs.Length > 2)
            {
                double mx = _lnMap.Xs.Max() - _lnMap.Xs.Min(), my = _lnMap.Ys.Max() - _lnMap.Ys.Min();
                double msc = (mx < 1.0 && my < 1.0) ? LnMetersPerDegree : 1.0;
                ribbon = BuildRibbon(_lnMap, msc);
            }
        }
        if (!ribbon) { _lnLeftEdge.Clear(); _lnRightEdge.Clear(); }

        // Adattamento alla finestra (alla prima apertura, dopo un cambio di circuito, o doppio clic)
        if (_lnFit || _lnTrackShown != track || _lnS <= 0)
        {
            var bounds = new List<Point>();
            if (ribbon) { bounds.AddRange(_lnLeftEdge); bounds.AddRange(_lnRightEdge); }
            else foreach (var t in _lnTraj) bounds.AddRange(t);
            double minX = bounds.Min(p => p.X), maxX = bounds.Max(p => p.X);
            double minY = bounds.Min(p => p.Y), maxY = bounds.Max(p => p.Y);
            const double pad = 24;
            double bw = Math.Max(maxX - minX, 1), bh = Math.Max(maxY - minY, 1);
            _lnS = Math.Min((W - 2 * pad) / bw, (H - 2 * pad) / bh);
            _lnFitS = _lnS;
            _lnOx = pad + ((W - 2 * pad) - bw * _lnS) / 2 - minX * _lnS;
            _lnOy = pad + ((H - 2 * pad) - bh * _lnS) / 2 + maxY * _lnS;
            _lnFit = false; _lnTrackShown = track;
            // Si arriva da un grafico con lo zoom sull'asse X: la mappa mostra lo stesso tratto di giro
            if (_lnWinHi - _lnWinLo > 5 && _lnTraj.Count > 0)
            {
                var ws = new List<Point>(); var wp = entries[0].Points; var wix = _lnTrajIdx[0];
                for (int k = 0; k < _lnTraj[0].Count; k++)
                {
                    double dd = wp[wix[k]].Distance;
                    if (dd >= _lnWinLo && dd <= _lnWinHi) ws.Add(_lnTraj[0][k]);
                }
                if (ws.Count > 1)
                {
                    double zx0 = ws.Min(p => p.X), zx1 = ws.Max(p => p.X), zy0 = ws.Min(p => p.Y), zy1 = ws.Max(p => p.Y);
                    double zw = Math.Max(zx1 - zx0, 80), zh = Math.Max(zy1 - zy0, 80);   // almeno 80 m per lato
                    double zs = Math.Clamp(Math.Min((W - 2 * pad) / zw, (H - 2 * pad) / zh), _lnFitS, _lnFitS * 80);
                    double zcx = (zx0 + zx1) / 2, zcy = (zy0 + zy1) / 2;
                    _lnS = zs; _lnOx = W / 2 - zcx * zs; _lnOy = H / 2 + zcy * zs;
                }
            }
            _lnWinLo = _lnWinHi = 0;
        }
        // Larghezza della pista "in scala" con le linee: a vista intera la pista vera sarebbe più sottile delle
        // traiettorie, quindi si allarga fino a una larghezza minima a schermo; con lo zoom torna alla misura reale.
        _lnRibbonF = Math.Max(1.0, LnMinRibbonPx * _lnK / Math.Max(_lnMedW * _lnS, 1e-6));
        if (ribbon) LnApplyRibbonScale(_lnRibbonF);

        // Pista in stile cartina: nastro rosso; con la tinta Delta (due giri) il nastro è grigio chiaro e ogni microsettore
        // prende il colore del giro che guadagna
        double secTotal = 0;
        var secs = (ribbon && entries.Count == 2 && ChkLnDelta.IsChecked == true) ? LnDeltaSectors(entries, out secTotal) : null;
        bool tinted = secs != null && secs.Count > 0;
        if (ribbon)
        {
            var g = new StreamGeometry { FillRule = FillRule.EvenOdd };
            using (var ctx = g.Open())
            {
                foreach (var edge in new[] { _lnLeftEdge, _lnRightEdge })
                {
                    ctx.BeginFigure(LnToScreen(edge[0].X, edge[0].Y), true, true);
                    ctx.PolyLineTo(edge.Skip(1).Select(p => LnToScreen(p.X, p.Y)).ToList(), true, true);
                }
            }
            g.Freeze();
            // Ombra fra pista e sfondo: tre copie sempre più larghe, spostate in basso a destra e più trasparenti
            double sk = Math.Max(_lnK, 0.6);
            foreach (var (dx, dy, th, al) in new[] { (3.6, 5.0, 7.5, 24), (2.4, 3.4, 4.5, 40), (1.2, 1.8, 2.0, 70) })
            {
                var shc = Color.FromArgb((byte)al, 0, 0, 0);
                LinesCanvas.Children.Add(new Path
                {
                    Data = g, Fill = new SolidColorBrush(shc), Stroke = new SolidColorBrush(shc), StrokeThickness = th * sk,
                    StrokeLineJoin = PenLineJoin.Round, RenderTransform = new TranslateTransform(dx * sk, dy * sk), IsHitTestVisible = false
                });
            }
            var baseCol = tinted ? Color.FromRgb(210, 210, 216) : Color.FromRgb(246, 246, 248);
            LinesCanvas.Children.Add(new Path { Data = g, Fill = new SolidColorBrush(baseCol), IsHitTestVisible = false });
            if (tinted)
            {
                int nv = _lnLeftEdge.Count;
                foreach (var (a, b, d) in secs!)
                {
                    if (Math.Abs(d) < 0.01) continue;
                    int i0 = (int)Math.Round(a / secTotal * nv), i1 = (int)Math.Round(b / secTotal * nv);
                    if (i1 <= i0) continue;
                    var gs = new StreamGeometry();
                    using (var ctx = gs.Open())
                    {
                        ctx.BeginFigure(LnToScreen(_lnLeftEdge[i0 % nv].X, _lnLeftEdge[i0 % nv].Y), true, true);
                        var pts = new List<Point>();
                        for (int i = i0 + 1; i <= i1; i++) pts.Add(LnToScreen(_lnLeftEdge[i % nv].X, _lnLeftEdge[i % nv].Y));
                        for (int i = i1; i >= i0; i--) pts.Add(LnToScreen(_lnRightEdge[i % nv].X, _lnRightEdge[i % nv].Y));
                        ctx.PolyLineTo(pts, false, false);
                    }
                    gs.Freeze();
                    var col = d > 0 ? LapColors[0] : LapColors[1];
                    byte alpha = (byte)(255 * Math.Clamp(0.35 + Math.Abs(d) / 0.10 * 0.60, 0.35, 0.95));
                    LinesCanvas.Children.Add(new Path { Data = gs, Fill = new SolidColorBrush(Color.FromArgb(alpha, col.R, col.G, col.B)), IsHitTestVisible = false });
                }
                // contorno sottile: il grigio chiaro altrimenti si perde sul bianco
                foreach (var edge in new[] { _lnLeftEdge, _lnRightEdge })
                {
                    var pl = new Polyline { Stroke = new SolidColorBrush(Color.FromRgb(150, 150, 158)), StrokeThickness = 0.9, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false };
                    foreach (var p in edge) pl.Points.Add(LnToScreen(p.X, p.Y));
                    pl.Points.Add(LnToScreen(edge[0].X, edge[0].Y));
                    LinesCanvas.Children.Add(pl);
                }
            }
            LnDrawTrackMarks(tinted);
        }
        else
        {
            LnMessage(W, 22, "Track edges not available for this circuit yet: load a session on it to build them");
        }

        // Traiettorie, senza bordo. "Driving line": ogni giro nel proprio colore, linea continua.
        // Metriche (Speed, oppure Throttle e/o Brake): il colore dice il valore della metrica (stessa scala per i due giri),
        // lo stile dice il giro: giro 1 linea continua, giro 2 tratteggiato (sotto i trattini una fascia tenue degli stessi colori).
        // Larghezza: circa quella di una vettura nella scala della pista disegnata (con un minimo a schermo a vista intera),
        // uguale per i due giri; il giro 1 è disegnato sopra. Sotto ogni linea un'ombra continua.
        double kk = Math.Max(_lnK, 0.65);
        double wBase = Math.Max(3.4 * kk, LnCarWidthM * _lnS * (ribbon ? _lnRibbonF : 1.0));
        _lnLineW = wBase;
        var rps = _lnTraj.Select(LnRenderPath).ToList();
        var sps = rps.Select(rp => rp.Select(q => LnToScreen(q.P.X, q.P.Y)).ToList()).ToList();
        if (_lnColorBy == "none")
        {
            // nessuna traiettoria: solo la pista (e il Delta time, se acceso)
        }
        else if (_lnColorBy == "lap")
        {
            // stessa forma e spessore delle linee dei pedali: 1,35 volte, estremità tonde
            double wl = wBase * 1.35;
            _lnLineW = wl;
            for (int gi = _lnTraj.Count - 1; gi >= 0; gi--)
                LnAddStroke(LnPolyGeometry(new[] { sps[gi] }), LnLapColors[gi], wl, null, true);
        }
        else
        {
            double maxT = 1e-9, maxB = 1e-9;
            foreach (var en in entries.Take(2)) { maxT = Math.Max(maxT, en.Points.Max(q => q.Throttle)); maxB = Math.Max(maxB, en.Points.Max(q => q.Brake)); }
            double sLo = double.MaxValue, sHi = double.MinValue;
            for (int gj = 0; gj < _lnTraj.Count && gj < entries.Count; gj++)
                foreach (int i in _lnTrajIdx[gj]) { double v = entries[gj].Points[i].Speed; if (v < sLo) sLo = v; if (v > sHi) sHi = v; }
            if (sHi - sLo < 1e-9) sHi = sLo + 1;
            string mode = _lnColorBy;
            // valore 0..1 da colorare: velocità (lenta -> veloce), gas, freno, oppure pedali (0 = freno a fondo, 0.5 = rilascio, 1 = gas a fondo)
            double Val(TelemetryPoint p) => mode switch
            {
                "speed" => (p.Speed - sLo) / (sHi - sLo),
                "throttle" => p.Throttle / maxT,
                "brake" => p.Brake / maxB,
                _ => p.Brake / maxB > 0.05 ? 0.5 - 0.5 * p.Brake / maxB : 0.5 + 0.5 * p.Throttle / maxT
            };
            const int B = 24;
            for (int gi = _lnTraj.Count - 1; gi >= 0; gi--)
            {
                var src = entries[gi].Points; var idx = _lnTrajIdx[gi]; var rp = rps[gi]; var sp = sps[gi];
                TelemetryPoint At(int i) => src[idx[Math.Min(rp[Math.Clamp(i, 1, rp.Count - 1)].Seg + 1, idx.Count - 1)]];
                if (mode == "speed")
                {
                    // velocità: linea continua a gradiente
                    LnAddShadow(LnPolyGeometry(new[] { sp }), wBase);
                    var bucket = new int[rp.Count];
                    for (int i = 1; i < rp.Count; i++) bucket[i] = Math.Clamp((int)(Val(At(i)) * B), 0, B - 1);
                    LnAddBuckets(LnPieces(sp, 0, 0), bucket, B, mode, wBase, 255, PenLineCap.Round);
                }
                else
                {
                    // pedali, come la linea di guida dei videogiochi: trattini verdi (gas) / rossi (freno) più fitti e più accesi
                    // quanto più il pedale è premuto; in rilascio trattini grigi radi
                    // pedali: linea più grossa (1,35 volte) e tonda; con due giri a confronto una riga nel colore del giro
                    // al centro dei soli tratti disegnati (niente riga dove il pedale è a zero)
                    double wp = wBase * 1.35;
                    _lnLineW = Math.Max(_lnLineW, wp);
                    LnDrawPedalTiles(sp, At, mode, maxT, maxB, wp, _lnTraj.Count > 1 ? LnLapColors[gi] : (Color?)null);
                }
                // con la velocità il giro si riconosce da una riga sottile nel suo colore al centro della linea
                if (mode == "speed") LnAddStroke(LnPolyGeometry(new[] { sp }), LnLapColors[gi], Math.Max(1.6, wBase * 0.22), null, false);
            }
            // con i pedali le linee sono solo verdi e rosse: il giro si riconosce dalle etichette lungo la linea
            if (mode != "speed" && _lnTraj.Count > 1) LnDrawLapTags(sps, entries, wBase * 1.35, W, H);
        }

        if (ChkLnFlags.IsChecked == true && entries.Count == 2 && _lnColorBy != "none") DrawLinesFlags(entries);
        if (ribbon && ChkLnCorners.IsChecked == true) LnDrawCornerBadges(W, H);

        var hint = new TextBlock { Text = "Wheel: zoom · drag: pan · double-click: fit", FontSize = 10.5, Foreground = new SolidColorBrush(Color.FromRgb(110, 110, 118)), IsHitTestVisible = false };
        Canvas.SetLeft(hint, 10); Canvas.SetTop(hint, H - 20);
        LinesCanvas.Children.Add(hint);

        // Segnaposto e riquadro del passaggio del mouse sulla traiettoria
        _lnHoverRing = new Ellipse { Width = 18, Height = 18, Stroke = Brushes.White, StrokeThickness = 2, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        _lnHoverText = new TextBlock { FontSize = 11.5, Foreground = Brushes.White };
        _lnHoverBox = new Border { Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x2E)), BorderBrush = new SolidColorBrush(Color.FromRgb(0x4A, 0x4A, 0x50)), BorderThickness = new Thickness(1), Padding = new Thickness(6, 4, 6, 4), CornerRadius = new CornerRadius(3), Child = _lnHoverText, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        LinesCanvas.Children.Add(_lnHoverRing); LinesCanvas.Children.Add(_lnHoverBox);

        // Slider adattato allo zoom: copre il tratto visibile del primo giro (tutto il giro senza zoom),
        // così con la mappa ingrandita lo stesso spostamento corrisponde a pochi metri.
        double maxDist = entries.Max(en => en.Points.Count > 0 ? en.Points[^1].Distance : 0);
        if (_lnCursorDist < 0) _lnCursorDist = CursorSlider.Value / 1000.0 * maxDist;
        _lnCursorDist = Math.Clamp(_lnCursorDist, 0, maxDist);
        _lnDLo = 0; _lnDHi = Math.Max(maxDist, 1);
        if (_lnS > _lnFitS * 1.3 && _lnTraj.Count > 0)
        {
            var t0 = _lnTraj[0]; var ix0 = _lnTrajIdx[0]; var p0 = entries[0].Points;
            // tratti consecutivi dentro il riquadro; si sceglie quello col cursore, altrimenti il più lungo
            double bestLo = 0, bestHi = 0, bestLen = -1; bool bestHasCursor = false;
            int k = 0;
            while (k < t0.Count)
            {
                var sp0 = LnToScreen(t0[k].X, t0[k].Y);
                if (sp0.X < 0 || sp0.X > W || sp0.Y < 0 || sp0.Y > H) { k++; continue; }
                int k1 = k;
                while (k1 + 1 < t0.Count)
                {
                    var q = LnToScreen(t0[k1 + 1].X, t0[k1 + 1].Y);
                    if (q.X < 0 || q.X > W || q.Y < 0 || q.Y > H) break;
                    k1++;
                }
                double dl = p0[ix0[k]].Distance, dh = p0[ix0[k1]].Distance;
                bool hasC = _lnCursorDist >= dl && _lnCursorDist <= dh;
                if ((hasC && !bestHasCursor) || (hasC == bestHasCursor && dh - dl > bestLen))
                { bestLo = dl; bestHi = dh; bestLen = dh - dl; bestHasCursor = hasC; }
                k = k1 + 1;
            }
            if (bestLen > 1) { _lnDLo = bestLo; _lnDHi = bestHi; }
        }
        _lnSetting = true;
        CursorSlider.Value = Math.Clamp((_lnCursorDist - _lnDLo) / (_lnDHi - _lnDLo), 0, 1) * 1000.0;
        _lnSetting = false;

        // Cursore: pallini e testo
        for (int gi = 0; gi < entries.Count && gi < 2; gi++)
        {
            double ds = gi == 0 ? 15 : 9;   // il primo giro più grande: i due pallini restano visibili anche sovrapposti
            var dot = new Ellipse { Width = ds, Height = ds, Fill = new SolidColorBrush(LnLapColors[gi]), Stroke = Brushes.White, StrokeThickness = 1.5, IsHitTestVisible = false };
            _lnDots.Add(dot); LinesCanvas.Children.Add(dot);
        }
        _lnCursorText = new TextBlock { FontSize = 11.5, Foreground = Brushes.White, IsHitTestVisible = false };
        var box = new Border { Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x2E)), BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3E)), BorderThickness = new Thickness(1), Padding = new Thickness(6, 3, 6, 3), CornerRadius = new CornerRadius(3), Child = _lnCursorText, IsHitTestVisible = false };
        // (le informazioni del cursore sono mostrate nel monitor, non più in sovrimpressione)
        UpdateLinesCursor();
    }

    // ---------- Ricostruzione della mappa del circuito da un giro pulito ----------

    private async void RebuildTrack_Click(object sender, RoutedEventArgs e)
    {
        RbLnRebuild.IsChecked = false;   // è un pulsante, non un interruttore
        const string howTo = "To rebuild the track map:\n\n1. Load a session on this circuit.\n2. Select ONE clean, complete lap of that session (no spin, no off, no pit lane).\n3. Click \"Rebuild track\" again.";
        var lap = _comparison.OfType<LapInfo>().FirstOrDefault();
        if (string.IsNullOrEmpty(_selectedFile) || _currentTrackName == "" || lap == null)
        {
            MessageBox.Show(howTo, "Rebuild track", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var ask = MessageBox.Show(
            $"Rebuild the map of \"{_currentTrackName}\" from lap {lap.LapNumber} ({lap.LapTimeFormatted})?\n\n" +
            "The stored outline and track edges of this circuit will be replaced, using this lap for the outline and the whole loaded session for the edges.\n\n" +
            "Use a clean, complete lap: a spin or a pit lane in it would be stored in the map.",
            "Rebuild track", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ask != MessageBoxResult.Yes) return;

        var pts = _allPoints.Where(p => p.Time >= lap.StartTime && p.Time < lap.EndTime && (p.MapX != 0 || p.MapY != 0)).ToList();
        if (pts.Count < 100)
        {
            MessageBox.Show("This lap has no usable GPS positions.", "Rebuild track", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        // Stesso procedimento del caricamento: il profilo parte dalla linea del traguardo ed è campionato a ~600 punti
        int minIdx = 0; double minDist = pts[0].Distance;
        for (int i = 1; i < pts.Count; i++) if (pts[i].Distance < minDist) { minDist = pts[i].Distance; minIdx = i; }
        var rot = pts.Skip(minIdx).Concat(pts.Take(minIdx)).ToList();
        var raw = new List<(double X, double Y)>();
        int step = Math.Max(1, rot.Count / 600);
        for (int i = 0; i < rot.Count; i += step) raw.Add((rot[i].MapX, rot[i].MapY));

        string track = _currentTrackName, file = _selectedFile!;
        double length = lap.Distance;
        StatusText.Text = "Rebuilding the track map...";
        SetMapBusy("REBUILDING...");
        bool ok = await Task.Run(() =>
        {
            if (!_mapStore.Replace(track, length, raw)) return false;
            _mapStore.MergeEdges(track, file);
            return true;
        });
        if (!ok)
        {
            StatusText.Text = "Track map could not be rebuilt (see the log).";
            SetMapBusy(null);
            return;
        }
        // Mappa in memoria (riquadro a destra) e vista Lines
        _sessionMapRaw = pts; _trackLengthMeters = length;
        _mapRawSampled = raw;
        _mapRawMinX = raw.Min(p => p.X); _mapRawMaxX = raw.Max(p => p.X);
        _mapRawMinY = raw.Min(p => p.Y); _mapRawMaxY = raw.Max(p => p.Y);
        _mapProfW = _mapProfH = 0;
        RebuildMapProfile();
        _lnFit = true;
        StatusText.Text = $"Track map of {track} rebuilt from lap {lap.LapNumber}.";
        SetMapBusy(null);
        ApplyComparisonState();
    }

    // ---------- Stile cartina: microsettori, curve, bandiera a scacchi, frecce ----------

    private List<(double A, double B, double D)>? LnDeltaSectors(List<ComparisonEntry> entries, out double total)
    {
        total = 0;
        var delta = ComputeDelta(entries[0].Points, entries[1].Points);
        if (delta.Count <= 2 || delta[^1].X <= 50) return null;
        total = delta[^1].X;
        double secLen = total / 25.0, start = 0, dStart = delta[0].Y;
        var secs = new List<(double A, double B, double D)>();
        for (int di = 0; di < delta.Count; di++)
            if (delta[di].X - start >= secLen && di < delta.Count - 1)
            { secs.Add((start, delta[di].X, delta[di].Y - dStart)); start = delta[di].X; dStart = delta[di].Y; }
        if (start < total) secs.Add((start, total, delta[^1].Y - dStart));
        return secs;
    }

    private List<(int Apex, int Sign)> _lnCorners = new();
    private string _lnCornersKey = "";

    // Curve ricavate dalla curvatura del profilo (numerate dal traguardo nel senso di marcia): tratti con raggio < 200 m
    // e deviazione totale di almeno 28 gradi; tratti dello stesso verso a meno di 20 m si fondono (Rivazza 1 e 2 a Imola distano 29 m e restano separate). La numerazione
    // ufficiale può differire (chicane, curve doppie).
    private List<(int Apex, int Sign)> LnCorners()
    {
        int n = _lnCx.Length;
        string key = _lnTrackShown + "|" + n + "|" + (n > 0 ? _lnCx[0].ToString("F2") : "");
        if (key == _lnCornersKey) return _lnCorners;
        _lnCornersKey = key; _lnCorners = new List<(int, int)>();
        if (n < 40) return _lnCorners;

        var seg = new double[n];                       // lunghezza del segmento i -> i+1
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            seg[i] = Math.Sqrt((_lnCx[j] - _lnCx[i]) * (_lnCx[j] - _lnCx[i]) + (_lnCy[j] - _lnCy[i]) * (_lnCy[j] - _lnCy[i]));
        }
        var th = new double[n];
        for (int i = 0; i < n; i++)
        {
            int a = (i + n - 1) % n, b = (i + 1) % n;
            th[i] = Math.Atan2(_lnCy[b] - _lnCy[a], _lnCx[b] - _lnCx[a]);
        }
        var k = new double[n];
        for (int i = 0; i < n; i++)
        {
            int a = (i + n - 1) % n, b = (i + 1) % n;
            double d = th[b] - th[a];
            while (d > Math.PI) d -= 2 * Math.PI;
            while (d < -Math.PI) d += 2 * Math.PI;
            k[i] = d / Math.Max(seg[a] + seg[i], 1e-6);
        }
        for (int pass = 0; pass < 2; pass++)
        {
            var c = (double[])k.Clone();
            for (int i = 0; i < n; i++)
            {
                double sum = 0;
                for (int q = -2; q <= 2; q++) sum += c[((i + q) % n + n) % n];
                k[i] = sum / 5.0;
            }
        }

        const double thr = 1.0 / 200.0;
        var runs = new List<(int S, int E, int Sign)>();
        int st = -1, sg = 0;
        for (int i = 0; i < n; i++)
        {
            int cs = Math.Abs(k[i]) > thr ? (k[i] > 0 ? 1 : -1) : 0;
            if (st >= 0 && cs != sg) { runs.Add((st, i - 1, sg)); st = -1; }
            if (st < 0 && cs != 0) { st = i; sg = cs; }
        }
        if (st >= 0) runs.Add((st, n - 1, sg));

        // fusione di tratti dello stesso verso vicini
        var merged = new List<(int S, int E, int Sign)>();
        foreach (var r in runs)
        {
            if (merged.Count > 0 && merged[^1].Sign == r.Sign)
            {
                double gap = 0;
                for (int i = merged[^1].E; i < r.S; i++) gap += seg[i];
                if (gap < 20) { merged[^1] = (merged[^1].S, r.E, r.Sign); continue; }
            }
            merged.Add(r);
        }
        foreach (var r in merged)
        {
            double turn = 0; int apex = r.S; double kmax = 0;
            for (int i = r.S; i <= r.E; i++)
            {
                turn += k[i] * seg[i];
                if (Math.Abs(k[i]) > kmax) { kmax = Math.Abs(k[i]); apex = i; }
            }
            if (Math.Abs(turn) >= 28.0 * Math.PI / 180.0) _lnCorners.Add((apex, r.Sign));
        }
        return _lnCorners;
    }

    private static DrawingBrush? _checker;
    private static Brush CheckerBrush()
    {
        if (_checker != null) return _checker;
        var black = new GeometryGroup();
        black.Children.Add(new RectangleGeometry(new Rect(0, 0, 1, 1)));
        black.Children.Add(new RectangleGeometry(new Rect(1, 1, 1, 1)));
        var dg = new DrawingGroup();
        dg.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, 2, 2))));
        dg.Children.Add(new GeometryDrawing(Brushes.Black, null, black));
        _checker = new DrawingBrush(dg) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 4, 4) };
        return _checker;
    }

    // Direzione di marcia sullo schermo al vertice i del profilo (vettore unitario, Y verso il basso)
    private Vector LnScreenTangent(int i)
    {
        int n = _lnCx.Length, a = (i + n - 1) % n, b = (i + 1) % n;
        double dx = _lnCx[b] - _lnCx[a], dy = -(_lnCy[b] - _lnCy[a]), len = Math.Sqrt(dx * dx + dy * dy);
        return len < 1e-9 ? new Vector(1, 0) : new Vector(dx / len, dy / len);
    }

    private double LnTrackHalfPx() => Math.Max(LnMinRibbonPx * _lnK, _lnMedW * _lnS) / 2;

    // Frecce del senso di marcia accanto alla pista (quattro, equidistanti, la prima poco dopo il traguardo; dal lato esterno del circuito)
    // e bandiera a scacchi sulla linea del traguardo (vertice 0 del profilo)
    private void LnDrawTrackMarks(bool tinted)
    {
        int n = _lnCx.Length;
        if (n < 40) return;
        double kk = Math.Max(_lnK, 0.75);
        double W = LinesCanvas.ActualWidth, H = LinesCanvas.ActualHeight;
        bool seen = false;
        foreach (double f in new[] { 0.03, 0.28, 0.53, 0.78 })   // quattro frecce equidistanti
            seen |= LnDrawDirectionArrow(kk, (int)(n * f) % n, W, H, false);
        if (!seen)
        {
            // con lo zoom nessuna freccia è in vista: se ne aggiunge una nel tratto visibile, il più vicino possibile al centro
            var cand = new List<(int I, double D)>();
            for (int i = 0; i < n; i++)
            {
                var q = LnToScreen(_lnCx[i], _lnCy[i]);
                if (q.X < 0 || q.X > W || q.Y < 0 || q.Y > H) continue;
                cand.Add((i, (q.X - W / 2) * (q.X - W / 2) + (q.Y - H / 2) * (q.Y - H / 2)));
            }
            foreach (var (i, _) in cand.OrderBy(c => c.D).Take(60))
                if (LnDrawDirectionArrow(kk, i, W, H, true)) break;
        }
        var c0 = LnToScreen(_lnCx[0], _lnCy[0]); var t0 = LnScreenTangent(0);
        double along = 8 * kk, across = LnTrackHalfPx() * 2 + 8;
        var flag = new Rectangle { Width = along, Height = across, Fill = CheckerBrush(), Stroke = Brushes.Black, StrokeThickness = 0.8, IsHitTestVisible = false };
        flag.RenderTransform = new RotateTransform(Math.Atan2(t0.Y, t0.X) * 180 / Math.PI, along / 2, across / 2);
        Canvas.SetLeft(flag, c0.X - along / 2); Canvas.SetTop(flag, c0.Y - across / 2);
        LinesCanvas.Children.Add(flag);
    }

    // Freccia curva che segue la pista per circa 90 px, a lato del nastro; il lato è quello lontano dal centro del circuito
    // Ritorna true se la freccia è (almeno in parte) visibile; con onlyIfInside la disegna solo se sta tutta nel riquadro.
    private bool LnDrawDirectionArrow(double kk, int i0, double W, double H, bool onlyIfInside)
    {
        int n = _lnCx.Length;
        double cx = 0, cy = 0;
        for (int i = 0; i < n; i++) { var q = LnToScreen(_lnCx[i], _lnCy[i]); cx += q.X; cy += q.Y; }
        cx /= n; cy /= n;
        var s0 = LnToScreen(_lnCx[i0], _lnCy[i0]); var t0 = LnScreenTangent(i0);
        var n0 = new Vector(-t0.Y, t0.X);
        double side = ((s0.X + n0.X) - cx) * ((s0.X + n0.X) - cx) + ((s0.Y + n0.Y) - cy) * ((s0.Y + n0.Y) - cy)
                    > ((s0.X - n0.X) - cx) * ((s0.X - n0.X) - cx) + ((s0.Y - n0.Y) - cy) * ((s0.Y - n0.Y) - cy) ? 1 : -1;
        double off = LnTrackHalfPx() + 16 * kk, want = 90 * kk, len = 0;
        var pts = new List<Point>();
        Point? prev = null;
        for (int k = 0; k < n && len < want; k++)
        {
            // fra un vertice e il successivo si interpola (passi di pochi pixel): con lo zoom i vertici sono lontani a schermo
            int i = (i0 + k) % n, i2 = (i + 1) % n;
            Point ca = LnToScreen(_lnCx[i], _lnCy[i]), cb = LnToScreen(_lnCx[i2], _lnCy[i2]);
            Vector ta = LnScreenTangent(i), tb = LnScreenTangent(i2);
            int sub = Math.Clamp((int)Math.Ceiling((cb - ca).Length / 5.0), 1, 400);
            for (int q = 0; q < sub && len < want; q++)
            {
                double u = (double)q / sub;
                var c = ca + (cb - ca) * u; var t = ta * (1 - u) + tb * u;
                if (t.Length < 1e-9) t = ta; t.Normalize();
                var p = new Point(c.X - t.Y * off * side, c.Y + t.X * off * side);
                if (prev != null) len += (p - prev.Value).Length;
                pts.Add(p); prev = p;
            }
        }
        if (pts.Count < 3 || len < 30 * kk) return false;
        int inside = pts.Count(q => q.X >= 0 && q.X <= W && q.Y >= 0 && q.Y <= H);
        if (onlyIfInside && inside < pts.Count) return false;
        bool visible = inside > 0;
        // punta: triangolo orientato come l'ultimo tratto; il fusto si ferma alla base della punta
        var tip = pts[^1];
        var dir = tip - pts[^2]; for (int j = pts.Count - 3; j >= 0 && dir.Length < 6 * kk; j--) dir = tip - pts[j];
        dir.Normalize();
        double head = 16 * kk, half = 9 * kk;
        var baseC = tip - dir * head; var nrm = new Vector(-dir.Y, dir.X);
        while (pts.Count > 2 && (pts[^1] - tip).Length < head) pts.RemoveAt(pts.Count - 1);
        pts.Add(baseC);
        var shaft = new StreamGeometry();
        using (var ctx = shaft.Open()) { ctx.BeginFigure(pts[0], false, false); ctx.PolyLineTo(pts.Skip(1).ToList(), true, true); }
        shaft.Freeze();
        var headGeo = new StreamGeometry();
        using (var ctx = headGeo.Open())
        {
            ctx.BeginFigure(tip, true, true);
            ctx.PolyLineTo(new[] { baseC + nrm * half, baseC - dir * (3 * kk), baseC - nrm * half }, true, true);
        }
        headGeo.Freeze();
        var col = new SolidColorBrush(Color.FromRgb(214, 40, 40));   // rosso
        var sh = new SolidColorBrush(Color.FromArgb(110, 0, 0, 0));
        var so = new TranslateTransform(1.5 * kk, 2 * kk);
        double w = 5 * kk;
        LinesCanvas.Children.Add(new Path { Data = shaft, Stroke = sh, StrokeThickness = w, StrokeStartLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, RenderTransform = so, IsHitTestVisible = false });
        LinesCanvas.Children.Add(new Path { Data = headGeo, Fill = sh, RenderTransform = so, IsHitTestVisible = false });
        LinesCanvas.Children.Add(new Path { Data = shaft, Stroke = col, StrokeThickness = w, StrokeStartLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false });
        LinesCanvas.Children.Add(new Path { Data = headGeo, Fill = col, IsHitTestVisible = false });
        return visible;
    }

    // Numeri delle curve: pallino arancione fuori dalla pista (lato esterno della curva) con "T<n>"
    private void LnDrawCornerBadges(double W, double H)
    {
        var corners = LnCorners();
        double kk = Math.Max(_lnK, 0.8), size = 24 * kk, dist = LnTrackHalfPx() + size * 0.75;
        for (int c = 0; c < corners.Count; c++)
        {
            var (apex, sign) = corners[c];
            var sp = LnToScreen(_lnCx[apex], _lnCy[apex]);
            double ox = -sign * _lnNx[apex], oy = -sign * _lnNy[apex];      // verso l'esterno della curva (mondo, Y su)
            double x = sp.X + ox * dist, y = sp.Y - oy * dist;
            if (x < -size || x > W + size || y < -size || y > H + size) continue;
            var badge = new Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = new SolidColorBrush(Color.FromRgb(247, 148, 29)),
                IsHitTestVisible = false,
                Child = new TextBlock { Text = "T" + (c + 1), FontSize = 10.5 * kk, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(30, 30, 32)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            Canvas.SetLeft(badge, x - size / 2); Canvas.SetTop(badge, y - size / 2);
            LinesCanvas.Children.Add(badge);
        }
    }

    private void LnMessage(double w, double top, string text)
    {
        var tb = new TextBlock { Text = text, FontSize = 13, Foreground = new SolidColorBrush(Color.FromRgb(50, 50, 56)), TextWrapping = TextWrapping.Wrap, MaxWidth = Math.Max(200, w - 40), IsHitTestVisible = false };
        Canvas.SetLeft(tb, 20); Canvas.SetTop(tb, top > 60 ? top / 2 - 10 : 30);
        LinesCanvas.Children.Add(tb);
    }

    // Posiziona i pallini alla distanza indicata dal cursore (frazione del giro più lungo)
    private void UpdateLinesCursor()
    {
        if (_lnDots.Count == 0 || _hoverEntries.Count == 0) return;
        double dist = _lnCursorDist;
        var sb = new System.Text.StringBuilder($"{dist:F0} m");
        _monCursor.Clear(); _monCursor.Add(($"{dist:F0} m", -1));
        for (int gi = 0; gi < _lnDots.Count && gi < _hoverEntries.Count; gi++)
        {
            var pts = _hoverEntries[gi].Points;
            int ci = IndexAtX(pts, _hoverSelX, dist);
            if (ci < 0 || gi >= _lnTraj.Count) continue;
            // punto della traiettoria con campione più vicino a ci
            var ix = _lnTrajIdx[gi]; int lo = 0, hi = ix.Count - 1;
            while (hi - lo > 1) { int mid = (lo + hi) / 2; if (ix[mid] < ci) lo = mid; else hi = mid; }
            int k = (ix.Count > 0 && Math.Abs(ix[lo] - ci) <= Math.Abs(ix[hi] - ci)) ? lo : hi;
            var sp = LnToScreen(_lnTraj[gi][k].X, _lnTraj[gi][k].Y);
            Canvas.SetLeft(_lnDots[gi], sp.X - _lnDots[gi].Width / 2); Canvas.SetTop(_lnDots[gi], sp.Y - _lnDots[gi].Height / 2);
            string tag = _hoverEntries[gi].Label; int s = tag.IndexOf(' '); if (s > 0) tag = tag[..s];
            double pc = pts.Max(q => q.Throttle) > 1.5 ? 1.0 : 100.0;   // scala dei dati 0..100 o 0..1 -> percentuale
            sb.Append($"\n{tag}  {pts[ci].Speed:F0} km/h  T {pts[ci].Throttle * pc:F0}%  B {pts[ci].Brake * pc:F0}%  {pts[ci].Time:F2} s");
            _monCursor.Add(($"{tag} {pts[ci].Speed:F0}km/h T{pts[ci].Throttle * pc:F0} B{pts[ci].Brake * pc:F0} {pts[ci].Time:F2}s", gi));
        }
        if (_lnCursorText != null) _lnCursorText.Text = sb.ToString();
        RenderMonitor();   // cursore e valori sul monitor
    }

    // ---------- Zoom / pan ----------

    private void LinesCanvas_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_lnS <= 0) return;
        var m = e.GetPosition(LinesCanvas);
        double wx = (m.X - _lnOx) / _lnS, wy = (_lnOy - m.Y) / _lnS;
        double f = e.Delta > 0 ? 1.25 : 1 / 1.25;
        // Non si va oltre la vista iniziale (circuito intero): arrivati lì si ricentra
        double ns = Math.Clamp(_lnS * f, _lnFitS, _lnFitS * 80);
        if (ns <= _lnFitS * 1.0001) { _lnFit = true; DrawLines(); return; }
        _lnS = ns;
        _lnOx = m.X - wx * _lnS; _lnOy = m.Y + wy * _lnS;
        DrawLines();
    }

    private void LinesCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { _lnFit = true; DrawLines(); return; }
        _lnPan = true; _lnPanStart = e.GetPosition(LinesCanvas); _lnPanOx = _lnOx; _lnPanOy = _lnOy;
        LinesCanvas.CaptureMouse();
    }

    private void LinesCanvas_MouseLeave(object sender, MouseEventArgs e) => HideLinesHover();

    private void HideLinesHover()
    {
        if (_lnHoverRing != null) _lnHoverRing.Visibility = Visibility.Collapsed;
        if (_lnHoverBox != null) _lnHoverBox.Visibility = Visibility.Collapsed;
    }

    // Passando sulla traiettoria: dati dei due giri alla distanza del punto più vicino e, con due giri, il distacco
    private void LinesHover(Point m)
    {
        if (_lnHoverRing == null || _lnHoverBox == null || _lnHoverText == null || _lnTraj.Count == 0 || _hoverEntries.Count == 0) return;
        if (_lnColorBy == "none") { HideLinesHover(); return; }   // senza traiettorie non c'è niente da agganciare
        double rad = Math.Max(14, _lnLineW / 2 + 4);   // con lo zoom la linea è larga quanto una vettura: si aggancia su tutta la sua larghezza
        double best = rad * rad; int bg = -1, bk = -1;
        for (int gi = 0; gi < _lnTraj.Count && gi < _hoverEntries.Count; gi++)
        {
            var t = _lnTraj[gi];
            for (int k = 0; k < t.Count; k++)
            {
                double dx = _lnOx + t[k].X * _lnS - m.X, dy = _lnOy - t[k].Y * _lnS - m.Y;
                double d2 = dx * dx + dy * dy;
                if (d2 < best) { best = d2; bg = gi; bk = k; }
            }
        }
        if (bg < 0) { HideLinesHover(); return; }

        var pts0 = _hoverEntries[bg].Points;
        double dist = pts0[_lnTrajIdx[bg][bk]].Distance;
        var sb = new System.Text.StringBuilder($"{dist:F0} m");
        var tm = new double[_hoverEntries.Count];
        for (int gi = 0; gi < _hoverEntries.Count && gi < 2; gi++)
        {
            var pts = _hoverEntries[gi].Points;
            int ci = IndexAtX(pts, _hoverSelX, dist);
            if (ci < 0) continue;
            var p = pts[ci]; tm[gi] = p.Time;
            double pc = gi < _lnPct.Length ? _lnPct[gi] : 100.0;
            string tag = _hoverEntries[gi].Label; int s = tag.IndexOf(' '); if (s > 0) tag = tag[..s];
            sb.Append($"\n{(gi == bg ? "▶ " : "   ")}{tag}  {p.Speed:F0} km/h  G{p.Gear}  T {p.Throttle * pc:F0}%  B {p.Brake * pc:F0}%  {p.Time:F2} s");
        }
        if (_hoverEntries.Count >= 2)
        {
            string a = _hoverEntries[0].Label, b = _hoverEntries[1].Label;
            int sa = a.IndexOf(' '), sb2 = b.IndexOf(' ');
            sb.Append($"\n   {(sb2 > 0 ? b[..sb2] : b)} vs {(sa > 0 ? a[..sa] : a)}: {tm[1] - tm[0]:+0.000;-0.000} s");
        }
        _lnHoverText.Text = sb.ToString();

        var sp = LnToScreen(_lnTraj[bg][bk].X, _lnTraj[bg][bk].Y);
        Canvas.SetLeft(_lnHoverRing, sp.X - 9); Canvas.SetTop(_lnHoverRing, sp.Y - 9);
        _lnHoverRing.Visibility = Visibility.Visible;
        _lnHoverBox.Visibility = Visibility.Visible;
        _lnHoverBox.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double bw = _lnHoverBox.DesiredSize.Width, bh = _lnHoverBox.DesiredSize.Height;
        double bx = sp.X + 16, by = sp.Y + 16;
        if (bx + bw > LinesCanvas.ActualWidth - 4) bx = sp.X - 16 - bw;
        if (by + bh > LinesCanvas.ActualHeight - 4) by = sp.Y - 16 - bh;
        Canvas.SetLeft(_lnHoverBox, Math.Max(4, bx)); Canvas.SetTop(_lnHoverBox, Math.Max(4, by));
    }

    private void LinesCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_lnPan) { LinesHover(e.GetPosition(LinesCanvas)); return; }
        HideLinesHover();
        var p = e.GetPosition(LinesCanvas);
        _lnOx = _lnPanOx + (p.X - _lnPanStart.X); _lnOy = _lnPanOy + (p.Y - _lnPanStart.Y);
        DrawLines();
    }

    private void LinesCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_lnPan) return;
        _lnPan = false; LinesCanvas.ReleaseMouseCapture();

        // Un clic (senza trascinare) sposta il cursore sul punto di traiettoria più vicino
        var up = e.GetPosition(LinesCanvas);
        if (Math.Abs(up.X - _lnPanStart.X) > 4 || Math.Abs(up.Y - _lnPanStart.Y) > 4) return;
        if (_lnTraj.Count == 0 || _hoverEntries.Count == 0) return;
        double best = 40 * 40; int bg = -1, bk = -1;
        for (int gi = 0; gi < _lnTraj.Count && gi < _hoverEntries.Count; gi++)
        {
            var t = _lnTraj[gi];
            for (int k = 0; k < t.Count; k++)
            {
                double dx = _lnOx + t[k].X * _lnS - up.X, dy = _lnOy - t[k].Y * _lnS - up.Y;
                double d2 = dx * dx + dy * dy;
                if (d2 < best) { best = d2; bg = gi; bk = k; }
            }
        }
        if (bg < 0) return;
        _lnCursorDist = _hoverEntries[bg].Points[_lnTrajIdx[bg][bk]].Distance;
        _lnSetting = true;
        CursorSlider.Value = Math.Clamp((_lnCursorDist - _lnDLo) / Math.Max(_lnDHi - _lnDLo, 1e-6), 0, 1) * 1000.0;
        _lnSetting = false;
        UpdateLinesCursor();
    }
}
