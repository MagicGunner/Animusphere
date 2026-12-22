using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Animusphere.Desktop.Bootstrap;

public partial class MainWindow : Window
{
    private Shell.Views.ShellWorkspaceView? _shellView;

    public MainWindow()
        : this(new MainWindowViewModel())
    {
    }

    public MainWindow(MainWindowViewModel viewModel, Shell.Views.ShellWorkspaceView shell,
        Shell.ShellViewModel workspace, Shell.Views.ShellWindowClosingCoordinator closing)
        : this(viewModel)
    {
        _shellView = shell;
        Content = shell;
        Title = workspace.WindowTitle;
        workspace.PropertyChanged += OnTitleChanged;
        Closed += (_, _) => workspace.PropertyChanged -= OnTitleChanged;
        closing.Attach(this, workspace);

        // Keep content strictly inside visible monitor bounds when maximized on Windows high-DPI / multi-monitor setups.
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty || e.Property == OffScreenMarginProperty)
            {
                Padding = WindowState == WindowState.Maximized ? OffScreenMargin : new Thickness(0);
                _shellView?.NotifyWindowStateChanged(WindowState);
            }
        };

        void OnTitleChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (string.IsNullOrEmpty(args.PropertyName) || args.PropertyName == nameof(workspace.WindowTitle))
                Title = workspace.WindowTitle;
        }
    }

    public MainWindow(MainWindowViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _shellView is null)
        {
            return;
        }

        // Preserve native text editing / copy / paste / undo / delete whenever a text field has focus,
        // and never steal Delete from non-target interactive chrome controls (menus, combos, sliders, buttons).
        IInputElement? focused = FocusManager?.GetFocusedElement();
        bool isTextEditing = IsTextInputElement(focused);
        bool isNonTargetDeleteFocus = isTextEditing || IsNonTargetDeleteElement(focused);
        if (_shellView.TryHandleGlobalShortcut(e, isTextEditing, isNonTargetDeleteFocus))
        {
            e.Handled = true;
        }
    }

    private static bool IsTextInputElement(IInputElement? element)
    {
        if (element is TextBox or SelectableTextBlock or NumericUpDown)
        {
            return true;
        }

        if (element is Visual visual)
        {
            return visual.FindAncestorOfType<TextBox>() is not null
                || visual.FindAncestorOfType<SelectableTextBlock>() is not null
                || visual.FindAncestorOfType<NumericUpDown>() is not null;
        }

        return false;
    }

    private static bool IsNonTargetDeleteElement(IInputElement? element)
    {
        if (element is ComboBox or ComboBoxItem or Menu or MenuItem or Slider or CheckBox or RadioButton or ToggleButton or Button)
        {
            return true;
        }

        if (element is Visual visual)
        {
            return visual.FindAncestorOfType<ComboBox>() is not null
                || visual.FindAncestorOfType<MenuBase>() is not null
                || visual.FindAncestorOfType<Slider>() is not null;
        }

        return false;
    }
}
