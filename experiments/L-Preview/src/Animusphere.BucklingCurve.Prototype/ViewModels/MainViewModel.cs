using System.ComponentModel;
using System.Runtime.CompilerServices;
using Animusphere.BucklingCurve.Prototype.Model;

namespace Animusphere.BucklingCurve.Prototype.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged, IModeViewLink
{
    private BucklingCurveDataset _selectedDataset;
    private bool _logX = true;
    private bool _logY;
    private bool _showCandidates = true;
    private bool _showMarkers = true;
    private string _selectionText = "Click a point to select it. Wheel = zoom, drag = pan, double-click = reset.";
    private string _linkText = "3D mode link: no receiver connected (interface only).";

    public MainViewModel()
    {
        Datasets = SyntheticDatasetFactory.CreateAll();
        _selectedDataset = Datasets[0];
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public IReadOnlyList<BucklingCurveDataset> Datasets { get; }

    /// <summary>Last request delivered through <see cref="IModeViewLink"/>; a future 3D viewer replaces this sink.</summary>
    public ModeLinkRequest? LastRequest { get; private set; }

    public BucklingCurveDataset SelectedDataset
    {
        get => _selectedDataset;
        set
        {
            if (Set(ref _selectedDataset, value))
            {
                LastRequest = null;
                SelectionText = "Click a point to select it. Wheel = zoom, drag = pan, double-click = reset.";
                LinkText = "3D mode link: no receiver connected (interface only).";
            }
        }
    }

    public bool LogX { get => _logX; set => Set(ref _logX, value); }
    public bool LogY { get => _logY; set => Set(ref _logY, value); }
    public bool ShowCandidates { get => _showCandidates; set => Set(ref _showCandidates, value); }
    public bool ShowMarkers { get => _showMarkers; set => Set(ref _showMarkers, value); }
    public string SelectionText { get => _selectionText; private set => Set(ref _selectionText, value); }
    public string LinkText { get => _linkText; private set => Set(ref _linkText, value); }

    public void OnPointSelected(ModeLinkRequest? request)
    {
        LastRequest = request;
        if (request is null)
        {
            SelectionText = "No selection.";
            LinkText = "3D mode link: selection cleared.";
            return;
        }

        string len = $"{LengthKindText.Symbol(request.LengthKind)} = {request.LengthMm:G6} mm ({(request.LengthKind == LengthKind.HalfWavelength ? "half-wavelength" : "member length")})";
        string value = request.LoadFactor is { } v ? $"load factor {v:G6}" : "load factor n/a";
        SelectionText = $"Selected: mode {request.ModeNumber}, point #{request.PointIndex}, {len}, {value}, status {request.Status}"
            + (request.IsSynthetic ? " [Synthetic]" : string.Empty)
            + (string.IsNullOrEmpty(request.Note) ? string.Empty : $" \u2014 {request.Note}");
        LinkText = request.HasModeData
            ? $"3D mode link: request ready for dataset {request.DatasetId}, mode {request.ModeNumber}, {len} (no 3D receiver connected)."
            : $"3D mode link: no modal data available for a {request.Status} point.";
    }

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }
}
