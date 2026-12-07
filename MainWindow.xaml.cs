using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Input;
using Microsoft.Win32;
using TraceEngineer.Models;
using TraceEngineer.Services;

namespace TraceEngineer;

public partial class MainWindow : Window
{
    private string? _selectedFile;
    private readonly DuckDbTelemetryReader _reader = new();

    private List<TelemetryPoint> _allPoints = new();
    private List<LapMarker> _allLaps = new();
    private List<LapInfo> _lapInfos = new();
    private List<LapStats> _lapStats = new();
    private List<HoverStintLane> _hoverStintLanes = new();    
    private const double AnomalousFactor = 1.15;    
    private const double IncompleteFactor = 0.5;    
    private List<(string Path, SavedLap Lap)> _savedLaps = new();
    private List<SavedLapListItem> _savedItems = new();
    private readonly List<object> _comparison = new();
    private static readonly SolidColorBrush TransparentBrush = new SolidColorBrush(Colors.Transparent);

    private double _plotW, _plotH, _xSpan;
    private string _activeTab = "car";
    private Line? _cursorLine;
    private TextBlock? _cursorLabel;
    private double _cursorFrac = 0.0;
    private List<Point>? _mapOutline;
    private List<double> _mapCumLen = new();
    private double _mapTotalLen;
    private double _trackLengthMeters;
    private double _mapRawMinX, _mapRawMaxX, _mapRawMinY, _mapRawMaxY;
    private bool _mapHasGps;
    private List<Ellipse> _mapDots = new();
    private List<TelemetryPoint>? _sessionMapRaw;
    private readonly TrackMapStore _mapStore = new();
    private string? _mapStoreTrack;   // se non nullo, la mappa attuale viene dall'archivio (valida solo per questo circuito)
    private List<(double X, double Y)>? _mapRawSampled;   // Punti GPS campionati (coordinate grezze)
    private double _mapProfW, _mapProfH;                   // Dimensioni del riquadro usate per l'ultima proiezione
    private List<Point>? _mapProfile;   // Profilo già proiettato su canvas
       

    private sealed class HoverLane
    {
        public Lane Lane = null!;
        public bool IsDelta;
        public List<(double X, double Y)>? Delta;
        public double TraceTop;
        public double TraceH;
        public double VMin;
        public double VSpan;
    }
    
    private sealed class HoverCompound
    {
        public int WheelIndex;
        public double ATop, AH, AMin, ASpan;
        public double BTop, BH, PMin, PSpan, WMin, WSpan;
    }

    private List<HoverLane> _hoverLanes = new();
    private List<HoverCompound> _hoverCompound = new();
    private List<ComparisonEntry> _hoverEntries = new();
    private sealed class LapStats
    {
        public int LapNumber;
        public double LapTime;
        public double AvgSpeed, MaxSpeed;
        public double TyreTempFL, TyreTempFR, TyreTempRL, TyreTempRR;
        public double TyrePressFL, TyrePressFR, TyrePressRL, TyrePressRR;
        public double TyreWearFL, TyreWearFR, TyreWearRL, TyreWearRR;
        public double SoCStart, SoCEnd;
        public double FuelUsed, VeUsed;   // consumo nel giro (L, %)
        public double BrakeTempFL, BrakeTempFR, BrakeTempRL, BrakeTempRR;
        public double BrakeWearFL, BrakeWearFR, BrakeWearRL, BrakeWearRR;
        public double Distance;        
    }
    private sealed class HoverStintLane
    {
        public string LaneName = "";
        public string Unit = "";
        public double TraceTop, TraceH;
        public double YMin, YSpan;
        public List<StintSeries> Series = new();
        public List<int> LapNumbers = new();
        public List<double> Xs = new();
    }    
    private sealed class StintLane
    {
        public string Name = "";
        public string Unit = "";
        public List<StintSeries> Series = new();
    }
    private sealed class StintSeries
    {
        public string Name = "";
        public Color Color;
        public List<double> Values = new();
    }    

    private Func<TelemetryPoint, double> _hoverSelX = p => p.Time;
    private bool _hoverCompare;

    private string _currentTrackName = "";
    private string _currentSessionDate = "";
    private bool _suppressSelectionEvents = false;
    
