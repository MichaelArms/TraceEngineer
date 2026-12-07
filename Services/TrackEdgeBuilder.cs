using System.Globalization;
using DuckDB.NET.Data;

namespace TraceEngineer.Services;

// Ricostruisce i bordi della pista da una sessione e li unisce a quelli già archiviati per il circuito.
//
// Dati usati (tutti a ~10 Hz, stesse righe): GPS Latitude/Longitude, "Track Edge" e "Path Lateral".
// "Track Edge" = distanza tra il percorso centrale e il bordo pista dal lato in cui si trova l'auto;
// "Path Lateral" = posizione laterale dell'auto rispetto allo stesso percorso centrale.
// Quindi il bordo sta a (Track Edge - Path Lateral) dall'auto, nella direzione laterale.
//
// I bordi sono espressi come scostamento (in metri) dai vertici del profilo archiviato del circuito,
// lungo la normale sinistra rispetto al senso di marcia: sinistra positivo, destra negativo.
public static class TrackEdgeBuilder
{
    private const double MetersPerDegree = 111195.0;   // 1 grado di latitudine (raggio medio terrestre)
    private const double MaxOutlineDist = 20.0;        // oltre questa distanza dal profilo: corsia box / fuori percorso
    private const double MaxEdgeReach = 30.0;          // |bordo - laterale| oltre questo valore: dato incoerente
    private const double MinStepMeters = 0.8;          // ~29 km/h a 10 Hz: da fermo o in corsia box i dati non descrivono la pista
    private const int MinSamplesPerVertex = 3;         // meno campioni di così in un vertice: non è affidabile
    private const double MinCorrelation = 0.3;         // sotto: segno di Path Lateral non determinabile

