using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace Animusphere.Desktop.Shell.Views;

public partial class ShortcutsWindow : Window
{
    public ShortcutsWindow()
        : this(isEnglish: false)
    {
    }

    public ShortcutsWindow(bool isEnglish)
    {
        InitializeComponent();
        Title = isEnglish ? "Keyboard Shortcuts & Quick Guide" : "快捷键与操作说明";
        HeaderTitle.Text = isEnglish ? "Keyboard Shortcuts" : "键盘快捷键";
        HeaderSubtitle.Text = isEnglish
            ? "Single-key shortcuts pause automatically while editing text inside input fields."
            : "在输入框中编辑参数时，单键及文本编辑快捷键将自动保留给文本框。";
        CloseButton.Content = isEnglish ? "Close" : "关闭";

        (string Key, string Desc)[] items = isEnglish
            ? [
                ("Ctrl + N", "New project"),
                ("Ctrl + O", "Open project"),
                ("Ctrl + S", "Save project"),
                ("Ctrl + Shift + S", "Save project as..."),
                ("Ctrl + Z / Ctrl + Y", "Undo / Redo mesh subdivision edit"),
                ("Delete", "Delete selected node or strip (Custom Section)"),
                ("Esc", "Cancel active tool or clear selection"),
                ("F", "Fit section / reset view to viewport"),
                ("F5", "Start elastic buckling analysis"),
                ("Shift + F5", "Cancel running analysis"),
                ("Ctrl + 1 / 2 / 3", "Switch workspace: Section / Curve / 3D Mode"),
                ("R (in 3D view)", "Reset 3D camera viewpoint"),
                ("Left / Right click (Mesh Edit)", "Add / reduce subdivisions on hovered plate"),
                ("Wheel / Right-drag (2D & 3D)", "Zoom and pan / orbit viewport"),
                ("F1", "Show keyboard shortcuts")
              ]
            : [
                ("Ctrl + N", "新建工程"),
                ("Ctrl + O", "打开工程"),
                ("Ctrl + S", "保存工程"),
                ("Ctrl + Shift + S", "工程另存为"),
                ("Ctrl + Z / Ctrl + Y", "撤销 / 重做网格分段编辑"),
                ("Delete", "删除自定义截面中所选节点或单元"),
                ("Esc", "取消当前工具或清除选点"),
                ("F", "视图适应窗口"),
                ("F5", "开始有限条屈曲计算"),
                ("Shift + F5", "取消正在进行的计算"),
                ("Ctrl + 1 / 2 / 3", "切换工作区：截面编辑 / 特征曲线 / 三维模态"),
                ("R（三维视图）", "重置三维视角"),
                ("左键 / 右键（网格编辑）", "增加 / 减少悬停板件网格分段"),
                ("滚轮 / 右键拖动", "缩放与平移二维或三维视口"),
                ("F1", "打开快捷键说明")
              ];

        foreach (var (key, desc) in items)
        {
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("190,*"),
                ColumnSpacing = 12,
                Margin = new Thickness(4, 2)
            };

            var keyBadge = new Border
            {
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(8, 3),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock
                {
                    Text = key,
                    FontFamily = new FontFamily("Cascadia Mono, Consolas, Menlo, monospace"),
                    FontSize = 11.5,
                    FontWeight = FontWeight.SemiBold
                }
            };
            keyBadge.Bind(Border.BackgroundProperty, keyBadge.GetResourceObservable("SurfaceSubtleBrush"));
            keyBadge.Bind(Border.BorderBrushProperty, keyBadge.GetResourceObservable("BorderSubtleBrush"));
            row.Children.Add(keyBadge);

            var descBlock = new TextBlock
            {
                Text = desc,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetColumn(descBlock, 1);
            row.Children.Add(descBlock);

            ShortcutRows.Children.Add(row);
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
