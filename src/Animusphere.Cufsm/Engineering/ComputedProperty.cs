namespace Animusphere.Cufsm.Engineering;

/// <summary>
/// Represents an engineering property whose availability depends on section topology or method scope.
/// Unavailable properties MUST be represented with IsAvailable == false, Value == null, and an explicit reason;
/// never disguise unavailable values as 0 or NaN.
/// </summary>
public sealed record ComputedProperty<T> where T : struct
{
    private ComputedProperty(bool isAvailable, T? value, string unit, string method, string? unavailableReason)
    {
        IsAvailable = isAvailable;
        Value = value;
        Unit = unit;
        Method = method;
        UnavailableReason = unavailableReason;
    }

    public bool IsAvailable { get; }
    public T? Value { get; }
    public string Unit { get; }
    public string Method { get; }
    public string? UnavailableReason { get; }

    public static ComputedProperty<T> Available(T value, string unit, string method)
    {
        if (string.IsNullOrWhiteSpace(unit))
        {
            throw new ArgumentException("Unit must be provided.", nameof(unit));
        }

        if (string.IsNullOrWhiteSpace(method))
        {
            throw new ArgumentException("Calculation method must be recorded.", nameof(method));
        }

        if (value is double d && !double.IsFinite(d))
        {
            throw new ArgumentOutOfRangeException(nameof(value), d, "Available numeric property cannot be NaN or Infinity; use Unavailable instead.");
        }

        return new ComputedProperty<T>(true, value, unit, method, null);
    }

    public static ComputedProperty<T> Unavailable(string unit, string method, string reason)
    {
        if (string.IsNullOrWhiteSpace(unit))
        {
            throw new ArgumentException("Unit must be provided.", nameof(unit));
        }

        if (string.IsNullOrWhiteSpace(method))
        {
            throw new ArgumentException("Calculation method must be recorded.", nameof(method));
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("An explicit reason is required when a property is unavailable.", nameof(reason));
        }

        return new ComputedProperty<T>(false, null, unit, method, reason);
    }
}
