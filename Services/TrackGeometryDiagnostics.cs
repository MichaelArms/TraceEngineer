using System.Globalization;
using DuckDB.NET.Data;

namespace TraceEngineer.Services;

// Diagnostica (solo log) dei canali che servirebbero per ricostruire la geometria della pista:
// "Track Edge", "Path Lateral" e "SurfaceTypes". Serve a capire unità, segno e relazione tra i
// canali sui file reali prima di costruire la mappa dettagliata. Non modifica i dati caricati.
public static class TrackGeometryDiagnostics
{
    private static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    public static void Run(string connStr)
    {
        try
        {
            LogRegistry(connStr);

            var edge = ReadColumn(connStr, "Track Edge");
            var lat = ReadColumn(connStr, "Path Lateral");
            Describe("Track Edge", edge);
            Describe("Path Lateral", lat);
            if (edge != null && lat != null) Relate(edge, lat);

            LogSurfaces(connStr);
        }
        catch (Exception ex)
        {
            AppLog.Warn("Track geometry diagnostics failed", ex);
        }
    }

    // Voci di channelsList che riguardano bordi, laterale, superfici e distanza
    private static void LogRegistry(string connStr)
    {
        try
        {
            using var conn = new DuckDBConnection(connStr);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT channelName, frequency, unit FROM channelsList " +
                              "WHERE channelName ILIKE '%edge%' OR channelName ILIKE '%lateral%' " +
                              "OR channelName ILIKE '%surface%' OR channelName ILIKE '%dist%'";
            using var r = cmd.ExecuteReader();
            while (r.Read())
                AppLog.Info($"[TrackGeometry] channelsList: '{r.GetValue(0)}' frequency={r.GetValue(1)} unit='{r.GetValue(2)}'");
        }
        catch (Exception ex)
        {
            AppLog.Info("[TrackGeometry] channelsList lookup failed", ex);
        }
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
            while (r.Read()) list.Add(Convert.ToDouble(r.GetValue(0)));
            return list.Count > 0 ? list.ToArray() : null;
        }
        catch (Exception ex)
        {
            AppLog.Info($"[TrackGeometry] table not available: {table}", ex);
            return null;
        }
    }

    private static double Percentile(double[] sorted, double p)
    {
        if (sorted.Length == 0) return 0;
        double pos = p * (sorted.Length - 1);
        int i0 = (int)Math.Floor(pos), i1 = Math.Min(sorted.Length - 1, i0 + 1);
        return sorted[i0] + (sorted[i1] - sorted[i0]) * (pos - i0);
    }

    private static void Describe(string name, double[]? v)
    {
        if (v == null) { AppLog.Info($"[TrackGeometry] {name}: table missing or empty"); return; }
        var s = (double[])v.Clone();
        Array.Sort(s);
        int neg = v.Count(x => x < 0);
        AppLog.Info($"[TrackGeometry] {name}: {v.Length} samples, min={F(s[0])} p5={F(Percentile(s, 0.05))} " +
                    $"median={F(Percentile(s, 0.5))} p95={F(Percentile(s, 0.95))} max={F(s[^1])}, " +
                    $"negative={100.0 * neg / v.Length:0.#}%");
    }

    // Relazione tra Track Edge e Path Lateral (stessa frequenza: si confrontano le righe in ordine).
    // Dice se il segno concorda, se l'auto sta dentro il bordo e se il bordo cambia lato col segno.
    private static void Relate(double[] edge, double[] lat)
    {
        if (edge.Length != lat.Length)
            AppLog.Info($"[TrackGeometry] Track Edge ({edge.Length}) and Path Lateral ({lat.Length}) have different row counts: comparing the first {Math.Min(edge.Length, lat.Length)}");
        int n = Math.Min(edge.Length, lat.Length);

        int usable = 0, sameSign = 0, inside = 0, flips = 0;
        var ratios = new List<double>();
        for (int i = 0; i < n; i++)
        {
            if (i > 0 && Math.Sign(edge[i]) != 0 && Math.Sign(edge[i - 1]) != 0
                && Math.Sign(edge[i]) != Math.Sign(edge[i - 1])) flips++;

            if (Math.Abs(lat[i]) < 0.5 || Math.Abs(edge[i]) < 0.01) continue;   // vicino al centro: segno poco significativo
            usable++;
            if (Math.Sign(edge[i]) == Math.Sign(lat[i])) sameSign++;
            if (Math.Abs(lat[i]) <= Math.Abs(edge[i]) + 0.01) inside++;
            ratios.Add(Math.Abs(lat[i]) / Math.Abs(edge[i]));
        }
        ratios.Sort();
        AppLog.Info($"[TrackGeometry] Edge vs lateral over {n} rows ({usable} with |lateral| >= 0.5): " +
                    $"same sign={Pct(sameSign, usable)}, |lateral| <= |edge|={Pct(inside, usable)}, " +
                    $"median |lateral|/|edge|={(ratios.Count > 0 ? F(ratios[ratios.Count / 2]) : "n/a")}, " +
                    $"edge sign changes={flips}");

        // 12 righe campione, per leggere a occhio i valori
        var sb = new System.Text.StringBuilder("[TrackGeometry] sample rows (index: edge / lateral): ");
        for (int k = 0; k < 12; k++)
        {
            int i = (int)((long)k * (n - 1) / 11);
            sb.Append($"{i}: {F(edge[i])} / {F(lat[i])}; ");
        }
        AppLog.Info(sb.ToString());
    }

    private static string Pct(int a, int b) => b > 0 ? $"{100.0 * a / b:0.#}%" : "n/a";

    // SurfaceTypes: 4 valori per riga (una per ruota). Si loggano i valori distinti e quante volte compaiono.
    private static void LogSurfaces(string connStr)
    {
        try
        {
            using var conn = new DuckDBConnection(connStr);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT value1, value2, value3, value4 FROM \"SurfaceTypes\" ORDER BY rowid";
            using var r = cmd.ExecuteReader();
            var counts = new SortedDictionary<long, int>();
            int rows = 0;
            while (r.Read())
            {
                rows++;
                for (int k = 0; k < 4; k++)
                {
                    long val = Convert.ToInt64(r.GetValue(k));
                    counts[val] = counts.GetValueOrDefault(val) + 1;
                }
            }
            if (rows == 0) { AppLog.Info("[TrackGeometry] SurfaceTypes: empty"); return; }
            string dist = string.Join(", ", counts.Select(c => $"{c.Key} -> {100.0 * c.Value / (4.0 * rows):0.#}%"));
            AppLog.Info($"[TrackGeometry] SurfaceTypes: {rows} rows, distinct values (share of wheel samples): {dist}");
        }
        catch (Exception ex)
        {
            AppLog.Info("[TrackGeometry] SurfaceTypes not available", ex);
        }
    }
}
