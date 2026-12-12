// MainWindow.Selection.cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;      // ← per MouseButtonEventArgs
using System.Windows.Media; 
using TraceEngineer.Models;
using TraceEngineer.Services;

namespace TraceEngineer;

public partial class MainWindow : Window
{

    private readonly SavedLapStore _store = new();
    private void LapsList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var list = (ListBox)sender;
        var clicked = ItemAtPoint(list, e.GetPosition(list));
        if (clicked is null)
        {
            return;
        }

        e.Handled = true;   // blocca il click PRIMA che il controllo lo gestisca
        ToggleComparison(clicked);
    }

    private void ToggleComparison(object clicked)
    {

        // Click su un giro già nel confronto -> lo toglie
        if (_comparison.Contains(clicked))
        {
            _comparison.Remove(clicked);
            ApplyComparisonState();
            return;
        }

        // Terzo giro -> rifiutato
        if (_comparison.Count >= 2)
        {
            StatusText.Text = "Max 2 laps in comparison: deselect one before adding another.";
            return;
        }

        // Validazione tracciato per i giri salvati
        if (clicked is SavedLapListItem si)
        {
            var saved = _savedLaps.FirstOrDefault(x => x.Path == si.FilePath).Lap;
            if (saved is null)
            {
                return;
            }

            var refTrack = CurrentRefTrack();

            if (!string.IsNullOrWhiteSpace(refTrack)
                && !SavedLapStore.SameTrack(refTrack, saved.TrackName))
            {
                MessageBox.Show(
                    $"This saved lap is from a different track and will not be added to the comparison.\n\n" +
                    $"Reference: {refTrack}\n" +
                    $"Saved lap: {saved.TrackName}",
                    "Different track",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }

        _comparison.Add(clicked);
        ApplyComparisonState();
    }

    private void ClearSelection_Click(object sender, MouseButtonEventArgs e)
    {
        _comparison.Clear();
        ResetViewZoom();
        ApplyComparisonState();
    }

    private string _zoomTrack = "";   // tracciato a cui si riferisce lo zoom corrente

    // Azzera lo zoom del grafico e della mappa del circuito
    private void ResetViewZoom()
    {
        _viewLo = _viewHi = 0;
        _lnFit = true; _lnWinLo = _lnWinHi = 0;
    }

    private void ApplyComparisonState()
    {
        ClearSelText.Visibility = _comparison.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // Cambiando tracciato lo zoom non ha più senso: si riparte dalla vista intera
        string zt = CurrentRefTrack();
        bool sameTrack = zt == _zoomTrack || (zt != "" && _zoomTrack != "" && SavedLapStore.SameTrack(zt, _zoomTrack));
        if (!sameTrack) { ResetViewZoom(); _zoomTrack = zt; }
        // Senza sessione attiva, selezionato un giro salvato la lista mostra solo i giri dello stesso tracciato
        string refTrack = string.IsNullOrWhiteSpace(_currentTrackName) ? CurrentRefTrack() : "";
        if (refTrack != _savedTrackFilter) { _savedTrackFilter = refTrack; ApplySavedFilter(); }
        // Barrette: reset e colori per posizione nel confronto
        foreach (var l in _lapInfos) l.RowBg = TransparentBrush;
        foreach (var s in _savedItems) s.RowBg = TransparentBrush;
        for (int gi = 0; gi < _comparison.Count && gi < 2; gi++)
            SetRowBg(_comparison[gi], new SolidColorBrush(LapColors[gi]));

        var entries = new List<ComparisonEntry>();

        for (int gi = 0; gi < _comparison.Count && gi < 2; gi++)
        {
            var src = _comparison[gi];

            if (src is LapInfo li)
            {
                var pts = _allPoints
                    .Where(p => p.Time >= li.StartTime && p.Time <= li.EndTime)
                    .Select(p => new TelemetryPoint
                    {
                        MapX = p.MapX, MapY = p.MapY,
                        Time = p.Time - li.StartTime,
                        Speed = p.Speed, Throttle = p.Throttle, Brake = p.Brake,
                        Steering = p.Steering, RPM = p.RPM,
                        SoC = p.SoC,
                        ErsPower = p.ErsPower,
                        TyreTempFL = p.TyreTempFL, TyreTempFR = p.TyreTempFR,
                        TyreTempRL = p.TyreTempRL, TyreTempRR = p.TyreTempRR,
                        TyrePressFL = p.TyrePressFL, TyrePressFR = p.TyrePressFR,
                        TyrePressRL = p.TyrePressRL, TyrePressRR = p.TyrePressRR,
                        TyreWearFL = p.TyreWearFL, TyreWearFR = p.TyreWearFR,
                        TyreWearRL = p.TyreWearRL, TyreWearRR = p.TyreWearRR,
                        BrakeTempFL = p.BrakeTempFL, BrakeTempFR = p.BrakeTempFR,
                        BrakeTempRL = p.BrakeTempRL, BrakeTempRR = p.BrakeTempRR,
                        BrakeWearFL = p.BrakeWearFL, BrakeWearFR = p.BrakeWearFR,
                        BrakeWearRL = p.BrakeWearRL, BrakeWearRR = p.BrakeWearRR,
                        TyreRimFL = p.TyreRimFL, TyreRimFR = p.TyreRimFR, TyreRimRL = p.TyreRimRL, TyreRimRR = p.TyreRimRR,
                        TyreInFL = p.TyreInFL, TyreInFR = p.TyreInFR, TyreInRL = p.TyreInRL, TyreInRR = p.TyreInRR,
                        TyreCtFL = p.TyreCtFL, TyreCtFR = p.TyreCtFR, TyreCtRL = p.TyreCtRL, TyreCtRR = p.TyreCtRR,
                        TyreOtFL = p.TyreOtFL, TyreOtFR = p.TyreOtFR, TyreOtRL = p.TyreOtRL, TyreOtRR = p.TyreOtRR,
                        RideHeightFL = p.RideHeightFL, RideHeightFR = p.RideHeightFR,
                        RideHeightRL = p.RideHeightRL, RideHeightRR = p.RideHeightRR,
                        GLat = p.GLat, GLong = p.GLong, GVert = p.GVert,
                        WheelSpeedFL = p.WheelSpeedFL, WheelSpeedFR = p.WheelSpeedFR,
                        WheelSpeedRL = p.WheelSpeedRL, WheelSpeedRR = p.WheelSpeedRR,
                        Fuel = p.Fuel, VirtualEnergy = p.VirtualEnergy,
                        SuspFL = p.SuspFL, SuspFR = p.SuspFR, SuspRL = p.SuspRL, SuspRR = p.SuspRR,
                        BrakeForceFL = p.BrakeForceFL, BrakeForceFR = p.BrakeForceFR,
                        BrakeForceRL = p.BrakeForceRL, BrakeForceRR = p.BrakeForceRR,
                        Regen = p.Regen, Tc = p.Tc, Gear = p.Gear
                    }).ToList();

                ComputeDistance(pts);
                if ((ChkRideHeight.IsChecked == true || ChkRake.IsChecked == true) && ChkRhSmooth.IsChecked == true)
                    SmoothRideHeight(pts, RideHeightSmoothSec);
                if (ChkSusp.IsChecked == true && ChkRhSmooth.IsChecked == true)
                    SmoothSuspension(pts, RideHeightSmoothSec);
                if (ChkHideShifts.IsChecked == true)
                {
                    MedianFilter(pts, p => p.Throttle * 100.0, (p, v) => p.Throttle = v / 100.0, 0.30);
                    MedianFilter(pts, p => p.Brake * 100.0, (p, v) => p.Brake = v / 100.0, 0.30);
                }

                entries.Add(new ComparisonEntry
                {
                    Label = $"L{li.LapNumber} • {li.LapTimeFormatted}",
                    TrackName = _currentTrackName,
                    CarName = "current session",
                    Points = pts,
                    IsSaved = false,
                    SourceItem = li
                });
            }
            else if (src is SavedLapListItem si)
            {
                var saved = _savedLaps.FirstOrDefault(x => x.Path == si.FilePath).Lap;
                if (saved == null) continue;

                var ptsSaved = saved.Points.Select(sp => new TelemetryPoint
                {
                    Time = sp.T, Speed = sp.S, Throttle = sp.Th, Brake = sp.Br,
                    Steering = sp.St, RPM = sp.R,
                    SoC = sp.SoC,
                    ErsPower = sp.Ers,
                    TyrePressFL = sp.Tp1, TyrePressFR = sp.Tp2, TyrePressRL = sp.Tp3, TyrePressRR = sp.Tp4,
                    TyreTempFL = sp.Tt1, TyreTempFR = sp.Tt2, TyreTempRL = sp.Tt3, TyreTempRR = sp.Tt4,
                    TyreWearFL = sp.Tw1, TyreWearFR = sp.Tw2, TyreWearRL = sp.Tw3, TyreWearRR = sp.Tw4,
                    BrakeTempFL = sp.Bt1, BrakeTempFR = sp.Bt2, BrakeTempRL = sp.Bt3, BrakeTempRR = sp.Bt4,
                    BrakeWearFL = sp.Bw1, BrakeWearFR = sp.Bw2, BrakeWearRL = sp.Bw3, BrakeWearRR = sp.Bw4,
                    TyreRimFL = sp.Rt1, TyreRimFR = sp.Rt2, TyreRimRL = sp.Rt3, TyreRimRR = sp.Rt4,
                    TyreInFL = sp.Zi1, TyreInFR = sp.Zi2, TyreInRL = sp.Zi3, TyreInRR = sp.Zi4,
                    TyreCtFL = sp.Zc1, TyreCtFR = sp.Zc2, TyreCtRL = sp.Zc3, TyreCtRR = sp.Zc4,
                    TyreOtFL = sp.Zo1, TyreOtFR = sp.Zo2, TyreOtRL = sp.Zo3, TyreOtRR = sp.Zo4,
                    RideHeightFL = sp.Rh1, RideHeightFR = sp.Rh2, RideHeightRL = sp.Rh3, RideHeightRR = sp.Rh4,
                    GLat = sp.GLat, GLong = sp.GLong, GVert = sp.GVert,
                    WheelSpeedFL = sp.Ws1, WheelSpeedFR = sp.Ws2, WheelSpeedRL = sp.Ws3, WheelSpeedRR = sp.Ws4,
                    Fuel = sp.Fuel, VirtualEnergy = sp.VE,
                    SuspFL = sp.Sp1, SuspFR = sp.Sp2, SuspRL = sp.Sp3, SuspRR = sp.Sp4,
                    BrakeForceFL = sp.Bf1, BrakeForceFR = sp.Bf2, BrakeForceRL = sp.Bf3, BrakeForceRR = sp.Bf4,
                    Regen = sp.Rg, Tc = sp.Tc, Gear = sp.Gr,
                    MapX = sp.X, MapY = sp.Y
                }).ToList();

                ComputeDistance(ptsSaved);
                if ((ChkRideHeight.IsChecked == true || ChkRake.IsChecked == true) && ChkRhSmooth.IsChecked == true)
                    SmoothRideHeight(ptsSaved, RideHeightSmoothSec);
                if (ChkSusp.IsChecked == true && ChkRhSmooth.IsChecked == true)
                    SmoothSuspension(ptsSaved, RideHeightSmoothSec);
                if (ChkHideShifts.IsChecked == true)
                {
                    MedianFilter(ptsSaved, p => p.Throttle * 100.0, (p, v) => p.Throttle = v / 100.0, 0.30);
                    MedianFilter(ptsSaved, p => p.Brake * 100.0, (p, v) => p.Brake = v / 100.0, 0.30);
                }

                entries.Add(new ComparisonEntry
                {
                    Label = $"L{saved.LapNumber} • {TimeSpan.FromSeconds(saved.LapTimeSeconds).ToString(@"hh\:mm\:ss\.fff")}",
                    TrackName = saved.TrackName,
                    CarName = saved.CarName,
                    Points = ptsSaved,
                    IsSaved = true,
                    SourceItem = si
                });
            }
            CursorSlider.Visibility = (_activeTab != "stint" && entries.Count > 0)
                                    ? Visibility.Visible
                                    : Visibility.Collapsed;           
        }

        DrawChart(entries);
        CursorSlider.Visibility = (_activeTab != "stint" && entries.Count > 0)
                                ? Visibility.Visible
                                : Visibility.Collapsed;
        RefreshTrackMap();
    }

    private void UpdateComparison()
    {
        if (_suppressSelectionEvents) return;

        var entries = new List<ComparisonEntry>();
        var refTrack = _currentTrackName;

        // Giri della sessione corrente
        foreach (LapInfo li in LapList.SelectedItems)
        {
            var pts = _allPoints
                .Where(p => p.Time >= li.StartTime && p.Time <= li.EndTime)
                .Select(p => new TelemetryPoint
                {
                    Time = p.Time - li.StartTime,
                    Speed = p.Speed, Throttle = p.Throttle, Brake = p.Brake,
                    Steering = p.Steering, RPM = p.RPM
                }).ToList();

            ComputeDistance(pts);   // <-- CALCOLA LA DISTANZA PER IL GIRO DI SESSIONE
            if (ChkHideShifts.IsChecked == true)
            {
                MedianFilter(pts, p => p.Throttle * 100.0, (p, v) => p.Throttle = v / 100.0, 0.30);
                MedianFilter(pts, p => p.Brake * 100.0, (p, v) => p.Brake = v / 100.0, 0.30);
            }

            entries.Add(new ComparisonEntry
            {
                Label = $"L{li.LapNumber} • {li.LapTimeFormatted}",
                TrackName = _currentTrackName,
                CarName = "current session",
                Points = pts,
                IsSaved = false,
                SourceItem = li
            });
        }

        // Giri salvati
        var toRemove = new List<SavedLapListItem>();

        foreach (SavedLapListItem item in SavedList.SelectedItems)
        {
            var saved = _savedLaps.FirstOrDefault(x => x.Path == item.FilePath).Lap;
            if (saved == null) continue;

            // Verifica tracciato (rete di sicurezza: normalmente la lista è già filtrata)
            if (!string.IsNullOrWhiteSpace(refTrack) && !SavedLapStore.SameTrack(refTrack, saved.TrackName))
            {
                MessageBox.Show(
                    $"This saved lap is from a different track and will not be added to the comparison.\n\n" +
                    $"Reference: {refTrack}\n" +
                    $"Saved lap: {saved.TrackName}",
                    "Different track",
                    MessageBoxButton.OK, MessageBoxImage.Warning);

                toRemove.Add(item);   // lo rimuoveremo DOPO il foreach
                continue;             // non aggiungerlo al confronto
            }

            if (string.IsNullOrWhiteSpace(refTrack)) refTrack = saved.TrackName;

            var ptsSaved = saved.Points.Select(sp => new TelemetryPoint
            {
                Time = sp.T, Speed = sp.S, Throttle = sp.Th, Brake = sp.Br,
                Steering = sp.St, RPM = sp.R
            }).ToList();

            ComputeDistance(ptsSaved);

            if (ChkHideShifts.IsChecked == true)
            {
                MedianFilter(ptsSaved, p => p.Throttle * 100.0, (p, v) => p.Throttle = v / 100.0, 0.30);
                MedianFilter(ptsSaved, p => p.Brake * 100.0, (p, v) => p.Brake = v / 100.0, 0.30);
            }

            entries.Add(new ComparisonEntry
            {
                Label = $"L{saved.LapNumber} • {TimeSpan.FromSeconds(saved.LapTimeSeconds).ToString(@"hh\:mm\:ss\.fff")}",
                TrackName = saved.TrackName,
                CarName = saved.CarName,
                Points = ptsSaved,
                IsSaved = true,
                SourceItem = item
            });
        }

        // Rimuovi gli elementi non coerenti DOPO il foreach (evita il crash)
        if (toRemove.Count > 0)
        {
            _suppressSelectionEvents = true;
            foreach (var it in toRemove)
                SavedList.SelectedItems.Remove(it);
            _suppressSelectionEvents = false;
        }

        if (entries.Count > 2)
            entries = entries.Take(2).ToList();

        // Reset evidenziazioni
        foreach (var li in _lapInfos) li.RowBg = new SolidColorBrush(Colors.Transparent);
        foreach (var si in _savedItems) si.RowBg = new SolidColorBrush(Colors.Transparent);

        // Evidenzia con il colore della traccia i giri attualmente in confronto
        for (int gi = 0; gi < entries.Count; gi++)
        {
            var tint = new SolidColorBrush(Color.FromArgb(255, LapColors[gi].R, LapColors[gi].G, LapColors[gi].B));
            if (entries[gi].SourceItem is LapInfo li2) li2.RowBg = tint;
            else if (entries[gi].SourceItem is SavedLapListItem si2) si2.RowBg = tint;
        }

        LapList.Items.Refresh();
        SavedList.Items.Refresh();

        DrawChart(entries);
    } 

    // ---------- SALVATAGGIO ----------
    private void SaveLap_Click(object sender, RoutedEventArgs e)
    {
        // Pattern matching: se SelectedItems[0] non è un LapInfo, esce subito.
        // In questo modo lapInfo è garantito non-null dal compilatore.
        var sessionLaps = _comparison.OfType<LapInfo>().ToList();
        if (sessionLaps.Count == 0)
        {
            MessageBox.Show("Click the lap you want to save first (it gets the colored bar).",
                            "No lap", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (sessionLaps.Count > 1)
        {
            MessageBox.Show("Keep only one session lap in the comparison to save it.",
                            "Too many laps", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var lapInfo = sessionLaps[0];

        // Estrai i punti del giro e normalizzali a tempo 0
        var lapPoints = _allPoints
            .Where(p => p.Time >= lapInfo.StartTime && p.Time <= lapInfo.EndTime)
            .Select(p => new TelemetryPoint
            {
                Time = p.Time - lapInfo.StartTime,
                Speed = p.Speed, Throttle = p.Throttle, Brake = p.Brake,
                Steering = p.Steering, RPM = p.RPM,
                SoC = p.SoC,
                ErsPower = p.ErsPower,
                TyreTempFL = p.TyreTempFL, TyreTempFR = p.TyreTempFR,
                TyreTempRL = p.TyreTempRL, TyreTempRR = p.TyreTempRR,
                TyrePressFL = p.TyrePressFL, TyrePressFR = p.TyrePressFR,
                TyrePressRL = p.TyrePressRL, TyrePressRR = p.TyrePressRR,
                TyreWearFL = p.TyreWearFL, TyreWearFR = p.TyreWearFR,
                TyreWearRL = p.TyreWearRL, TyreWearRR = p.TyreWearRR,
                BrakeWearFL = p.BrakeWearFL, BrakeWearFR = p.BrakeWearFR,
                BrakeWearRL = p.BrakeWearRL, BrakeWearRR = p.BrakeWearRR,
                BrakeTempFL = p.BrakeTempFL, BrakeTempFR = p.BrakeTempFR,
                BrakeTempRL = p.BrakeTempRL, BrakeTempRR = p.BrakeTempRR,
                TyreRimFL = p.TyreRimFL, TyreRimFR = p.TyreRimFR, TyreRimRL = p.TyreRimRL, TyreRimRR = p.TyreRimRR,
                TyreInFL = p.TyreInFL, TyreInFR = p.TyreInFR, TyreInRL = p.TyreInRL, TyreInRR = p.TyreInRR,
                TyreCtFL = p.TyreCtFL, TyreCtFR = p.TyreCtFR, TyreCtRL = p.TyreCtRL, TyreCtRR = p.TyreCtRR,
                TyreOtFL = p.TyreOtFL, TyreOtFR = p.TyreOtFR, TyreOtRL = p.TyreOtRL, TyreOtRR = p.TyreOtRR,
                RideHeightFL = p.RideHeightFL, RideHeightFR = p.RideHeightFR,
                RideHeightRL = p.RideHeightRL, RideHeightRR = p.RideHeightRR,
                GLat = p.GLat, GLong = p.GLong, GVert = p.GVert,
                WheelSpeedFL = p.WheelSpeedFL, WheelSpeedFR = p.WheelSpeedFR,
                WheelSpeedRL = p.WheelSpeedRL, WheelSpeedRR = p.WheelSpeedRR,
                Fuel = p.Fuel, VirtualEnergy = p.VirtualEnergy,
                SuspFL = p.SuspFL, SuspFR = p.SuspFR, SuspRL = p.SuspRL, SuspRR = p.SuspRR,
                BrakeForceFL = p.BrakeForceFL, BrakeForceFR = p.BrakeForceFR,
                BrakeForceRL = p.BrakeForceRL, BrakeForceRR = p.BrakeForceRR,
                Regen = p.Regen, Tc = p.Tc, Gear = p.Gear,
                MapX = p.MapX, MapY = p.MapY
            })
            .ToList();

        if (lapPoints.Count < 2)
        {
            MessageBox.Show("The selected lap does not have enough data.", "Error",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var filePath = _selectedFile ?? "";

        var meta = _reader.ReadMetadata(filePath);
        string carName = DetectCarName(meta);
        var dlg = new SaveLapDialog(
            track: _currentTrackName,
            car: carName,
            carClass: SuggestCarClass(carName, lapPoints),
            date: DetectDate(meta, filePath),
            lapInfo: $"Lap {lapInfo.LapNumber}   •   " + TimeSpan.FromSeconds(lapInfo.LapTime).ToString(@"hh\:mm\:ss\.fff")
        );

        if (dlg.ShowDialog() != true || !dlg.Confirmed) return;

        var saved = new SavedLap
        {
            TrackName = dlg.TrackName,
            CarName = dlg.CarName,
            CarClass = dlg.CarClass,
            LapNumber = lapInfo.LapNumber,
            LapTimeSeconds = lapInfo.LapTime,
            LapDateIso = dlg.LapDate,
            SavedAtIso = DateTime.Now.ToString("s"),
            Note = dlg.Note,
            Points = DownsampleForSave(lapPoints, 4000)
        };

        try
        {
            var path = _store.Save(saved);
            RefreshSavedList();
            StatusText.Text = $"Lap saved: {System.IO.Path.GetFileName(path)}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Error saving lap", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }


    private void DeleteSavedLap_Click(object sender, RoutedEventArgs e)
    {
        var toDelete = _comparison.OfType<SavedLapListItem>().ToList();
        if (toDelete.Count == 0)
        {
            MessageBox.Show("Click the saved lap(s) you want to delete first (they get the colored bar).",
                            "No selection",
                            MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        int count = toDelete.Count;
        string message = count == 1
            ? "Are you sure you want to delete the selected saved lap?\nThis action cannot be undone."
            : $"Are you sure you want to delete {count} saved laps?\nThis action cannot be undone.";

        var confirm = MessageBox.Show(message, "Confirm deletion",
                                    MessageBoxButton.YesNo, MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes) return;

        int deleted = 0;
        var errors = new List<string>();

        foreach (var item in toDelete)
        {
            try
            {
                if (System.IO.File.Exists(item.FilePath))
                {
                    System.IO.File.Delete(item.FilePath);
                    deleted++;
                }
            }
            catch (Exception ex)
            {
                errors.Add($"{System.IO.Path.GetFileName(item.FilePath)}: {ex.Message}");
            }
        }

        // Aggiorna la lista e il grafico
        RefreshSavedList();
        //UpdateComparison();

        StatusText.Text = errors.Count == 0
            ? $"Deleted {deleted} saved lap(s)."
            : $"Deleted {deleted} lap(s), {errors.Count} error(s).";

        if (errors.Count > 0)
        {
            MessageBox.Show("Some files could not be deleted:\n\n" + string.Join("\n", errors),
                            "Deletion errors",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static void SetRowBg(object src, SolidColorBrush brush)
    {
        if (src is LapInfo l) l.RowBg = brush;
        else if (src is SavedLapListItem s) s.RowBg = brush;
    }

    // Propone la classe della vettura: il file telemetrico non la contiene, quindi la si deduce.
    // 1) stessa vettura già salvata in libreria: riusa l'ultima classe scelta dall'utente;
    // 2) altrimenti dai dati: SoC che varia = ibrido (Hypercar, LMH/LMDh dal costruttore nel nome);
    //    senza ibrido ma con energia virtuale = GT3; negli altri casi "Other".
    // È solo un suggerimento: l'utente può cambiarlo nella finestra di salvataggio.
    private string SuggestCarClass(string carName, List<TelemetryPoint> pts)
    {
        bool hybrid = pts.Count > 1 && pts.Max(p => p.SoC) - pts.Min(p => p.SoC) > 1e-4;
        bool hasVe = pts.Count > 1 && pts.Max(p => p.VirtualEnergy) - pts.Min(p => p.VirtualEnergy) > 1e-4;

        string cls;
        if (hybrid)
        {
            string n = carName.ToLowerInvariant();
            string[] lmdh = { "porsche", "cadillac", "bmw", "alpine", "acura", "lamborghini", "genesis" };
            cls = lmdh.Any(n.Contains) ? "Hypercar LMDh" : "Hypercar LMH";
        }
        else cls = hasVe ? "GT3" : "Other";

        // I dati sono più affidabili della libreria: i giri salvati con versioni precedenti hanno quasi tutti
        // "Hypercar LMH" per errore. La libreria serve solo se dai dati non si capisce (classe "Other").
        if (cls == "Other")
        {
            var known = _savedLaps
                .Where(x => !string.IsNullOrWhiteSpace(x.Lap.CarClass)
                            && string.Equals(x.Lap.CarName, carName, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Lap.SavedAtIso)
                .FirstOrDefault();
            if (known.Lap != null)
            {
                AppLog.Info($"Car class for '{carName}': '{known.Lap.CarClass}' (data inconclusive, from saved library)");
                return known.Lap.CarClass;
            }
        }

        AppLog.Info($"Car class for '{carName}': '{cls}' (deduced: hybrid={hybrid}, virtualEnergy={hasVe})");
        return cls;
    }

    private string CurrentRefTrack()
    {
        if (!string.IsNullOrWhiteSpace(_currentTrackName)) return _currentTrackName;
        foreach (var o in _comparison)
            if (o is SavedLapListItem s) return s.TrackName;
        return "";
    }

    private void RefreshSavedList()
    {
        _savedLaps = _store.LoadAll();   // lista completa (serve per il lookup in UpdateComparison)

        // Mostra solo i giri coerenti col tracciato corrente.
        // Se non c'è un tracciato di riferimento (nessun duckdb), mostra tutti.
        var visible = _savedLaps
            .Where(x => string.IsNullOrWhiteSpace(_currentTrackName)
                        || SavedLapStore.SameTrack(_currentTrackName, x.Lap.TrackName))
            // Dal più veloce al più lento; i giri senza tempo valido in fondo, a parità prima il più recente
            .OrderBy(x => x.Lap.LapTimeSeconds <= 0)
            .ThenBy(x => x.Lap.LapTimeSeconds)
            .ThenByDescending(x => x.Lap.LapDateIso)
            .Select(x => new SavedLapListItem
            {
                FilePath = x.Path,
                TrackName = x.Lap.TrackName,
                CarName = x.Lap.CarName,
                DisplayDate = x.Lap.LapDateIso,
                LapNumber = x.Lap.LapNumber,
                LapTimeFormatted = TimeSpan.FromSeconds(x.Lap.LapTimeSeconds).ToString(@"hh\:mm\:ss\.fff")
            }).ToList();

        SavedList.ItemsSource = visible;
        _savedItems = visible;
        ApplySavedFilter();   // il filtro di ricerca resta attivo dopo l'aggiornamento della lista
        // I giri salvati vengono ricreati: scarta dal confronto quelli non più presenti
        _comparison.RemoveAll(o => o is SavedLapListItem s && !_savedItems.Contains(s));
        ApplyComparisonState();
    }

    // ---- Ricerca nei giri salvati (casella a scomparsa) ----
    private void SavedSearchIcon_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (SavedSearchBox.Visibility == Visibility.Visible) CloseSavedSearch();
        else { SavedSearchBox.Visibility = Visibility.Visible; SavedSearchBox.Focus(); }
    }

    private void CloseSavedSearch()
    {
        SavedSearchBox.Text = "";                      // azzera anche il filtro
        SavedSearchBox.Visibility = Visibility.Collapsed;
    }

    private void SavedSearchBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape) { CloseSavedSearch(); e.Handled = true; }
    }

    private void SavedSearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplySavedFilter();

    // Il filtro agisce solo sulla vista: l'elenco completo (_savedItems) e i giri già scelti per il confronto restano intatti
    private string _savedTrackFilter = "";   // tracciato a cui è limitata la lista dei giri salvati ("" = nessun limite)

    private void ApplySavedFilter()
    {
        if (SavedSearchBox == null || SavedList?.ItemsSource == null) return;
        var view = System.Windows.Data.CollectionViewSource.GetDefaultView(SavedList.ItemsSource);
        if (view == null) return;
        var words = SavedSearchBox.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        string trackOnly = _savedTrackFilter;
        view.Filter = (words.Length == 0 && trackOnly == "") ? null : o =>
        {
            if (o is not SavedLapListItem it) return true;
            if (trackOnly != "" && !SavedLapStore.SameTrack(trackOnly, it.TrackName)) return false;
            string hay = $"{it.CarName} {it.TrackName} {it.DisplayDate} {it.LapTimeFormatted} L{it.LapNumber}";
            return words.All(w => hay.Contains(w, StringComparison.OrdinalIgnoreCase));
        };
        view.Refresh();
        SavedSearchIcon.Foreground = words.Length == 0 ? new SolidColorBrush(Color.FromRgb(160, 160, 165))
                                                       : new SolidColorBrush(Color.FromRgb(255, 205, 60));   // giallo: filtro attivo
    }

    private void Tab_Click(object sender, RoutedEventArgs e)
    {
        string prevTab = _activeTab;
        // Il cursore ha un'unica posizione in metri, condivisa fra le schede: la si salva uscendo da un grafico
        // (lo slider vale rispetto alla finestra di zoom corrente) e la si ripristina entrando in un altro.
        if (prevTab != "lines" && prevTab != "stint" && _xSpan > 0)
            _lnCursorDist = _xLo + CursorSlider.Value / 1000.0 * _xSpan;
        bool wasChart = prevTab == "car" || prevTab == "tyres" || prevTab == "brakes";
        _activeTab = RbTabCar.IsChecked == true ? "car"
                   : RbTabTyres.IsChecked == true ? "tyres"
                   : RbTabBrakes.IsChecked == true ? "brakes"
                   : RbTabLines.IsChecked == true ? "lines"
                   : "stint";
        // Lo zoom si conserva passando da un grafico alla mappa e viceversa: è lo stesso tratto di giro (in metri)
        bool isChart = _activeTab == "car" || _activeTab == "tyres" || _activeTab == "brakes";
        if (wasChart && _activeTab == "lines")
        {
            _lnFit = true;
            if (_viewHi - _viewLo > 5) { _lnWinLo = _viewLo; _lnWinHi = _viewHi; } else _lnWinLo = _lnWinHi = 0;
        }
        else if (prevTab == "lines" && isChart)
        {
            if (_lnS > _lnFitS * 1.3 && _lnDHi - _lnDLo > 5) { _viewLo = _lnDLo; _viewHi = _lnDHi; }
            else _viewLo = _viewHi = 0;
            AppLog.Info($"[Zoom] Circuit -> {_activeTab}: map scale {_lnS:F3} (fit {_lnFitS:F3}), stretch {_lnDLo:F0}..{_lnDHi:F0} m -> chart zoom {_viewLo:F0}..{_viewHi:F0} m");
        }
        OptionsPanel.Visibility = _activeTab == "car" ? Visibility.Visible : Visibility.Collapsed;
        LinesOptionsPanel.Visibility = _activeTab == "lines" ? Visibility.Visible : Visibility.Collapsed;
        if (_activeTab != "lines" && _activeTab != "stint" && (prevTab == "lines" || prevTab == "stint") && _lnCursorDist >= 0)
            _cursorRestore = _lnCursorDist;
        StintOptionsPanel.Visibility = _activeTab == "stint" ? Visibility.Visible : Visibility.Collapsed;
        ApplyComparisonState();
    }
}
    