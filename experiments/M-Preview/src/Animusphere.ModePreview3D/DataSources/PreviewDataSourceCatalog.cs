using Animusphere.Cufsm.Contracts;
using Animusphere.ModePreview3D.Contracts;

namespace Animusphere.ModePreview3D.DataSources;

/// <summary>
/// Unified preview data catalog combining read-only frozen MATLAB fixtures and clearly labeled
/// synthetic Task D + Task F preview modes.
/// </summary>
public sealed class PreviewDataSourceCatalog : IBucklingModePreviewDataSource
{
    private readonly FrozenMatlabFixtureLoader _frozenLoader;
    private readonly SyntheticPreviewModeFactory _syntheticFactory;

    public PreviewDataSourceCatalog(string? fixtureHintPath = null)
    {
        _frozenLoader = new FrozenMatlabFixtureLoader(fixtureHintPath);
        _syntheticFactory = new SyntheticPreviewModeFactory();
    }

    public FrozenMatlabFixtureLoader FrozenLoader => _frozenLoader;
    public SyntheticPreviewModeFactory SyntheticFactory => _syntheticFactory;

    public IReadOnlyList<ModePreviewCaseDescriptor> GetAvailableCases()
    {
        var list = new List<ModePreviewCaseDescriptor>();
        list.AddRange(_frozenLoader.GetDescriptors());
        list.AddRange(_syntheticFactory.GetDescriptors());
        return list;
    }

    public ModePreviewInputPackage LoadCase(
        string caseKey,
        int modeIndex,
        EndConditionKind? overrideEndCondition,
        int longitudinalSegmentsPerHalfWave,
        int transverseSegmentsPerStrip,
        bool reverseLongitudinalDisplay,
        CancellationToken cancellationToken = default)
    {
        if (_frozenLoader.CanHandle(caseKey))
        {
            // Frozen official_batchcufsm5 is a HalfWavelength (S-S, m=[1]) fixture.
            return _frozenLoader.LoadPreset(
                caseKey,
                modeIndex,
                longitudinalSegmentsPerHalfWave,
                transverseSegmentsPerStrip,
                cancellationToken);
        }

        if (_syntheticFactory.CanHandle(caseKey))
        {
            return _syntheticFactory.CreateCase(
                caseKey,
                modeIndex,
                overrideEndCondition,
                longitudinalSegmentsPerHalfWave,
                transverseSegmentsPerStrip,
                reverseLongitudinalDisplay);
        }

        throw new KeyNotFoundException($"Preview case '{caseKey}' was not found in frozen or synthetic catalogs.");
    }
}