    private static Func<TelemetryPoint, double> Carcass(int w) => w switch
    { 0 => p => p.TyreTempFL, 1 => p => p.TyreTempFR, 2 => p => p.TyreTempRL, _ => p => p.TyreTempRR };
    private static Func<TelemetryPoint, double> Inner(int w) => w switch
    { 0 => p => p.TyreInFL, 1 => p => p.TyreInFR, 2 => p => p.TyreInRL, _ => p => p.TyreInRR };
    private static Func<TelemetryPoint, double> Centre(int w) => w switch
    { 0 => p => p.TyreCtFL, 1 => p => p.TyreCtFR, 2 => p => p.TyreCtRL, _ => p => p.TyreCtRR };
    private static Func<TelemetryPoint, double> Outer(int w) => w switch
    { 0 => p => p.TyreOtFL, 1 => p => p.TyreOtFR, 2 => p => p.TyreOtRL, _ => p => p.TyreOtRR };
    private static Func<TelemetryPoint, double> Rim(int w) => w switch
    { 0 => p => p.TyreRimFL, 1 => p => p.TyreRimFR, 2 => p => p.TyreRimRL, _ => p => p.TyreRimRR };
    private static Func<TelemetryPoint, double> Press(int w) => w switch
    { 0 => p => p.TyrePressFL, 1 => p => p.TyrePressFR, 2 => p => p.TyrePressRL, _ => p => p.TyrePressRR };
    private static Func<TelemetryPoint, double> TWear(int w) => w switch
    { 0 => p => p.TyreWearFL, 1 => p => p.TyreWearFR, 2 => p => p.TyreWearRL, _ => p => p.TyreWearRR };

