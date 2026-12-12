using System.IO;
using System.Text.Json;

namespace TraceEngineer.Services;

// Mappa di un circuito: punti GPS grezzi già campionati (~600), ruotati in modo che partano dal traguardo
public class TrackMapData
{
    // Versione del metodo con cui è stato scelto il profilo. 2 = giro tipico (mediana); i file
    // precedenti usavano il giro più lungo, che poteva includere la corsia box, e vengono sostituiti.
    public const int CurrentVersion = 2;
    public int Version { get; set; }

    public string TrackName { get; set; } = "";
    public double LengthMeters { get; set; }
    public double[] Xs { get; set; } = Array.Empty<double>();
    public double[] Ys { get; set; } = Array.Empty<double>();
    public string SavedAtIso { get; set; } = "";

    // Bordi pista (opzionali), uno per vertice del profilo: scostamento in metri dal vertice lungo la normale
    // sinistra rispetto al senso di marcia (sinistra positivo, destra negativo) e numero di campioni accumulati.
    // Dove il numero di campioni è 0 il bordo non è noto.
    public double[] Lefts { get; set; } = Array.Empty<double>();
    public double[] Rights { get; set; } = Array.Empty<double>();
    public int[] LeftN { get; set; } = Array.Empty<int>();
    public int[] RightN { get; set; } = Array.Empty<int>();
    public List<string> MergedSessions { get; set; } = new();   // sessioni già unite (evita di contarle due volte)
}

