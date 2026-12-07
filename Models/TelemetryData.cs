using System.Windows.Media;
using System.ComponentModel;

namespace TraceEngineer.Models;

public class TelemetrySession
{
    public List<TelemetryPoint> Points { get; set; } = new();
    public List<double> ThrottleValues { get; set; } = new();
    public List<double> BrakeValues { get; set; } = new();
    public List<LapMarker> Laps { get; set; } = new();
    public string DebugInfo { get; set; } = string.Empty;
}

public class TelemetryPoint
{
    public double Time { get; set; }
    public double Distance { get; set; }
    public double Speed { get; set; }
    public double Steering { get; set; }
    public double RPM { get; set; }
    public double Throttle { get; set; }
    public double Brake { get; set; }
    public double SoC { get; set; }
    public double ErsPower { get; set; }        // %/s: positivo = deploy, negativo = regen

    public double TyreTempFL { get; set; }
    public double TyreTempFR { get; set; }
    public double TyreTempRL { get; set; }
    public double TyreTempRR { get; set; }

    public double TyreWearFL { get; set; }
    public double TyreWearFR { get; set; }
    public double TyreWearRL { get; set; }
    public double TyreWearRR { get; set; }

    public double BrakeWearFL { get; set; }
    public double BrakeWearFR { get; set; }
    public double BrakeWearRL { get; set; }
    public double BrakeWearRR { get; set; }
    public double BrakeTempFL { get; set; }
    public double BrakeTempFR { get; set; }
    public double BrakeTempRL { get; set; }
    public double BrakeTempRR { get; set; }
    public double TyrePressFL { get; set; }
    public double TyrePressFR { get; set; }
    public double TyrePressRL { get; set; }
    public double TyrePressRR { get; set; }
        // Rim temperature
    public double TyreRimFL { get; set; }
    public double TyreRimFR { get; set; }
    public double TyreRimRL { get; set; }
    public double TyreRimRR { get; set; }
    // Battistrada: inner / centre / outer (da TyresTempLeft/Centre/Right)
    public double TyreInFL { get; set; }
    public double TyreInFR { get; set; }
    public double TyreInRL { get; set; }
    public double TyreInRR { get; set; }
    public double TyreCtFL { get; set; }
    public double TyreCtFR { get; set; }
    public double TyreCtRL { get; set; }
    public double TyreCtRR { get; set; }
    public double TyreOtFL { get; set; }
    public double TyreOtFR { get; set; }
    public double TyreOtRL { get; set; }
    public double TyreOtRR { get; set; }
    // Coordinate mondo proiettabili sulla track map (popolate dal reader)
    public double MapX { get; set; }
    public double MapY { get; set; }

    // Altezza da terra per ruota, normalizzata in mm dal reader
    public double RideHeightFL { get; set; }
    public double RideHeightFR { get; set; }
    public double RideHeightRL { get; set; }
    public double RideHeightRR { get; set; }

    // Accelerazioni in g (laterale, longitudinale, verticale)
    public double GLat { get; set; }
    public double GLong { get; set; }
    public double GVert { get; set; }

    // Velocità delle ruote in km/h
    public double WheelSpeedFL { get; set; }
    public double WheelSpeedFR { get; set; }
    public double WheelSpeedRL { get; set; }
    public double WheelSpeedRR { get; set; }

    // Carburante (L) ed energia virtuale (%)
    public double Fuel { get; set; }
    public double VirtualEnergy { get; set; }

    // Corsa delle sospensioni (mm), forza frenante per ruota (unità del file, tipicamente N)
    public double SuspFL { get; set; }
    public double SuspFR { get; set; }
    public double SuspRL { get; set; }
    public double SuspRR { get; set; }
    public double BrakeForceFL { get; set; }
    public double BrakeForceFR { get; set; }
    public double BrakeForceRL { get; set; }
    public double BrakeForceRR { get; set; }

    // Recupero (Regen Rate, unità del file), controllo di trazione attivo (0/1), marcia (-1 = retro, 0 = folle)
    public double Regen { get; set; }
    public double Tc { get; set; }
    public double Gear { get; set; }
}

public class LapMarker
{
    public double Time { get; set; }
    public int LapNumber { get; set; }
}



// ---- Giro salvato su disco (JSON) ----
public class SavedLap
{
    public int Version { get; set; } = 1;
    public string TrackName { get; set; } = "";
    public string CarName { get; set; } = "";
    public string CarClass { get; set; } = "";
    public int LapNumber { get; set; }
    public double LapTimeSeconds { get; set; }
    public string LapDateIso { get; set; } = "";
    public string SavedAtIso { get; set; } = "";
    public string Note { get; set; } = "";
    public List<SavedPoint> Points { get; set; } = new();
}