    private void DrawCompoundLane(int wi, List<ComparisonEntry> entries, bool compareMode,
        double top, double laneH, double plotW,
        Func<TelemetryPoint, double> selX, double xSpan)
    {
        string wname = WheelKey[wi].Name;

        // ===== PANEL A: temperature (°C) =====
        double aTop = top + 4, aH = Math.Max(6, laneH - 11);
        var tempSeries = new List<(string N, Func<TelemetryPoint, double> S, Color C, double Th, bool Dash)>();
        if (compareMode)
        {
            // solo carcass per giro
        }
        else
        {
            tempSeries.Add(("carcass", Carcass(wi), Color.FromRgb(255, 255, 255), 1.4, false));
            tempSeries.Add(("inner",  Inner(wi),  Color.FromRgb(255, 82, 82),  1.0, false));
            tempSeries.Add(("centre", Centre(wi), Color.FromRgb(255, 205, 60), 1.0, false));
            tempSeries.Add(("outer",  Outer(wi),  Color.FromRgb(150, 255, 130),1.0, false));
            tempSeries.Add(("rim",    Rim(wi),    Color.FromRgb(255, 145, 0),  1.0, true));
        }

        double aMin = double.MaxValue, aMax = double.MinValue;
        if (compareMode)
        {
            foreach (var e in entries) foreach (var p in e.Points)
            { double v = Carcass(wi)(p); if (v < aMin) aMin = v; if (v > aMax) aMax = v; }
        }
        else
        {
            foreach (var e in entries) foreach (var p in e.Points)
                foreach (var s in tempSeries)
                { double v = s.S(p); if (v < aMin) aMin = v; if (v > aMax) aMax = v; }
        }
        double aSpan = aMax - aMin;
        if (aSpan < 1e-9) { aMin -= 0.5; aSpan = 1.0; }

        if (compareMode)
        {
            for (int gi = 0; gi < entries.Count; gi++)
            {
                var poly = new Polyline
                {
                    Points = BuildTrace(entries[gi].Points, selX, Carcass(wi), _xLo, xSpan, aMin, aSpan, plotW, aH, 6000),
                    Stroke = new SolidColorBrush(LapColors[gi]),
                    StrokeThickness = 1.2,
                    RenderTransform = new TranslateTransform(LeftPad, aTop)
                };
                ChartCanvas.Children.Add(poly);
            }
        }
        else
        {
            foreach (var s in tempSeries)
            {
                var poly = new Polyline
                {
                    Points = BuildTrace(entries[0].Points, selX, s.S, _xLo, xSpan, aMin, aSpan, plotW, aH, 6000),
                    Stroke = new SolidColorBrush(s.C),
                    StrokeThickness = s.Th,
                    StrokeDashArray = s.Dash ? new DoubleCollection { 4, 3 } : null,
                    RenderTransform = new TranslateTransform(LeftPad, aTop)
                };
                ChartCanvas.Children.Add(poly);
            }
        }

        // tick °C a sinistra
        foreach (var tv in new[] { aMax, (aMax + aMin) / 2, aMin })
        {
            double ty = aTop + aH - ((tv - aMin) / aSpan) * aH;
            var t = Label(tv.ToString("0"), 9, Color.FromRgb(150, 150, 155));
            Canvas.SetLeft(t, LeftPad + 4);
            Canvas.SetTop(t, ty - 6);
            ChartCanvas.Children.Add(t);
        }

        var nameA = Label($"{wname} tyre — temp", 11, Color.FromRgb(200, 200, 206));
        nameA.FontWeight = FontWeights.SemiBold;
        Canvas.SetLeft(nameA, 5);
        Canvas.SetTop(nameA, top + 3);
        ChartCanvas.Children.Add(nameA);

        // ===== PANEL B: pressure + wear =====
        double bTop = top + laneH + 4, bH = Math.Max(6, laneH - 11);

        double pMin = double.MaxValue, pMax = double.MinValue;
        double wMin = double.MaxValue, wMax = double.MinValue;
        foreach (var e in entries) foreach (var p in e.Points)
        {
            double pv = Press(wi)(p); if (pv < pMin) pMin = pv; if (pv > pMax) pMax = pv;
            double wv = TWear(wi)(p); if (wv < wMin) wMin = wv; if (wv > wMax) wMax = wv;
        }
        double pSpan = pMax - pMin; if (pSpan < 1e-9) { pMin -= 0.5; pSpan = 1.0; }
        double wSpan = wMax - wMin; if (wSpan < 1e-9) { wMin -= 0.05; wSpan = 0.1; }

        for (int gi = 0; gi < entries.Count; gi++)
        {
            var colP = compareMode ? LapColors[gi] : Color.FromRgb(0, 214, 255);
            var colW = compareMode ? LapColors[gi] : Color.FromRgb(255, 77, 210);
            var polyP = new Polyline
            {
                Points = BuildTrace(entries[gi].Points, selX, Press(wi), _xLo, xSpan, pMin, pSpan, plotW, bH, 6000),
                Stroke = new SolidColorBrush(colP),
                StrokeThickness = 1.1,
                RenderTransform = new TranslateTransform(LeftPad, bTop)
            };
            ChartCanvas.Children.Add(polyP);

            var polyW = new Polyline
            {
                Points = BuildTrace(entries[gi].Points, selX, TWear(wi), _xLo, xSpan, wMin, wSpan, plotW, bH, 6000),
                Stroke = new SolidColorBrush(colW),
                StrokeThickness = 1.0,
                StrokeDashArray = new DoubleCollection { 4, 3 },
                RenderTransform = new TranslateTransform(LeftPad, bTop)
            };
            ChartCanvas.Children.Add(polyW);
        }

        // tick pressure a sinistra
        foreach (var tv in new[] { pMax, (pMax + pMin) / 2, pMin })
        {
            double ty = bTop + bH - ((tv - pMin) / pSpan) * bH;
            var t = Label(tv.ToString("0.#"), 9, Color.FromRgb(150, 150, 155));
            Canvas.SetLeft(t, LeftPad + 4);
            Canvas.SetTop(t, ty - 6);
            ChartCanvas.Children.Add(t);
        }

        var nameB = Label($"{wname} tyre — press / wear", 10, Color.FromRgb(160, 160, 166));
        Canvas.SetLeft(nameB, 5);
        Canvas.SetTop(nameB, top + laneH + 3);
        ChartCanvas.Children.Add(nameB);
        _hoverCompound.Add(new HoverCompound
        {
            WheelIndex = wi,
            ATop = aTop, AH = aH, AMin = aMin, ASpan = aSpan,
            BTop = bTop, BH = bH, PMin = pMin, PSpan = pSpan, WMin = wMin, WSpan = wSpan
        });        
    }
    private static readonly Color[] LapColors =
    {
        Color.FromRgb(0, 255, 255),    // Giro 1: ciano
        Color.FromRgb(255, 145, 0)     // Giro 2: arancio
    };
    private const double LeftPad = 74, RightPad = 12, TopPad = 6, BottomPad = 48;

