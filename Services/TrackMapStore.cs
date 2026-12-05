using System.IO;
using System.Text.Json;

namespace TraceEngineer.Services;

// Mappa di un circuito: punti GPS grezzi già campionati (~600), ruotati in modo che partano dal traguardo
public class TrackMapData
{
    public string TrackName { get; set; } = "";
    public double LengthMeters { get; set; }
    public double[] Xs { get; set; } = Array.Empty<double>();
    public double[] Ys { get; set; } = Array.Empty<double>();
    public string SavedAtIso { get; set; } = "";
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

    // Salva la mappa se per il circuito non ce n'è una, oppure se la nuova è più lunga di almeno lo 0,5%
    // (così non resta una mappa ricavata da un giro incompleto). Ritorna true se ha scritto il file.
    public bool SaveIfBetter(string trackName, double lengthMeters, IReadOnlyList<(double X, double Y)> points)
    {
        try
        {
            if (SavedLapStore.NormalizeTrack(trackName).Length == 0 || points.Count < 50) return false;

            string path = PathFor(trackName);
            var existing = File.Exists(path) ? ReadFile(path) : null;
            if (existing != null && lengthMeters <= existing.LengthMeters * 1.005) return false;

            Directory.CreateDirectory(StoreDirectory);
            var data = new TrackMapData
            {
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
