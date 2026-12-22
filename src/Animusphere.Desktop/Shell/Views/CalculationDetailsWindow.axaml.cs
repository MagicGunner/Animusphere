using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Animusphere.Desktop.Shell.Views;

public partial class CalculationDetailsWindow : Window
{
    public CalculationDetailsWindow()
    {
        InitializeComponent();
    }

    public CalculationDetailsWindow(ShellViewModel shell)
        : this()
    {
        ArgumentNullException.ThrowIfNull(shell);
        DataContext = shell;
        bool isEn = shell.Localization.CurrentCultureCode == "en";
        Title = isEn ? "Calculation Details & Diagnostics" : "计算详情与诊断信息";
        TabProvenance.Header = isEn ? "Provenance & Hashes" : "结果溯源与校验";
        TabBackend.Header = isEn ? "Solver & Constraints" : "求解器与适用约束";
        TabLog.Header = isEn ? "Diagnostics & Log" : "诊断与事件日志";
        HeaderProjectProvenance.Text = isEn ? "Project & Result Provenance" : "工程与结果溯源";
        HeaderHashes.Text = isEn ? "Canonical Hashes & Run Binding" : "规范哈希与同次运行绑定";
        HeaderSolverScope.Text = isEn ? "Analysis Scope & Admission" : "分析适用范围与准入状态";
        CloseButton.Content = isEn ? "Close" : "关闭";
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