    public MainWindow()
    {
        InitializeComponent();
        UpdateModifierOptions();   // stato iniziale dei modificatori (nascosti finché non servono) e contatori dei sotto-tab
        UpdateStintSubTabBadges();
        RefreshSavedList();
    }

    private sealed class Lane
    {
        public Lane(string name, string unit, Func<TelemetryPoint, double> sel, Color color)
        { Name = name; Unit = unit; Sel = sel; Color = color; }
        public string Name { get; }
        public string Unit { get; set; }
        public Func<TelemetryPoint, double> Sel { get; }
        public Color Color { get; }
        public List<WheelSeries>? Wheel { get; init; }
        // Corsia on/off: invece di una linea si colora lo sfondo dove il valore è attivo (e la corsia è più bassa)
        public bool IsState { get; init; }
    }

    private sealed class WheelSeries
    {
        public WheelSeries(string name, Func<TelemetryPoint, double> sel)
        { Name = name; Sel = sel; }
        public string Name { get; }
        public Func<TelemetryPoint, double> Sel { get; }
        // Colore proprio della serie (es. assi Front/Rear); null = colore della ruota
        public Color? Color { get; init; }
    }

    // Colori standard per ruota (FL/FR/RL/RR)
    private static readonly (string Name, Color Color)[] WheelKey =
    {
        ("FL", Color.FromRgb(255, 82, 82)),
        ("FR", Color.FromRgb(105, 240, 174)),
        ("RL", Color.FromRgb(68, 138, 255)),
        ("RR", Color.FromRgb(255, 215, 64)),
    };

    private static Lane WheelLane(string name, string unit,
        Func<TelemetryPoint, double> fl, Func<TelemetryPoint, double> fr,
        Func<TelemetryPoint, double> rl, Func<TelemetryPoint, double> rr)
        => new Lane(name, unit, fl, WheelKey[0].Color)
        {
            Wheel = new List<WheelSeries>
            {
                new("FL", fl), new("FR", fr), new("RL", rl), new("RR", rr)
            }
        };

    // Colori per asse (Front/Rear), distinti da quelli delle singole ruote
    private static readonly (string Name, Color Color)[] AxleKey =
    {
        ("Front", Color.FromRgb(255, 167, 38)),
        ("Rear",  Color.FromRgb(66, 165, 245)),
    };

    private static Lane AxleLane(string name, string unit,
        Func<TelemetryPoint, double> front, Func<TelemetryPoint, double> rear)
        => new Lane(name, unit, front, AxleKey[0].Color)
        {
            Wheel = new List<WheelSeries>
            {
                new(AxleKey[0].Name, front) { Color = AxleKey[0].Color },
                new(AxleKey[1].Name, rear)  { Color = AxleKey[1].Color }
            }
        };

    private void Channel_Click(object sender, RoutedEventArgs e)
    {
        UpdateModifierOptions();
        ApplyComparisonState();
    }

    // I modificatori (Axles, Smooth, Hide shift cuts) compaiono solo quando c'è una corsia a cui si applicano:
    // Axles con Ride height, Smooth con Ride height, Rake o Susp. travel, Hide shift cuts con Throttle o Brake.
    private void UpdateModifierOptions()
    {
        bool rhAvail = _reader.AvailableChannels.Contains("RideHeight");
        static Visibility V(bool show) => show ? Visibility.Visible : Visibility.Collapsed;
        ChkRhAxles.Visibility    = V(rhAvail && ChkRideHeight.IsChecked == true);
        ChkRhSmooth.Visibility   = V((rhAvail && (ChkRideHeight.IsChecked == true || ChkRake.IsChecked == true))
                                     || (_reader.AvailableChannels.Contains("Susp") && ChkSusp.IsChecked == true));
        ChkHideShifts.Visibility = V(ChkThrottle.IsChecked == true || ChkBrake.IsChecked == true);
        UpdateSubTabBadges();
    }