public class SavedPoint
{
    public double T { get; set; }
    public double S { get; set; }
    public double Th { get; set; }
    public double Br { get; set; }
    public double St { get; set; }
    public double R { get; set; }
    public double SoC { get; set; }
    public double Ers { get; set; }

    public double Tt1 { get; set; }
    public double Tt2 { get; set; }
    public double Tt3 { get; set; }
    public double Tt4 { get; set; }

    public double Tw1 { get; set; }
    public double Tw2 { get; set; }
    public double Tw3 { get; set; }
    public double Tw4 { get; set; }

    public double Bw1 { get; set; }
    public double Bw2 { get; set; }
    public double Bw3 { get; set; }
    public double Bw4 { get; set; }
    public double Bt1 { get; set; }
    public double Bt2 { get; set; }
    public double Bt3 { get; set; }
    public double Bt4 { get; set; }
    public double Tp1 { get; set; }
    public double Tp2 { get; set; }
    public double Tp3 { get; set; }
    public double Tp4 { get; set; } 
    public double Rt1 { get; set; }
    public double Rt2 { get; set; }
    public double Rt3 { get; set; }
    public double Rt4 { get; set; }
    public double Zi1 { get; set; }
    public double Zi2 { get; set; }
    public double Zi3 { get; set; }
    public double Zi4 { get; set; }
    public double Zc1 { get; set; }
    public double Zc2 { get; set; }
    public double Zc3 { get; set; }
    public double Zc4 { get; set; }
    public double Zo1 { get; set; }
    public double Zo2 { get; set; }
    public double Zo3 { get; set; }
    public double Zo4 { get; set; }
    // Altezza da terra (mm). I giri salvati in precedenza non hanno questi campi: restano a 0.
    public double Rh1 { get; set; }
    public double Rh2 { get; set; }
    public double Rh3 { get; set; }
    public double Rh4 { get; set; }
    // Accelerazioni (g), velocità ruote (km/h), carburante (L), energia virtuale (%).
    // I giri salvati in precedenza non hanno questi campi: restano a 0.
    public double GLat { get; set; }
    public double GLong { get; set; }
    public double GVert { get; set; }
    public double Ws1 { get; set; }
    public double Ws2 { get; set; }
    public double Ws3 { get; set; }
    public double Ws4 { get; set; }
    public double Fuel { get; set; }
    public double VE { get; set; }

    // Sospensioni (mm), forza frenante, regen, TC (0/1), marcia. Nei giri salvati prima restano a 0.
    public double Sp1 { get; set; }
    public double Sp2 { get; set; }
    public double Sp3 { get; set; }
    public double Sp4 { get; set; }
    public double Bf1 { get; set; }
    public double Bf2 { get; set; }
    public double Bf3 { get; set; }
    public double Bf4 { get; set; }
    public double Rg { get; set; }
    public double Tc { get; set; }
    public double Gr { get; set; }

    // Posizione GPS (stesse coordinate di TelemetryPoint.MapX/MapY, arrotondate a 7 decimali: circa 1 cm).
    // Serve a disegnare la traiettoria del giro sulla mappa. Nei giri salvati prima restano a 0 (= nessuna posizione).
    public double X { get; set; }
    public double Y { get; set; }
}
public class ComparisonEntry
{
    public string Label { get; set; } = "";
    public string TrackName { get; set; } = "";
    public string CarName { get; set; } = "";
    public List<TelemetryPoint> Points { get; set; } = new();
    public bool IsSaved { get; set; }
    public object? SourceItem { get; set; }
}

public class LapInfo : INotifyPropertyChanged
{
    public int LapNumber { get; set; }
    public double LapTime { get; set; }
    public double StartTime { get; set; }
    public double EndTime { get; set; }
    public double Distance { get; set; }    

    public string LapTimeFormatted =>
        TimeSpan.FromSeconds(LapTime).ToString(@"hh\:mm\:ss\.fff");

    private SolidColorBrush _rowBg = new SolidColorBrush(Colors.Transparent);
    public SolidColorBrush RowBg
    {
        get => _rowBg;
        set
        {
            _rowBg = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RowBg)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public class SavedLapListItem : INotifyPropertyChanged
{
    public string FilePath { get; set; } = "";
    public string TrackName { get; set; } = "";
    public string CarName { get; set; } = "";
    public string DisplayDate { get; set; } = "";
    public string LapTimeFormatted { get; set; } = "";
    public int LapNumber { get; set; }

    private SolidColorBrush _rowBg = new SolidColorBrush(Colors.Transparent);
    public SolidColorBrush RowBg
    {
        get => _rowBg;
        set
        {
            _rowBg = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RowBg)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}