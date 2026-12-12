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
            if (existing != null && existing.Version >= TrackMapData.CurrentVersion
                && lengthMeters <= existing.LengthMeters * 1.005) return false;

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