    // Mostra nei titoli dei sotto-tab quante corsie sono attive (anche in gruppi non visibili).
    // I modificatori (Axles, Smooth, Hide shift cuts) non contano come corsie.
    private void UpdateSubTabBadges()
    {
        static int N(params System.Windows.Controls.Primitives.ToggleButton[] c) => c.Count(x => x.IsChecked == true);
        static string T(string name, int n) => n > 0 ? $"{name} ({n})" : name;
        RbSubDriver.Content   = T("Driver",   N(ChkSpeed, ChkThrottle, ChkBrake, ChkSteering, ChkRpm, ChkGear, ChkTc));
        RbSubEnergy.Content   = T("Energy",   N(ChkSoC, ChkErs, ChkRegen, ChkFuel, ChkVE));
        RbSubChassis.Content  = T("Chassis",  N(ChkSusp, ChkRideHeight, ChkRake));
        RbSubDynamics.Content = T("Dynamics", N(ChkGLat, ChkGLong, ChkGVert, ChkWheelSpeed));
    }

    // Cambio di sotto-tab: mostra solo il pannello di caselle del gruppo scelto.
    private void SubTab_Click(object sender, RoutedEventArgs e)
    {
        PanelDriver.Visibility   = RbSubDriver.IsChecked == true   ? Visibility.Visible : Visibility.Collapsed;
        PanelEnergy.Visibility   = RbSubEnergy.IsChecked == true   ? Visibility.Visible : Visibility.Collapsed;
        PanelChassis.Visibility  = RbSubChassis.IsChecked == true  ? Visibility.Visible : Visibility.Collapsed;
        PanelDynamics.Visibility = RbSubDynamics.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }
    private void ChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => ApplyComparisonState();
   
    private static SolidColorBrush Brush(string hex) =>
        new((Color)ColorConverter.ConvertFromString(hex));

