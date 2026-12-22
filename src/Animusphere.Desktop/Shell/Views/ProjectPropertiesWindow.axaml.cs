using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Animusphere.Desktop.Shell.Views;

public partial class ProjectPropertiesWindow : Window
{
    public ProjectPropertiesWindow()
    {
        InitializeComponent();
    }

    public ProjectPropertiesWindow(ShellViewModel shell)
        : this()
    {
        ArgumentNullException.ThrowIfNull(shell);
        DataContext = shell;
        bool isEn = shell.Localization.CurrentCultureCode == "en";
        Title = isEn ? "Project Properties" : "工程属性";
        HeadingText.Text = isEn ? "Model & Case Identification" : "工程与模型标识";
        FilePathLabel.Text = isEn ? "Project File" : "工程路径";
        FilePathValue.Text = shell.Workspace.CurrentSnapshot.ProjectFilePath
            ?? (isEn ? "(Unsaved project)" : "（尚未保存）");
        CloseButton.Content = isEn ? "Close" : "确定";
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
