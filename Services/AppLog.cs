using System.Diagnostics;
using System.IO;
using System.Text;

namespace TraceEngineer.Services;

/// <summary>
/// Logger minimale su file. Scrive in %APPDATA%\TraceEngineer\TraceEngineer.log
/// (ruotato in TraceEngineer.log.old oltre i 512 KB) e replica sul debugger.
/// Non lancia mai eccezioni: il logging non deve poter rompere l'app.
/// </summary>
public static class AppLog
{
    private const long MaxBytes = 512 * 1024;
    private static readonly object Gate = new();

    public static string LogPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "TraceEngineer", "TraceEngineer.log");

    /// <summary>Condizione prevista e innocua (es. manca una tabella di canale opzionale).</summary>
    public static void Info(string context, Exception? ex = null) => Write("INFO", context, ex);

    /// <summary>Qualcosa è andato storto ma l'app prosegue (es. un giro salvato corrotto viene saltato).</summary>
    public static void Warn(string context, Exception? ex = null) => Write("WARN", context, ex);

    private static void Write(string level, string context, Exception? ex)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {context}" +
                   (ex != null ? $" -> {ex.GetType().Name}: {ex.Message}" : "");

        Debug.WriteLine(line);

        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);

                var info = new FileInfo(LogPath);
                if (info.Exists && info.Length > MaxBytes)
                    File.Move(LogPath, LogPath + ".old", overwrite: true);

                File.AppendAllText(LogPath, line + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch
        {
            // Ignorata di proposito: un logger che fallisce non deve mai influire sull'app.
        }
    }
}
