using System.Collections;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace Animusphere.Desktop.Editor;

/// <summary>
/// Minimal dependency-free MVVM base class implementing <see cref="INotifyPropertyChanged"/>
/// and <see cref="INotifyDataErrorInfo"/> for Avalonia compiled bindings.
/// </summary>
public abstract class ObservableEditorObject : INotifyPropertyChanged, INotifyDataErrorInfo
{
    private readonly Dictionary<string, List<string>> _errors = new(StringComparer.Ordinal);

    public event PropertyChangedEventHandler? PropertyChanged;

    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

    public bool HasErrors => _errors.Count > 0;

    public IEnumerable GetErrors(string? propertyName)
    {
        if (string.IsNullOrEmpty(propertyName))
        {
            return _errors.Values.SelectMany(list => list).ToArray();
        }

        return _errors.TryGetValue(propertyName, out List<string>? list)
            ? list.ToArray()
            : Array.Empty<string>();
    }

    protected bool SetProperty<T>(
        ref T storage,
        T value,
        [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(storage, value))
        {
            return false;
        }

        storage = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    protected void ReplaceErrors(IReadOnlyDictionary<string, IReadOnlyList<string>> newErrors)
    {
        var affected = new HashSet<string>(_errors.Keys, StringComparer.Ordinal);
        foreach (string key in newErrors.Keys)
        {
            affected.Add(key);
        }

        _errors.Clear();
        foreach (KeyValuePair<string, IReadOnlyList<string>> kv in newErrors)
        {
            if (kv.Value.Count > 0)
            {
                _errors[kv.Key] = [.. kv.Value];
            }
        }

        foreach (string property in affected)
        {
            ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(property));
        }

        OnPropertyChanged(nameof(HasErrors));
    }
}

/// <summary>
/// Lightweight synchronous command implementation for native Avalonia buttons.
/// </summary>
public sealed class EditorRelayCommand : ICommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    public EditorRelayCommand(Action execute, Func<bool>? canExecute = null)
    {
        ArgumentNullException.ThrowIfNull(execute);
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;

    public void Execute(object? parameter)
    {
        if (CanExecute(parameter))
        {
            _execute();
        }
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