    private static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    // Ritorna true se ha modificato la mappa (da riscrivere su disco).
    public static bool Merge(string connStr, string sessionKey, TrackMapData map)
    {
        try
        {
            int m = map.Xs.Length;
            if (m < 50 || map.Ys.Length != m) return false;
            if (map.MergedSessions.Contains(sessionKey))
            {
                AppLog.Info($"[TrackEdges] session '{sessionKey}' already merged for '{map.TrackName}'");
                return false;
            }

            var lat = ReadColumn(connStr, "GPS Latitude");
            var lon = ReadColumn(connStr, "GPS Longitude");
            var edge = ReadColumn(connStr, "Track Edge");
            var pl = ReadColumn(connStr, "Path Lateral");
            if (lat == null || lon == null || edge == null || pl == null)
            {
                AppLog.Info("[TrackEdges] skipped: GPS / Track Edge / Path Lateral tables not all available");
                return false;
            }
            int n = lat.Length;
            if (lon.Length != n || edge.Length != n || pl.Length != n || n < 500)
            {
                AppLog.Info($"[TrackEdges] skipped: row counts differ or too few (lat {n}, lon {lon.Length}, edge {edge.Length}, lateral {pl.Length})");
                return false;
            }

            // Stessa conversione usata per il profilo archiviato (gradi -> X scalata per cos(lat))
            bool degrees = (lat.Max() - lat.Min()) < 1.0 && (lon.Max() - lon.Min()) < 1.0;
            double scale = degrees ? MetersPerDegree : 1.0;
            double k = degrees ? Math.Cos(lat.Average() * Math.PI / 180.0) : 1.0;

            // Segmenti del profilo (chiuso: l'ultimo vertice torna al primo), in metri
            var ax = new double[m]; var ay = new double[m];
            var dx = new double[m]; var dy = new double[m];
            var len2 = new double[m]; var nx = new double[m]; var ny = new double[m];
            for (int j = 0; j < m; j++)
            {
                int j2 = (j + 1) % m;
                ax[j] = map.Xs[j] * scale; ay[j] = map.Ys[j] * scale;
                dx[j] = map.Xs[j2] * scale - ax[j]; dy[j] = map.Ys[j2] * scale - ay[j];
                len2[j] = dx[j] * dx[j] + dy[j] * dy[j];
                double len = Math.Sqrt(len2[j]);
                if (len > 1e-6) { nx[j] = -dy[j] / len; ny[j] = dx[j] / len; }   // normale sinistra
            }

            // Campioni con l'auto in corsia box: la corsia ha un suo percorso centrale e falsa i bordi
            // vicino al traguardo, dove corre parallela alla pista
            var inPits = BuildPitMask(connStr, n);
            int pitSkipped = 0;

            // Per ogni campione: segmento più vicino, scostamento dal profilo e vertice di riferimento
            var oList = new List<double>(n); var vList = new List<int>(n);
            var lList = new List<double>(n); var eList = new List<double>(n);
            for (int s = 1; s < n - 1; s++)
            {
                // Spostamento per campione (tra il precedente e il successivo): scarta auto ferma o lenta
                double stepX = (lon[s + 1] - lon[s - 1]) * k * scale, stepY = (lat[s + 1] - lat[s - 1]) * scale;
                if (Math.Sqrt(stepX * stepX + stepY * stepY) / 2.0 < MinStepMeters) continue;
                if (inPits != null && inPits[s]) { pitSkipped++; continue; }

                double e = edge[s], l = pl[s];
                if (double.IsNaN(e) || double.IsNaN(l) || double.IsNaN(lat[s]) || double.IsNaN(lon[s])) continue;
                if (Math.Abs(e - l) > MaxEdgeReach) continue;

                double px = lon[s] * k * scale, py = lat[s] * scale;
                double best = double.MaxValue, bt = 0, bqx = 0, bqy = 0; int bj = -1;
                for (int j = 0; j < m; j++)
                {
                    if (len2[j] < 1e-9) continue;
                    double t = ((px - ax[j]) * dx[j] + (py - ay[j]) * dy[j]) / len2[j];
                    t = t < 0 ? 0 : t > 1 ? 1 : t;
                    double qx = ax[j] + t * dx[j], qy = ay[j] + t * dy[j];
                    double d2 = (px - qx) * (px - qx) + (py - qy) * (py - qy);
                    if (d2 < best) { best = d2; bj = j; bt = t; bqx = qx; bqy = qy; }
                }
                if (bj < 0 || Math.Sqrt(best) > MaxOutlineDist) continue;

                oList.Add((px - bqx) * nx[bj] + (py - bqy) * ny[bj]);
                vList.Add(bt < 0.5 ? bj : (bj + 1) % m);
                lList.Add(l); eList.Add(e);
            }
            int used = oList.Count;
            if (used < 500)
            {
                AppLog.Info($"[TrackEdges] skipped: only {used} usable samples near the stored outline");
                return false;
            }

            // Segno di Path Lateral: in un vertice lo scostamento dal profilo vale
            // (percorso centrale) + segno * laterale. La correlazione, a vertice fissato, dà il segno.
            var sumO = new double[m]; var sumL = new double[m]; var cnt = new int[m];
            for (int i = 0; i < used; i++) { sumO[vList[i]] += oList[i]; sumL[vList[i]] += lList[i]; cnt[vList[i]]++; }
            double cov = 0, varO = 0, varL = 0;
            for (int i = 0; i < used; i++)
            {
                int v = vList[i];
                if (cnt[v] < MinSamplesPerVertex) continue;
                double dO = oList[i] - sumO[v] / cnt[v], dL = lList[i] - sumL[v] / cnt[v];
                cov += dO * dL; varO += dO * dO; varL += dL * dL;
            }
            double corr = varO > 1e-9 && varL > 1e-9 ? cov / Math.Sqrt(varO * varL) : 0;
            if (Math.Abs(corr) < MinCorrelation)
            {
                AppLog.Info($"[TrackEdges] skipped: cannot tell the side of Path Lateral (correlation {F(corr)} over {used} samples); more laps needed");
                return false;
            }
            double sl = corr > 0 ? 1.0 : -1.0;   // +1: Path Lateral positivo = lato sinistro

            // Bordo di ogni campione: stesso lato del segno di Track Edge
            var left = new List<double>[m]; var right = new List<double>[m];
            for (int i = 0; i < used; i++)
            {
                double off = oList[i] + sl * (eList[i] - lList[i]);
                int v = vList[i];
                if (eList[i] * sl > 0) (left[v] ??= new List<double>()).Add(off);
                else (right[v] ??= new List<double>()).Add(off);
            }

            if (map.Lefts.Length != m || map.Rights.Length != m || map.LeftN.Length != m || map.RightN.Length != m)
            {
                map.Lefts = new double[m]; map.Rights = new double[m];
                map.LeftN = new int[m]; map.RightN = new int[m];
            }
            int newL = 0, newR = 0;
            for (int v = 0; v < m; v++)
            {
                if (left[v] != null && left[v]!.Count >= MinSamplesPerVertex)
                { Blend(map.Lefts, map.LeftN, v, Median(left[v]!), left[v]!.Count); newL++; }
                if (right[v] != null && right[v]!.Count >= MinSamplesPerVertex)
                { Blend(map.Rights, map.RightN, v, Median(right[v]!), right[v]!.Count); newR++; }
            }
            map.MergedSessions.Add(sessionKey);
            if (map.MergedSessions.Count > 200) map.MergedSessions.RemoveAt(0);

            // Riepilogo nel log: copertura e larghezza (sinistra - destra) dove si hanno entrambi i lati
            var widths = new List<double>();
            for (int v = 0; v < m; v++)
                if (map.LeftN[v] > 0 && map.RightN[v] > 0) widths.Add(map.Lefts[v] - map.Rights[v]);
            widths.Sort();
            string wTxt = widths.Count > 0
                ? $"width p5={F(widths[(int)(0.05 * (widths.Count - 1))])} median={F(widths[widths.Count / 2])} p95={F(widths[(int)(0.95 * (widths.Count - 1))])} m over {widths.Count} vertices"
                : "no vertex with both sides yet";
            AppLog.Info($"[TrackEdges] '{map.TrackName}': {used}/{n} samples used ({pitSkipped} skipped in pit lane), Path Lateral positive = {(sl > 0 ? "left" : "right")} (corr {F(corr)}), " +
                        $"vertices updated left {newL} / right {newR} of {m}, total coverage left {map.LeftN.Count(c => c > 0)} / right {map.RightN.Count(c => c > 0)}; {wTxt}");
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Track edges could not be built", ex);
            return false;
        }
    }