    private static List<SavedPoint> DownsampleForSave(List<TelemetryPoint> pts, int target)
    {
        var result = new List<SavedPoint>();
        if (pts.Count == 0) return result;

        int step = Math.Max(1, pts.Count / target);
        for (int i = 0; i < pts.Count; i += step)
        {
            var p = pts[i];
            result.Add(new SavedPoint
            {
                T = p.Time, 
                S = p.Speed, 
                Th = p.Throttle, 
                Br = p.Brake, 
                St = p.Steering, 
                R = p.RPM,
                SoC = p.SoC,
                Ers = p.ErsPower,
                Tt1 = p.TyreTempFL, 
                Tt2 = p.TyreTempFR, 
                Tt3 = p.TyreTempRL, 
                Tt4 = p.TyreTempRR,
                Tp1 = p.TyrePressFL,
                Tp2 = p.TyrePressFR, 
                Tp3 = p.TyrePressRL, 
                Tp4 = p.TyrePressRR,
                Tw1 = p.TyreWearFL, 
                Tw2 = p.TyreWearFR, 
                Tw3 = p.TyreWearRL, 
                Tw4 = p.TyreWearRR,
                Bt1 = p.BrakeTempFL, 
                Bt2 = p.BrakeTempFR, 
                Bt3 = p.BrakeTempRL, 
                Bt4 = p.BrakeTempRR,
                Bw1 = p.BrakeWearFL, 
                Bw2 = p.BrakeWearFR, 
                Bw3 = p.BrakeWearRL, 
                Bw4 = p.BrakeWearRR,
                Rt1 = p.TyreRimFL, Rt2 = p.TyreRimFR, Rt3 = p.TyreRimRL, Rt4 = p.TyreRimRR,
                Zi1 = p.TyreInFL, Zi2 = p.TyreInFR, Zi3 = p.TyreInRL, Zi4 = p.TyreInRR,
                Zc1 = p.TyreCtFL, Zc2 = p.TyreCtFR, Zc3 = p.TyreCtRL, Zc4 = p.TyreCtRR,
                Zo1 = p.TyreOtFL, Zo2 = p.TyreOtFR, Zo3 = p.TyreOtRL, Zo4 = p.TyreOtRR,
                Rh1 = p.RideHeightFL, Rh2 = p.RideHeightFR, Rh3 = p.RideHeightRL, Rh4 = p.RideHeightRR,
                GLat = p.GLat, GLong = p.GLong, GVert = p.GVert,
                Ws1 = p.WheelSpeedFL, Ws2 = p.WheelSpeedFR, Ws3 = p.WheelSpeedRL, Ws4 = p.WheelSpeedRR,
                Fuel = p.Fuel, VE = p.VirtualEnergy,
                Sp1 = p.SuspFL, Sp2 = p.SuspFR, Sp3 = p.SuspRL, Sp4 = p.SuspRR,
                Bf1 = p.BrakeForceFL, Bf2 = p.BrakeForceFR, Bf3 = p.BrakeForceRL, Bf4 = p.BrakeForceRR,
                Rg = p.Regen, Tc = p.Tc, Gr = p.Gear,
                X = Math.Round(p.MapX, 7), Y = Math.Round(p.MapY, 7),
            });
        }

        var last = pts[^1];
        if (result.Count == 0 || Math.Abs(result[^1].T - last.Time) > 1e-6)
            result.Add(new SavedPoint { 
                T = last.Time, 
                S = last.Speed, 
                Th = last.Throttle, 
                Br = last.Brake, 
                St = last.Steering, 
                R = last.RPM,
                SoC = last.SoC,
                Ers = last.ErsPower,
                Tt1 = last.TyreTempFL, 
                Tt2 = last.TyreTempFR, 
                Tt3 = last.TyreTempRL, 
                Tt4 = last.TyreTempRR,
                Tp1 = last.TyrePressFL,
                Tp2 = last.TyrePressFR, 
                Tp3 = last.TyrePressRL, 
                Tp4 = last.TyrePressRR,
                Tw1 = last.TyreWearFL, 
                Tw2 = last.TyreWearFR, 
                Tw3 = last.TyreWearRL, 
                Tw4 = last.TyreWearRR,
                Bt1 = last.BrakeTempFL, 
                Bt2 = last.BrakeTempFR, 
                Bt3 = last.BrakeTempRL, 
                Bt4 = last.BrakeTempRR,
                Bw1 = last.BrakeWearFL, 
                Bw2 = last.BrakeWearFR, 
                Bw3 = last.BrakeWearRL, 
                Bw4 = last.BrakeWearRR, 
                Rt1 = last.TyreRimFL, Rt2 = last.TyreRimFR, Rt3 = last.TyreRimRL, Rt4 = last.TyreRimRR,
                Zi1 = last.TyreInFL, Zi2 = last.TyreInFR, Zi3 = last.TyreInRL, Zi4 = last.TyreInRR,
                Zc1 = last.TyreCtFL, Zc2 = last.TyreCtFR, Zc3 = last.TyreCtRL, Zc4 = last.TyreCtRR,
                Zo1 = last.TyreOtFL, Zo2 = last.TyreOtFR, Zo3 = last.TyreOtRL, Zo4 = last.TyreOtRR,
                Rh1 = last.RideHeightFL, Rh2 = last.RideHeightFR, Rh3 = last.RideHeightRL, Rh4 = last.RideHeightRR,
                GLat = last.GLat, GLong = last.GLong, GVert = last.GVert,
                Ws1 = last.WheelSpeedFL, Ws2 = last.WheelSpeedFR, Ws3 = last.WheelSpeedRL, Ws4 = last.WheelSpeedRR,
                Fuel = last.Fuel, VE = last.VirtualEnergy,
                Sp1 = last.SuspFL, Sp2 = last.SuspFR, Sp3 = last.SuspRL, Sp4 = last.SuspRR,
                Bf1 = last.BrakeForceFL, Bf2 = last.BrakeForceFR, Bf3 = last.BrakeForceRL, Bf4 = last.BrakeForceRR,
                Rg = last.Regen, Tc = last.Tc, Gr = last.Gear,
                X = Math.Round(last.MapX, 7), Y = Math.Round(last.MapY, 7),
            });

        return result;
    }

