using System.IO;
using DuckDB.NET.Data;
using TraceEngineer.Models;

namespace TraceEngineer.Services;

public class DuckDbTelemetryReader
{
    public TelemetrySession ReadSession(string filePath)
    {
        var session = new TelemetrySession();

        if (!File.Exists(filePath))
            throw new FileNotFoundException($"File not found: {filePath}");

        var connectionString = $"Data Source={filePath}";

        using var connection = new DuckDBConnection(connectionString);
        connection.Open();

        // DEBUG info
        var debugInfo = new System.Text.StringBuilder();
        var tablesToCheck = new[] { "GPS Time", "Ground Speed", "Steering Pos", "Engine RPM", "Throttle Pos", "Brake Pos" };

        foreach (var table in tablesToCheck)
        {
            using var cmdCount = connection.CreateCommand();
            cmdCount.CommandText = $"SELECT COUNT(*) FROM \"{table}\"";
            var count = Convert.ToInt64(cmdCount.ExecuteScalar());
            debugInfo.AppendLine($"{table}: {count} rows");
        }

        // GPS Time
        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"SELECT value FROM ""GPS Time"" ORDER BY rowid";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                session.Points.Add(new TelemetryPoint
                {
                    Time = reader.IsDBNull(0) ? 0 : Convert.ToDouble(reader.GetValue(0))
                });
            }
        }
        debugInfo.AppendLine($"GPS Time points loaded: {session.Points.Count}");

        // Ground Speed
        var speedValues = new List<double>();
        using (var cmdSpeed = connection.CreateCommand())
        {
            cmdSpeed.CommandText = @"SELECT value FROM ""Ground Speed"" ORDER BY rowid";
            using var r = cmdSpeed.ExecuteReader();
            while (r.Read())
            {
                speedValues.Add(r.IsDBNull(0) ? 0 : Convert.ToDouble(r.GetValue(0)));
            }
        }
        for (int i = 0; i < session.Points.Count && i < speedValues.Count; i++)
            session.Points[i].Speed = speedValues[i];

        // Steering
        var steeringValues = new List<double>();
        using (var cmdSteer = connection.CreateCommand())
        {
            cmdSteer.CommandText = @"SELECT value FROM ""Steering Pos"" ORDER BY rowid";
            using var r = cmdSteer.ExecuteReader();
            while (r.Read())
            {
                steeringValues.Add(r.IsDBNull(0) ? 0 : Convert.ToDouble(r.GetValue(0)));
            }
        }
        for (int i = 0; i < session.Points.Count && i < steeringValues.Count; i++)
            session.Points[i].Steering = steeringValues[i];

        // RPM
        var rpmValues = new List<double>();
        using (var cmdRpm = connection.CreateCommand())
        {
            cmdRpm.CommandText = @"SELECT value FROM ""Engine RPM"" ORDER BY rowid";
            using var r = cmdRpm.ExecuteReader();
            while (r.Read())
            {
                rpmValues.Add(r.IsDBNull(0) ? 0 : Convert.ToDouble(r.GetValue(0)));
            }
        }
        for (int i = 0; i < session.Points.Count && i < rpmValues.Count; i++)
            session.Points[i].RPM = rpmValues[i];

        // Throttle
        using (var cmdThrottle = connection.CreateCommand())
        {
            cmdThrottle.CommandText = @"SELECT value FROM ""Throttle Pos"" ORDER BY rowid";
            using var r = cmdThrottle.ExecuteReader();
            while (r.Read())
            {
                session.ThrottleValues.Add(r.IsDBNull(0) ? 0 : Convert.ToDouble(r.GetValue(0)));
            }
        }

        // Brake
        using (var cmdBrake = connection.CreateCommand())
        {
            cmdBrake.CommandText = @"SELECT value FROM ""Brake Pos"" ORDER BY rowid";
            using var r = cmdBrake.ExecuteReader();
            while (r.Read())
            {
                session.BrakeValues.Add(r.IsDBNull(0) ? 0 : Convert.ToDouble(r.GetValue(0)));
            }
        }

        // Lap markers
        try
        {
            using var cmdLap = connection.CreateCommand();
            cmdLap.CommandText = @"SELECT ts, value FROM ""Lap"" ORDER BY ts";
            using var r = cmdLap.ExecuteReader();
            while (r.Read())
            {
                session.Laps.Add(new LapMarker
                {
                    Time = Convert.ToDouble(r.GetValue(0)),
                    LapNumber = Convert.ToInt32(r.GetValue(1))
                });
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("Lap table could not be read: no lap markers", ex);
        }

        EnrichHybridAndWear(session.Points, filePath);
        session.DebugInfo = debugInfo.ToString();
        return session;
    }

    // Numero di soste ai box: dalla tabella a eventi "In Pits" (valore != 0 = in corsia box).
    // Conta le uscite dai box precedute da un ingresso (l'uscita iniziale dal garage e il rientro finale non contano).
    // Ritorna -1 se la tabella manca.
    public int CountPitStops(string filePath)
    {
        try
        {
            if (!File.Exists(filePath)) return -1;
            using var connection = new DuckDBConnection($"Data Source={filePath}");
            connection.Open();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT value FROM \"In Pits\" ORDER BY ts";
            using var r = cmd.ExecuteReader();
            int stops = 0; bool entered = false, any = false;
            while (r.Read())
            {
                any = true;
                if (Convert.ToDouble(r.GetValue(0)) != 0) entered = true;
                else if (entered) { stops++; entered = false; }
            }
            return any ? stops : -1;
        }
        catch (Exception ex)
        {
            AppLog.Info("In Pits table not available: pit stops unknown", ex);
            return -1;
        }
    }

    public Dictionary<string, string> ReadMetadata(string filePath)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(filePath)) return result;

        try
        {
            using var connection = new DuckDBConnection($"Data Source={filePath}");
            connection.Open();

            using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT key, value FROM metadata";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var k = r.GetValue(0)?.ToString() ?? "";
                var v = r.GetValue(1)?.ToString() ?? "";
                if (!string.IsNullOrWhiteSpace(k)) result[k] = v;
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Metadata could not be read: {Path.GetFileName(filePath)}", ex);
        }

        return result;
    }

    public HashSet<string> AvailableChannels { get; } = new();

    // Unità dichiarate nel file per i canali che non normalizziamo (es. "Regen", "BrakeForce")
    public Dictionary<string, string> ChannelUnits { get; } = new();

    // Allinea un canale a frequenza inferiore sulla timeline master
    // tramite interpolazione lineare sull'indice (campionamento uniforme).
    private static double[] Align(List<double> raw, int masterCount)
    {
        var result = new double[masterCount];
        int n = raw.Count;
        if (n == 0) return result;
        if (n == 1 || masterCount == 1) { for (int i = 0; i < masterCount; i++) result[i] = raw[0]; return result; }

        for (int m = 0; m < masterCount; m++)
        {
            double f = (double)m * (n - 1) / (masterCount - 1);
            int i0 = (int)Math.Floor(f);
            int i1 = Math.Min(n - 1, i0 + 1);
            double frac = f - i0;
            result[m] = raw[i0] * (1 - frac) + raw[i1] * frac;
        }
        return result;
    }

    private static List<double>[]? ReadWheelTable(string connStr, string table, int masterCount)
    {
        try
        {
            using var conn = new DuckDBConnection(connStr);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT value1, value2, value3, value4 FROM \"{table}\" ORDER BY rowid";
            using var r = cmd.ExecuteReader();

            var cols = new[] { new List<double>(), new List<double>(), new List<double>(), new List<double>() };
            while (r.Read())
                for (int k = 0; k < 4; k++)
                    cols[k].Add(Convert.ToDouble(r.GetValue(k)));

            if (cols[0].Count == 0) return null;
            for (int k = 0; k < 4; k++)
            {
                var aligned = Align(cols[k], masterCount);
                cols[k] = new List<double>(aligned);
            }
            return cols;
        }
        catch (Exception ex)
        {
            AppLog.Info($"Optional wheel table not available: {table}", ex);
            return null;
        }
    }

    private static double[]? ReadSingleTable(string connStr, string table, int masterCount)
    {
        try
        {
            using var conn = new DuckDBConnection(connStr);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT value FROM \"{table}\" ORDER BY rowid";
            using var r = cmd.ExecuteReader();

            var raw = new List<double>();
            while (r.Read()) raw.Add(Convert.ToDouble(r.GetValue(0)));
            if (raw.Count == 0) return null;
            return Align(raw, masterCount);
        }
        catch (Exception ex)
        {
            AppLog.Info($"Optional table not available: {table}", ex);
            return null;
        }
    }

    // Arricchisce i punti master con SoC/ERS e canali per-ruota
    public void EnrichHybridAndWear(List<TelemetryPoint> points, string filePath)
    {
        if (points.Count < 2) return;
        string connStr = $"Data Source={filePath}";
        int n = points.Count;

        // Un nuovo file non deve ereditare i canali del precedente
        AvailableChannels.Clear();
        ChannelUnits.Clear();

        var soc = ReadSingleTable(connStr, "SoC", n);
        if (soc != null)
        {
            AvailableChannels.Add("SoC");
            AvailableChannels.Add("ERS");
            for (int i = 0; i < n; i++)
            {
                points[i].SoC = soc[i];
                if (i > 0)
                {
                    double dt = points[i].Time - points[i - 1].Time;
                    points[i].ErsPower = dt > 1e-9 ? -(soc[i] - soc[i - 1]) / dt : 0.0;
                }
            }
        }

        var tt = ReadWheelTable(connStr, "TyresCarcassTemp", n);
        if (tt != null)
        {
            AvailableChannels.Add("TyreTemp");
            for (int i = 0; i < n; i++)
            {
                points[i].TyreTempFL = tt[0][i]; points[i].TyreTempFR = tt[1][i];
                points[i].TyreTempRL = tt[2][i]; points[i].TyreTempRR = tt[3][i];
            }
        }

        var tw = ReadWheelTable(connStr, "Tyres Wear", n);
        if (tw != null)
        {
            AvailableChannels.Add("TyreWear");
            for (int i = 0; i < n; i++)
            {
                points[i].TyreWearFL = tw[0][i]; points[i].TyreWearFR = tw[1][i];
                points[i].TyreWearRL = tw[2][i]; points[i].TyreWearRR = tw[3][i];
            }
        }

        var bw = ReadWheelTable(connStr, "Brake Thickness", n);
        if (bw != null)
        {
            // Verifica se il canale è realmente dinamico in questa sessione
            bool dynamic = false;
            for (int i = 1; i < n && !dynamic; i++)
            {
                if (Math.Abs(bw[0][i] - bw[0][0]) > 1e-6 ||
                    Math.Abs(bw[1][i] - bw[1][0]) > 1e-6 ||
                    Math.Abs(bw[2][i] - bw[2][0]) > 1e-6 ||
                    Math.Abs(bw[3][i] - bw[3][0]) > 1e-6)
                    dynamic = true;
            }

            if (dynamic)
            {
                AvailableChannels.Add("BrakeWear");
                for (int i = 0; i < n; i++)
                {
                    points[i].BrakeWearFL = bw[0][i]; points[i].BrakeWearFR = bw[1][i];
                    points[i].BrakeWearRL = bw[2][i]; points[i].BrakeWearRR = bw[3][i];
                }
            }
            else
            {
                System.Diagnostics.Debug.WriteLine(
                    "[BrakeWear] static channel: LMU does not simulate brake wear in-session");
            }
        }

        var bt = ReadWheelTable(connStr, "Brakes Temp", n);
        if (bt != null)
        {
            bool dyn = false;
            for (int i = 1; i < n && !dyn; i++)
            {
                if (Math.Abs(bt[0][i] - bt[0][0]) > 1e-6 || Math.Abs(bt[1][i] - bt[1][0]) > 1e-6 ||
                    Math.Abs(bt[2][i] - bt[2][0]) > 1e-6 || Math.Abs(bt[3][i] - bt[3][0]) > 1e-6)
                    dyn = true;
            }

            if (dyn)
            {
                AvailableChannels.Add("BrakeTemp");
                for (int i = 0; i < n; i++)
                {
                    points[i].BrakeTempFL = bt[0][i]; points[i].BrakeTempFR = bt[1][i];
                    points[i].BrakeTempRL = bt[2][i]; points[i].BrakeTempRR = bt[3][i];
                }
                
            }
            
        }

        var tp = ReadWheelTable(connStr, "TyresPressure", n);
        if (tp != null)
        {
            AvailableChannels.Add("TyrePress");
            for (int i = 0; i < n; i++)
            {
                points[i].TyrePressFL = tp[0][i]; points[i].TyrePressFR = tp[1][i];
                points[i].TyrePressRL = tp[2][i]; points[i].TyrePressRR = tp[3][i];
            }
        } 

        var rim = ReadWheelTable(connStr, "TyresRimTemp", n);
        if (rim != null)
        {
            AvailableChannels.Add("TyreRim");
            for (int i = 0; i < n; i++)
            {
                points[i].TyreRimFL = rim[0][i]; points[i].TyreRimFR = rim[1][i];
                points[i].TyreRimRL = rim[2][i]; points[i].TyreRimRR = rim[3][i];
            }
        }

        var zIn = ReadWheelTable(connStr, "TyresTempLeft", n);
        var zCt = ReadWheelTable(connStr, "TyresTempCentre", n);
        var zOt = ReadWheelTable(connStr, "TyresTempRight", n);
        if (zIn != null && zCt != null && zOt != null)
        {
            AvailableChannels.Add("TyreZones");
            for (int i = 0; i < n; i++)
            {
                points[i].TyreInFL = zIn[0][i]; points[i].TyreInFR = zIn[1][i];
                points[i].TyreInRL = zIn[2][i]; points[i].TyreInRR = zIn[3][i];
                points[i].TyreCtFL = zCt[0][i]; points[i].TyreCtFR = zCt[1][i];
                points[i].TyreCtRL = zCt[2][i]; points[i].TyreCtRR = zCt[3][i];
                points[i].TyreOtFL = zOt[0][i]; points[i].TyreOtFR = zOt[1][i];
                points[i].TyreOtRL = zOt[2][i]; points[i].TyreOtRR = zOt[3][i];
            }
        }
        var rh = ReadWheelTable(connStr, "RideHeights", n);
        if (rh != null)
        {
            AvailableChannels.Add("RideHeight");
            double scale = RideHeightToMmScale(connStr, rh);
            for (int i = 0; i < n; i++)
            {
                points[i].RideHeightFL = rh[0][i] * scale; points[i].RideHeightFR = rh[1][i] * scale;
                points[i].RideHeightRL = rh[2][i] * scale; points[i].RideHeightRR = rh[3][i] * scale;
            }
        }

        // Accelerazioni (~10 Hz), normalizzate in g
        var gLat = ReadSingleTable(connStr, "G Force Lat", n);
        var gLong = ReadSingleTable(connStr, "G Force Long", n);
        var gVert = ReadSingleTable(connStr, "G Force Vert", n);
        if (gLat != null || gLong != null || gVert != null)
        {
            AvailableChannels.Add("GForce");
            double gScale = GForceToGScale(connStr, new[] { gLat, gLong, gVert });
            for (int i = 0; i < n; i++)
            {
                if (gLat != null) points[i].GLat = gLat[i] * gScale;
                if (gLong != null) points[i].GLong = gLong[i] * gScale;
                if (gVert != null) points[i].GVert = gVert[i] * gScale;
            }
        }

        // Velocità delle quattro ruote, normalizzata in km/h
        var ws = ReadWheelTable(connStr, "Wheel Speed", n);
        if (ws != null)
        {
            AvailableChannels.Add("WheelSpeed");
            double wsScale = WheelSpeedToKmhScale(connStr, ws, points);
            for (int i = 0; i < n; i++)
            {
                points[i].WheelSpeedFL = ws[0][i] * wsScale; points[i].WheelSpeedFR = ws[1][i] * wsScale;
                points[i].WheelSpeedRL = ws[2][i] * wsScale; points[i].WheelSpeedRR = ws[3][i] * wsScale;
            }
        }

        // Carburante (litri, unità presunta) ed energia virtuale (in %)
        var fuel = ReadSingleTable(connStr, "Fuel Level", n);
        if (fuel != null)
        {
            AvailableChannels.Add("Fuel");
            AppLog.Info($"Fuel Level unit '{ReadChannelUnit(connStr, "Fuel Level")}': values used as litres");
            for (int i = 0; i < n; i++) points[i].Fuel = fuel[i];
        }

        var ve = ReadSingleTable(connStr, "Virtual Energy", n);
        if (ve != null)
        {
            AvailableChannels.Add("VirtualEnergy");
            // Se i valori stanno in 0..1 sono una frazione: li portiamo in percentuale
            double veScale = ve.Max() <= 1.0001 ? 100.0 : 1.0;
            AppLog.Info($"Virtual Energy unit '{ReadChannelUnit(connStr, "Virtual Energy")}': scale x{veScale:0.#} (max={ve.Max():0.####})");
            for (int i = 0; i < n; i++) points[i].VirtualEnergy = ve[i] * veScale;
        }

        // Corsa delle sospensioni (portata in mm)
        var sp = ReadWheelTable(connStr, "Susp Pos", n);
        if (sp != null)
        {
            AvailableChannels.Add("Susp");
            double spScale = SuspToMmScale(connStr, sp);
            for (int i = 0; i < n; i++)
            {
                points[i].SuspFL = sp[0][i] * spScale; points[i].SuspFR = sp[1][i] * spScale;
                points[i].SuspRL = sp[2][i] * spScale; points[i].SuspRR = sp[3][i] * spScale;
            }
        }

        // Forza frenante per ruota: unità del file (se manca assumiamo N)
        var bf = ReadWheelTable(connStr, "Brakes Force", n);
        if (bf != null)
        {
            AvailableChannels.Add("BrakeForce");
            string bfUnit = ReadChannelUnit(connStr, "Brakes Force");
            if (bfUnit.Length == 0) { bfUnit = "N"; AppLog.Info("Brakes Force unit not declared: assuming N"); }
            ChannelUnits["BrakeForce"] = bfUnit;
            for (int i = 0; i < n; i++)
            {
                points[i].BrakeForceFL = bf[0][i]; points[i].BrakeForceFR = bf[1][i];
                points[i].BrakeForceRL = bf[2][i]; points[i].BrakeForceRR = bf[3][i];
            }
        }

        // Recupero ibrido (Regen Rate): nessuna conversione, mostriamo l'unità dichiarata nel file
        var regen = ReadSingleTable(connStr, "Regen Rate", n);
        if (regen != null)
        {
            AvailableChannels.Add("Regen");
            string rgUnit = ReadChannelUnit(connStr, "Regen Rate");
            ChannelUnits["Regen"] = rgUnit;
            AppLog.Info($"Regen Rate unit '{rgUnit}': values used as is (max={regen.Max():0.###})");
            for (int i = 0; i < n; i++) points[i].Regen = regen[i];
        }

        // Controllo di trazione: booleano a ~100 Hz (1 = interviene)
        var tc = ReadSingleTable(connStr, "TC", n);
        if (tc != null)
        {
            AvailableChannels.Add("TC");
            int active = 0;
            for (int i = 0; i < n; i++)
            {
                points[i].Tc = tc[i] > 0.5 ? 1.0 : 0.0;
                if (points[i].Tc > 0) active++;
            }
            AppLog.Info($"TC: active on {active} of {n} samples");
        }

        // Marcia: tabella a eventi (ts, value), la trasformiamo in una funzione a gradini sulla timeline master
        var gear = ReadGearSteps(connStr, points);
        if (gear != null)
        {
            AvailableChannels.Add("Gear");
            for (int i = 0; i < n; i++) points[i].Gear = gear[i];
        }

        var gps = ReadGps(connStr, n);
        if (gps != null)
        {
            AvailableChannels.Add("Gps");
            for (int i = 0; i < n; i++)
            {
                points[i].MapX = gps.Value.Xs[i];
                points[i].MapY = gps.Value.Ys[i];
            }
        }

        // Solo log: statistiche di Track Edge / Path Lateral / SurfaceTypes per la futura mappa dettagliata
        TrackGeometryDiagnostics.Run(connStr);

    }

    private (double[] Xs, double[] Ys)? ReadGps(string connStr, int n)
    {
        try
        {
            // ---- Path A: tabelle lat/lon separate (pattern LMU) ----
            string? latT = FindTable(connStr, "latitude");
            string? lonT = FindTable(connStr, "longitude");
            if (latT != null && lonT != null)
            {
                var lat = ReadSingleTable(connStr, latT, n);
                var lon = ReadSingleTable(connStr, lonT, n);
                if (lat != null && lon != null)
                {
                    // Scala la longitudine per cos(lat): X/Y proporzionali ai metri
                    double spanLat = lat.Max() - lat.Min();
                    double spanLon = lon.Max() - lon.Min();
                    bool degrees = spanLat < 1.0 && spanLon < 1.0;
                    double k = degrees ? Math.Cos(lat.Average() * Math.PI / 180.0) : 1.0;

                    var xs = new double[n]; var ys = new double[n];
                    for (int i = 0; i < n; i++) { xs[i] = lon[i] * k; ys[i] = lat[i]; }
                    System.Diagnostics.Debug.WriteLine(
                        $"[GPS] lat/lon: {latT} / {lonT} spanLat={spanLat:F4} spanLon={spanLon:F4} degrees={degrees} k={k:F3}");
                    return (xs, ys);
                }
            }

            // ---- Path B: tabella unica con più assi numerici (altri sim) ----
            string? table = FindTable(connStr, "gps") ?? FindTable(connStr, "position");
            if (table == null) { System.Diagnostics.Debug.WriteLine("[GPS] no table found"); return null; }

            var cols = new List<string>();
            using (var c = new DuckDBConnection(connStr))
            {
                c.Open();
                using var cc = c.CreateCommand();
                cc.CommandText =
                    $"SELECT column_name FROM information_schema.columns " +
                    $"WHERE table_name='{table}' AND data_type IN ('DOUBLE','FLOAT','REAL','BIGINT','INTEGER') " +
                    "ORDER BY ordinal_position";
                using var rr = cc.ExecuteReader();
                while (rr.Read()) cols.Add(rr.GetString(0));
            }
            if (cols.Count < 2) { System.Diagnostics.Debug.WriteLine($"[GPS] {table}: too few numeric cols"); return null; }

            var axes = cols.Take(3).ToList();
            var sel = string.Join(", ", axes.Select(c2 => $"\"{c2}\""));
            var data = new List<double[]>();
            using (var c = new DuckDBConnection(connStr))
            {
                c.Open();
                using var cc = c.CreateCommand();
                cc.CommandText = $"SELECT {sel} FROM \"{table}\" ORDER BY rowid";
                using var rr = cc.ExecuteReader();
                while (rr.Read())
                {
                    var row = new double[axes.Count];
                    for (int i = 0; i < axes.Count; i++) row[i] = rr.IsDBNull(i) ? 0 : rr.GetDouble(i);
                    data.Add(row);
                }
            }
            if (data.Count == 0) return null;

            var ranges = new double[axes.Count];
            for (int i = 0; i < axes.Count; i++)
                ranges[i] = data.Max(d => d[i]) - data.Min(d => d[i]);
            var order = Enumerable.Range(0, axes.Count)
                .OrderByDescending(i => ranges[i]).Take(2).OrderBy(i => i).ToArray();
            int a = order[0], b = order[1];

            var xs2 = new double[n]; var ys2 = new double[n];
            for (int i = 0; i < n; i++)
            {
                int src = (int)((long)i * data.Count / n);
                if (src >= data.Count) src = data.Count - 1;
                xs2[i] = data[src][a];
                ys2[i] = data[src][b];
            }
            System.Diagnostics.Debug.WriteLine($"[GPS] multi-axis: {table} axes={axes[a]},{axes[b]}");
            return (xs2, ys2);
        }
        catch (Exception ex)
        {
            AppLog.Warn("GPS track reconstruction failed", ex);
            return null;
        }
    }

    // L'unità di RideHeights non è documentata: la leggiamo da channelsList e, se manca
    // o non è riconosciuta, la deduciamo dall'ordine di grandezza (valori < 1 => metri).
    private static double RideHeightToMmScale(string connStr, List<double>[] rh)
    {
        string unit = ReadChannelUnit(connStr, "RideHeights");

        if (unit.Equals("mm", StringComparison.OrdinalIgnoreCase)) return 1.0;
        if (unit.Equals("cm", StringComparison.OrdinalIgnoreCase)) return 10.0;
        if (unit.Equals("m", StringComparison.OrdinalIgnoreCase)) return 1000.0;

        double max = 0;
        foreach (var col in rh)
            foreach (var v in col)
                max = Math.Max(max, Math.Abs(v));

        double scale = max < 1.0 ? 1000.0 : 1.0;
        AppLog.Info($"RideHeights unit '{unit}' unknown: assuming {(scale > 1 ? "metres" : "mm")} from magnitude (max={max:0.####})");
        return scale;
    }

    // Fattore per portare la corsa delle sospensioni in mm (stessa logica dell'altezza da terra).
    // Nota: la corsa può essere negativa, quindi si guarda il valore assoluto.
    private static double SuspToMmScale(string connStr, List<double>[] sp)
    {
        string unit = ReadChannelUnit(connStr, "Susp Pos");
        if (unit.Equals("mm", StringComparison.OrdinalIgnoreCase)) return 1.0;
        if (unit.Equals("cm", StringComparison.OrdinalIgnoreCase)) return 10.0;
        if (unit.Equals("m", StringComparison.OrdinalIgnoreCase)) return 1000.0;

        double max = 0;
        foreach (var col in sp)
            foreach (var v in col)
                max = Math.Max(max, Math.Abs(v));

        double scale = max < 1.0 ? 1000.0 : 1.0;
        AppLog.Info($"Susp Pos unit '{unit}' unknown: assuming {(scale > 1 ? "metres" : "mm")} from magnitude (max={max:0.####})");
        return scale;
    }

    // Marcia: la tabella "Gear" ha un evento a ogni cambiata (ts, value). Ogni punto master
    // prende la marcia dell'ultimo evento con ts <= tempo del punto (prima del primo evento: la prima marcia).
    private static double[]? ReadGearSteps(string connStr, List<TelemetryPoint> points)
    {
        try
        {
            using var conn = new DuckDBConnection(connStr);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT ts, value FROM \"Gear\" ORDER BY ts";
            using var r = cmd.ExecuteReader();

            var ts = new List<double>(); var gv = new List<double>();
            while (r.Read())
            {
                if (r.IsDBNull(0) || r.IsDBNull(1)) continue;
                ts.Add(Convert.ToDouble(r.GetValue(0)));
                gv.Add(Convert.ToDouble(r.GetValue(1)));
            }
            if (ts.Count == 0) return null;

            var result = new double[points.Count];
            int k = 0;
            for (int i = 0; i < points.Count; i++)
            {
                while (k + 1 < ts.Count && ts[k + 1] <= points[i].Time) k++;
                result[i] = gv[k];
            }
            AppLog.Info($"Gear: {ts.Count} events, range {gv.Min():0}..{gv.Max():0}");
            return result;
        }
        catch (Exception ex)
        {
            AppLog.Info("Optional table not available: Gear", ex);
            return null;
        }
    }

    // Legge l'unità dichiarata in channelsList ("" se assente o illeggibile)
    private static string ReadChannelUnit(string connStr, string channelName)
    {
        try
        {
            using var conn = new DuckDBConnection(connStr);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT unit FROM channelsList WHERE channelName = '{channelName.Replace("'", "''")}' LIMIT 1";
            return cmd.ExecuteScalar()?.ToString()?.Trim() ?? "";
        }
        catch (Exception ex)
        {
            AppLog.Info($"channelsList unit lookup failed for {channelName}", ex);
            return "";
        }
    }

    // Fattore per portare le accelerazioni in g. Si usa l'unità di channelsList; se manca,
    // si deduce dall'ordine di grandezza (picchi oltre 8 => m/s^2).
    private static double GForceToGScale(string connStr, double[]?[] channels)
    {
        string unit = ReadChannelUnit(connStr, "G Force Lat");
        string u = unit.Replace(" ", "").ToLowerInvariant();
        if (u == "g") return 1.0;
        if (u.StartsWith("m/s")) return 1.0 / 9.80665;

        double max = 0;
        foreach (var ch in channels)
            if (ch != null)
                foreach (var v in ch)
                    max = Math.Max(max, Math.Abs(v));

        double scale = max > 8.0 ? 1.0 / 9.80665 : 1.0;
        AppLog.Info($"G Force unit '{unit}' unknown: assuming {(scale < 1 ? "m/s^2" : "g")} from magnitude (max={max:0.###})");
        return scale;
    }

    // Fattore per portare la velocità delle ruote in km/h. Si usa l'unità di channelsList;
    // se manca o non è riconosciuta (es. rad/s) si confronta con la velocità a terra:
    // il rapporto mediano sui campioni oltre 50 km/h dà il fattore di conversione.
    private static double WheelSpeedToKmhScale(string connStr, List<double>[] ws, List<TelemetryPoint> points)
    {
        string unit = ReadChannelUnit(connStr, "Wheel Speed");
        string u = unit.Replace(" ", "").ToLowerInvariant();
        if (u == "km/h" || u == "kph") return 1.0;
        if (u == "m/s") return 3.6;

        var ratios = new List<double>();
        for (int i = 0; i < points.Count; i += 10)
        {
            double mean = (Math.Abs(ws[0][i]) + Math.Abs(ws[1][i]) + Math.Abs(ws[2][i]) + Math.Abs(ws[3][i])) / 4.0;
            if (points[i].Speed > 50.0 && mean > 1e-3) ratios.Add(points[i].Speed / mean);
        }

        if (ratios.Count < 20)
        {
            AppLog.Info($"Wheel Speed unit '{unit}' unknown and too few samples to calibrate: values used as km/h");
            return 1.0;
        }

        ratios.Sort();
        double scale = ratios[ratios.Count / 2];
        // Se il rapporto è vicino a un'unità nota, usiamo il valore esatto
        if (Math.Abs(scale - 1.0) < 0.03) scale = 1.0;
        else if (Math.Abs(scale - 3.6) < 0.108) scale = 3.6;

        AppLog.Info($"Wheel Speed unit '{unit}' unknown: calibrated against ground speed, scale x{scale:0.###}");
        return scale;
    }

    private static string? FindTable(string connStr, string keyword)
    {
        try
        {
            using var conn = new DuckDBConnection(connStr);
            conn.Open();
            using var c = conn.CreateCommand();
            c.CommandText =
                "SELECT table_name FROM information_schema.tables " +
                $"WHERE lower(table_name) LIKE '%{keyword}%' ORDER BY table_name LIMIT 1";
            using var r = c.ExecuteReader();
            return r.Read() ? r.GetString(0) : null;
        }
        catch (Exception ex)
        {
            AppLog.Info($"Table lookup failed for '{keyword}'", ex);
            return null;
        }
    }    

}