    // Maschera (per riga a 10 Hz) dei campioni in corsia box, dalla tabella a eventi "In Pits" (ts, value).
    // La riga s si porta sulla timeline di GPS Time (stessa scala del ts degli eventi) per indice proporzionale.
    // Ritorna null se la tabella manca: in quel caso nessun filtro.
    private static bool[]? BuildPitMask(string connStr, int n)
    {
        try
        {
            var gps = ReadColumn(connStr, "GPS Time");
            if (gps == null || gps.Length < 2 || n < 2) return null;

            var evTs = new List<double>(); var evVal = new List<double>();
            using (var conn = new DuckDBConnection(connStr))
            {
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT ts, value FROM \"In Pits\" ORDER BY ts";
                using var r = cmd.ExecuteReader();
                while (r.Read()) { evTs.Add(Convert.ToDouble(r.GetValue(0))); evVal.Add(Convert.ToDouble(r.GetValue(1))); }
            }
            if (evTs.Count == 0) return null;

            // Stato prima del primo evento: l'opposto di quello che l'evento imposta
            bool inPits = evVal[0] == 0;
            var mask = new bool[n];
            int e = 0;
            for (int s = 0; s < n; s++)
            {
                double t = gps[(int)((long)s * (gps.Length - 1) / (n - 1))];
                while (e < evTs.Count && evTs[e] <= t) { inPits = evVal[e] != 0; e++; }
                mask[s] = inPits;
            }
            AppLog.Info($"[TrackEdges] In Pits: {evTs.Count} events (values {string.Join(",", evVal.Distinct())}), {mask.Count(b => b)} of {n} samples in the pit lane");
            return mask;
        }
        catch (Exception ex)
        {
            AppLog.Info("[TrackEdges] In Pits table not available: no pit lane filter", ex);
            return null;
        }
    }

    // Media pesata col numero di campioni già accumulati
    private static void Blend(double[] values, int[] counts, int v, double median, int n)
    {
        double w0 = counts[v];
        values[v] = (values[v] * w0 + median * n) / (w0 + n);
        counts[v] = (int)(w0 + n);
    }

    private static double Median(List<double> l)
    {
        l.Sort();
        int c = l.Count;
        return c % 2 == 1 ? l[c / 2] : 0.5 * (l[c / 2 - 1] + l[c / 2]);
    }

    private static double[]? ReadColumn(string connStr, string table)
    {
        try
        {
            using var conn = new DuckDBConnection(connStr);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT value FROM \"{table}\" ORDER BY rowid";
            using var r = cmd.ExecuteReader();
            var list = new List<double>();
            while (r.Read()) list.Add(r.IsDBNull(0) ? double.NaN : Convert.ToDouble(r.GetValue(0)));
            return list.Count > 0 ? list.ToArray() : null;
        }
        catch (Exception ex)
        {
            AppLog.Info($"[TrackEdges] table not available: {table}", ex);
            return null;
        }
    }
}