    // ---------- HELPERS ----------


    private void StintExclude_Changed(object sender, RoutedEventArgs e)
    {
        UpdateStintSubTabBadges();
        RedrawStint();
    }

    // Come per Car: il numero tra parentesi indica quante metriche sono attive nel gruppo.
    private void UpdateStintSubTabBadges()
    {
        static int N(params System.Windows.Controls.Primitives.ToggleButton[] c) => c.Count(x => x.IsChecked == true);
        static string T(string name, int n) => n > 0 ? $"{name} ({n})" : name;
        RbStSubDriver.Content = T("Driver", N(ChkStLapTime, ChkStSpeed));
        RbStSubEnergy.Content = T("Energy", N(ChkStSoC, ChkStFuel, ChkStVE));
        RbStSubTyres.Content  = T("Tyres",  N(ChkStTyreTemp, ChkStTyrePress, ChkStTyreWear));
        RbStSubBrakes.Content = T("Brakes", N(ChkStBrakeTemp, ChkStBrakeWear));
    }

    // Cambio di sotto-tab nel tab Stint: mostra solo le caselle del gruppo scelto.
    private void StintSubTab_Click(object sender, RoutedEventArgs e)
    {
        PanelStDriver.Visibility = RbStSubDriver.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelStEnergy.Visibility = RbStSubEnergy.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelStTyres.Visibility  = RbStSubTyres.IsChecked == true  ? Visibility.Visible : Visibility.Collapsed;
        PanelStBrakes.Visibility = RbStSubBrakes.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }


    private void RefreshChannelAvailability()
    {
        ChkSoC.IsEnabled       = _reader.AvailableChannels.Contains("SoC");
        ChkErs.IsEnabled       = _reader.AvailableChannels.Contains("ERS");
        ChkRideHeight.IsEnabled = _reader.AvailableChannels.Contains("RideHeight");
        ChkRake.IsEnabled       = ChkRideHeight.IsEnabled;
        ChkGLat.IsEnabled = ChkGLong.IsEnabled = ChkGVert.IsEnabled = _reader.AvailableChannels.Contains("GForce");
        ChkWheelSpeed.IsEnabled = _reader.AvailableChannels.Contains("WheelSpeed");
        ChkGear.IsEnabled       = _reader.AvailableChannels.Contains("Gear");
        ChkTc.IsEnabled         = _reader.AvailableChannels.Contains("TC");
        ChkRegen.IsEnabled      = _reader.AvailableChannels.Contains("Regen");
        ChkSusp.IsEnabled       = _reader.AvailableChannels.Contains("Susp");
        ChkFuel.IsEnabled       = _reader.AvailableChannels.Contains("Fuel");
        ChkVE.IsEnabled         = _reader.AvailableChannels.Contains("VirtualEnergy");
        ChkStFuel.IsEnabled     = ChkFuel.IsEnabled;
        ChkStVE.IsEnabled       = ChkVE.IsEnabled;
        bool tyreAvail = _reader.AvailableChannels.Contains("TyrePress")
                    || _reader.AvailableChannels.Contains("TyreZones")
                    || _reader.AvailableChannels.Contains("TyreRim");
        RbTabTyres.IsEnabled = tyreAvail;

        bool brakeAvail = _reader.AvailableChannels.Contains("BrakeTemp")
                    || _reader.AvailableChannels.Contains("BrakeWear");
        RbTabBrakes.IsEnabled = brakeAvail;

        UpdateModifierOptions();
    }

    private void ChartCanvas_MouseLeave(object sender, MouseEventArgs e) => HideHover();

    // Marcia come testo: R = retromarcia (-1), N = folle (0), altrimenti il numero
    private static string GearText(double v)
    {
        int g = (int)Math.Round(v);
        return g < 0 ? "R" : g == 0 ? "N" : g.ToString();
    }


    private static readonly Color[] StintWheelColors =
    {
        Color.FromRgb(0, 214, 255),   // FL ciano
        Color.FromRgb(255, 205, 60),  // FR giallo
        Color.FromRgb(150, 255, 130), // RL verde
        Color.FromRgb(255, 82, 82)    // RR rosso
    };
}