// Archivio delle mappe dei circuiti in %APPDATA%\TraceEngineer\TrackMaps (un file per circuito).
// Serve a mostrare la mappa anche quando si analizzano giri salvati senza caricare una sessione.
// Ogni errore viene registrato nel log e non blocca mai l'app: senza file si torna a "nessuna mappa".
public class TrackMapStore
{
    public static string StoreDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                     "TraceEngineer", "TrackMaps");

    private static string PathFor(string trackName) =>
        Path.Combine(StoreDirectory, SavedLapStore.NormalizeTrack(trackName) + ".json");

    private static TrackMapData? ReadFile(string path)
    {
        try
        {
            var d = JsonSerializer.Deserialize<TrackMapData>(File.ReadAllText(path));
            return d != null && d.Xs.Length >= 2 && d.Xs.Length == d.Ys.Length ? d : null;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Track map skipped (unreadable): {Path.GetFileName(path)}", ex);
            return null;
        }
    }

    // Cerca la mappa del circuito: prima il file con lo stesso nome normalizzato,
    // poi (varianti del nome) qualunque mappa archiviata per lo stesso circuito.
    public TrackMapData? Load(string trackName)
    {
        if (SavedLapStore.NormalizeTrack(trackName).Length == 0 || !Directory.Exists(StoreDirectory)) return null;

        string exact = PathFor(trackName);
        if (File.Exists(exact))
        {
            var d = ReadFile(exact);
            if (d != null) return d;
        }

        foreach (var f in Directory.GetFiles(StoreDirectory, "*.json"))
        {
            var d = ReadFile(f);
            if (d != null && SavedLapStore.SameTrack(trackName, d.TrackName)) return d;
        }
        return null;
    }

    // Unisce i bordi pista ricavati da una sessione a quelli archiviati per il circuito.
    // Va chiamato dopo SaveIfBetter, così il profilo di riferimento è quello archiviato. Mai bloccante.
    public bool MergeEdges(string trackName, string sessionFile)
    {
        try
        {
            var data = Load(trackName);
            if (data == null) return false;
            if (!TrackEdgeBuilder.Merge($"Data Source={sessionFile}", Path.GetFileName(sessionFile), data)) return false;

            Directory.CreateDirectory(StoreDirectory);
            File.WriteAllText(PathFor(data.TrackName), JsonSerializer.Serialize(data));
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Track edges could not be stored for '{trackName}'", ex);
            return false;
        }
    }

    // Salva la mappa se per il circuito non ce n'è una, oppure se la nuova è più lunga di almeno lo 0,5%
    // (così non resta una mappa ricavata da un giro incompleto). Ritorna true se ha scritto il file.
    // Difetti del profilo: punte (inversioni di direzione fra vertici vicini) e piccoli anelli (auto-intersezioni su meno
    // di 80 m), tipici di un testacoda finito nel giro usato. Un profilo pulito ne ha 0. Gli anelli lunghi non contano:
    // possono essere incroci veri (circuiti a otto).
    public static int OutlineDefects(IReadOnlyList<(double X, double Y)> pts)
    {
        int n = pts.Count;
        if (n < 20) return 0;
        double rx = pts.Max(p => p.X) - pts.Min(p => p.X), ry = pts.Max(p => p.Y) - pts.Min(p => p.Y);
        double sc = (rx < 1.0 && ry < 1.0) ? 111195.0 : 1.0;
        double X(int i) => pts[i].X * sc;
        double Y(int i) => pts[i].Y * sc;
        int defects = 0;
        for (int i = 0; i < n; i++)
        {
            int a = (i + n - 1) % n, c = (i + 1) % n;
            double ux = X(i) - X(a), uy = Y(i) - Y(a), vx = X(c) - X(i), vy = Y(c) - Y(i);
            double lu = Math.Sqrt(ux * ux + uy * uy), lv = Math.Sqrt(vx * vx + vy * vy);
            if (lu < 0.3 || lv < 0.3) continue;
            if ((ux * vx + uy * vy) / (lu * lv) < -0.2) defects++;
        }
        static bool Cross(double ax, double ay, double bx, double by, double cx, double cy, double dx, double dy)
        {
            double d1 = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax), d2 = (bx - ax) * (dy - ay) - (by - ay) * (dx - ax);
            double d3 = (dx - cx) * (ay - cy) - (dy - cy) * (ax - cx), d4 = (dx - cx) * (by - cy) - (dy - cy) * (bx - cx);
            return d1 * d2 < 0 && d3 * d4 < 0;
        }
        for (int i = 0; i < n; i++)
        {
            int b = (i + 1) % n;
            double loopLen = 0;
            for (int j = i + 2; j < n && j - i < n / 2; j++)
            {
                loopLen += Math.Sqrt((X(j) - X(j - 1)) * (X(j) - X(j - 1)) + (Y(j) - Y(j - 1)) * (Y(j) - Y(j - 1)));
                if (loopLen > 80) break;
                if (i == 0 && j == n - 1) continue;
                if (Cross(X(i), Y(i), X(b), Y(b), X(j), Y(j), X((j + 1) % n), Y((j + 1) % n))) { defects++; break; }
            }
        }
        return defects;
    }

    // Sostituisce senza condizioni il profilo del circuito (bordi e sessioni unite si azzerano: vanno ricostruiti con MergeEdges).
    // Serve alla ricostruzione manuale da un giro pulito, quando il profilo archiviato è difettoso.
    public bool Replace(string trackName, double lengthMeters, IReadOnlyList<(double X, double Y)> points)
    {
        try
        {
            if (SavedLapStore.NormalizeTrack(trackName).Length == 0 || points.Count < 50) return false;
            Directory.CreateDirectory(StoreDirectory);
            var data = new TrackMapData
            {
                Version = TrackMapData.CurrentVersion,
                TrackName = trackName,
                LengthMeters = lengthMeters,
                Xs = points.Select(p => p.X).ToArray(),
                Ys = points.Select(p => p.Y).ToArray(),
                SavedAtIso = DateTime.UtcNow.ToString("o")
            };
            File.WriteAllText(PathFor(trackName), JsonSerializer.Serialize(data));
            AppLog.Info($"Track map rebuilt for '{trackName}': {points.Count} points, {lengthMeters:0} m");
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Track map could not be rebuilt for '{trackName}'", ex);
            return false;
        }
    }

    public bool SaveIfBetter(string trackName, double lengthMeters, IReadOnlyList<(double X, double Y)> points)
    {
        try
        {
            if (SavedLapStore.NormalizeTrack(trackName).Length == 0 || points.Count < 50) return false;

            string path = PathFor(trackName);
            var existing = File.Exists(path) ? ReadFile(path) : null;
            if (existing != null && existing.Version >= TrackMapData.CurrentVersion)
            {
                // Un profilo pulito sostituisce uno difettoso (es. con un testacoda); uno difettoso non sostituisce mai uno pulito
                int oldDefects = OutlineDefects(existing.Xs.Zip(existing.Ys, (x, y) => (X: x, Y: y)).ToList());
                int newDefects = OutlineDefects(points);
                bool cleaner = oldDefects > 0 && newDefects == 0;
                if (!cleaner && (lengthMeters <= existing.LengthMeters * 1.005 || (newDefects > 0 && oldDefects == 0))) return false;
                if (cleaner) AppLog.Info($"Track map of '{trackName}' replaced: the stored outline had {oldDefects} defect(s) (spin or spike), the new one is clean");
            }

            Directory.CreateDirectory(StoreDirectory);
            var data = new TrackMapData
            {
                Version = TrackMapData.CurrentVersion,
                TrackName = trackName,
                LengthMeters = lengthMeters,
                Xs = points.Select(p => p.X).ToArray(),
                Ys = points.Select(p => p.Y).ToArray(),
                SavedAtIso = DateTime.UtcNow.ToString("o")
            };
            File.WriteAllText(path, JsonSerializer.Serialize(data));
            AppLog.Info($"Track map stored for '{trackName}': {points.Count} points, {lengthMeters:0} m");
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Track map could not be stored for '{trackName}'", ex);
            return false;
        }
    }
}
