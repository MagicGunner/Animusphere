using Animusphere.Desktop.Shell.Settings;
using Animusphere.Desktop.Shell.Toolbar;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace Animusphere.Desktop.Shell.Views;

public partial class ToolbarCustomizeWindow : Window
{
    private readonly bool _isEnglish;
    private readonly Dictionary<ToolbarGroupId, CheckBox> _groupChecks = [];
    private readonly List<ToolbarEntryConfig> _entries = [];

    public ToolbarConfiguration? ResultConfiguration { get; private set; }

    public ToolbarCustomizeWindow()
        : this(ToolbarConfiguration.CreateDefault(), isEnglish: false)
    {
    }

    public ToolbarCustomizeWindow(ToolbarConfiguration current, bool isEnglish)
    {
        InitializeComponent();
        _isEnglish = isEnglish;

        Title = isEnglish ? "Customize Toolbar" : "自定义工具栏";
        DisplayStyleHeader.Text = isEnglish ? "Display Style" : "显示方式";
        IconOnlyRadio.Content = isEnglish ? "Icons only" : "仅图标";
        IconAndTextRadio.Content = isEnglish ? "Icons and text" : "图标与文字";

        IconSizeHeader.Text = isEnglish ? "Icon Size" : "图标尺寸";
        CompactSizeRadio.Content = isEnglish ? "Compact (16 px)" : "紧凑 (16 px)";
        StandardSizeRadio.Content = isEnglish ? "Standard (20 px)" : "标准 (20 px)";

        GroupsHeader.Text = isEnglish ? "Visible Tool Groups" : "显示工具分组";
        CommandsHeader.Text = isEnglish ? "Commands & Order (select an item to reorder or toggle)" : "命令与顺序（选中项可调整顺序或显隐）";

        MoveUpButton.Content = isEnglish ? "Move Up" : "上移";
        MoveDownButton.Content = isEnglish ? "Move Down" : "下移";
        ToggleVisibleButton.Content = isEnglish ? "Show / Hide" : "显示 / 隐藏";
        AddSeparatorButton.Content = isEnglish ? "Add Separator" : "插入分隔线";
        RemoveSeparatorButton.Content = isEnglish ? "Remove Separator" : "删除分隔线";
        ResetDefaultButton.Content = isEnglish ? "Reset Default" : "恢复默认";
        CancelButton.Content = isEnglish ? "Cancel" : "取消";
        SaveButton.Content = isEnglish ? "Apply" : "应用";
        HintText.Text = isEnglish
            ? "Saved locally to user preferences; independent of project files."
            : "配置独立保存在本地用户设置中，不影响工程文件。";

        LoadFromConfig(current);
    }

    private void LoadFromConfig(ToolbarConfiguration config)
    {
        IconOnlyRadio.IsChecked = config.DisplayMode == ToolbarDisplayMode.IconOnly;
        IconAndTextRadio.IsChecked = config.DisplayMode == ToolbarDisplayMode.IconAndText;
        CompactSizeRadio.IsChecked = config.IconSize == ToolbarIconSize.Compact;
        StandardSizeRadio.IsChecked = config.IconSize == ToolbarIconSize.Standard;

        GroupsWrap.Children.Clear();
        _groupChecks.Clear();
        foreach (ToolbarGroupId group in Enum.GetValues<ToolbarGroupId>())
        {
            bool visible = !config.GroupVisibility.TryGetValue(group, out bool v) || v;
            var cb = new CheckBox
            {
                Content = ToolbarCommandCatalog.GetGroupLabel(group, _isEnglish),
                IsChecked = visible,
                Margin = new Thickness(0, 0, 14, 2)
            };
            _groupChecks[group] = cb;
            GroupsWrap.Children.Add(cb);
        }

        _entries.Clear();
        _entries.AddRange(config.Entries);
        // Ensure all known commands appear in the list so users can always re-enable hidden ones.
        var existingIds = new HashSet<string>(_entries.Where(e => !e.IsSeparator).Select(e => e.CommandId), StringComparer.Ordinal);
        foreach (ToolbarCommandDescriptor desc in ToolbarCommandCatalog.All)
        {
            if (!existingIds.Contains(desc.Id))
            {
                _entries.Add(new ToolbarEntryConfig(desc.Id, IsSeparator: false, IsVisible: false));
            }
        }

        RebuildEntriesList(selectIndex: 0);
    }

    private void RebuildEntriesList(int selectIndex)
    {
        var items = new List<Control>(_entries.Count);
        foreach (ToolbarEntryConfig entry in _entries)
        {
            if (entry.IsSeparator)
            {
                var sepRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8, Margin = new Thickness(2, 2) };
                sepRow.Children.Add(new TextBlock
                {
                    Text = _isEnglish ? "─── Separator ───" : "─── 分隔线 ───",
                    FontSize = 11,
                    Opacity = 0.65,
                    FontStyle = FontStyle.Italic
                });
                items.Add(sepRow);
                continue;
            }

            if (!ToolbarCommandCatalog.ById.TryGetValue(entry.CommandId, out ToolbarCommandDescriptor? desc))
            {
                continue;
            }

            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
                ColumnSpacing = 8,
                Margin = new Thickness(2, 1)
            };

            var stateTag = new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                VerticalAlignment = VerticalAlignment.Center,
                Background = entry.IsVisible ? Brushes.DodgerBlue : Brushes.Gray,
                Opacity = entry.IsVisible ? 1.0 : 0.35
            };
            row.Children.Add(stateTag);

            var labelText = new TextBlock
            {
                Text = desc.GetLabel(_isEnglish),
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = entry.IsVisible ? 1.0 : 0.45
            };
            Grid.SetColumn(labelText, 1);
            row.Children.Add(labelText);

            var groupText = new TextBlock
            {
                Text = ToolbarCommandCatalog.GetGroupLabel(desc.Group, _isEnglish) +
                       (entry.IsVisible ? string.Empty : (_isEnglish ? " (Hidden)" : "（已隐藏）")),
                FontSize = 11,
                Opacity = 0.6,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(groupText, 2);
            row.Children.Add(groupText);

            items.Add(row);
        }

        EntriesList.ItemsSource = items;
        if (items.Count > 0)
        {
            EntriesList.SelectedIndex = Math.Clamp(selectIndex, 0, items.Count - 1);
        }
    }

    private void OnMoveUp(object? sender, RoutedEventArgs e)
    {
        int idx = EntriesList.SelectedIndex;
        if (idx <= 0 || idx >= _entries.Count) return;
        (_entries[idx - 1], _entries[idx]) = (_entries[idx], _entries[idx - 1]);
        RebuildEntriesList(idx - 1);
    }

    private void OnMoveDown(object? sender, RoutedEventArgs e)
    {
        int idx = EntriesList.SelectedIndex;
        if (idx < 0 || idx >= _entries.Count - 1) return;
        (_entries[idx + 1], _entries[idx]) = (_entries[idx], _entries[idx + 1]);
        RebuildEntriesList(idx + 1);
    }

    private void OnToggleVisible(object? sender, RoutedEventArgs e)
    {
        int idx = EntriesList.SelectedIndex;
        if (idx < 0 || idx >= _entries.Count) return;
        ToolbarEntryConfig item = _entries[idx];
        if (item.IsSeparator) return;
        _entries[idx] = item with { IsVisible = !item.IsVisible };
        RebuildEntriesList(idx);
    }

    private void OnAddSeparator(object? sender, RoutedEventArgs e)
    {
        int idx = EntriesList.SelectedIndex;
        int insertAt = idx < 0 ? _entries.Count : Math.Min(idx + 1, _entries.Count);
        _entries.Insert(insertAt, ToolbarEntryConfig.Separator());
        RebuildEntriesList(insertAt);
    }

    private void OnRemoveSeparator(object? sender, RoutedEventArgs e)
    {
        int idx = EntriesList.SelectedIndex;
        if (idx < 0 || idx >= _entries.Count || !_entries[idx].IsSeparator) return;
        _entries.RemoveAt(idx);
        RebuildEntriesList(Math.Max(0, idx - 1));
    }

    private void OnResetDefault(object? sender, RoutedEventArgs e)
    {
        LoadFromConfig(ToolbarConfiguration.CreateDefault());
    }

    private void OnCancel(object? sender, RoutedEventArgs e)
    {
        ResultConfiguration = null;
        Close();
    }

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        var groups = new Dictionary<ToolbarGroupId, bool>();
        foreach (var kv in _groupChecks)
        {
            groups[kv.Key] = kv.Value.IsChecked == true;
        }

        ResultConfiguration = new ToolbarConfiguration(
            SchemaVersion: ToolbarConfiguration.CurrentSchemaVersion,
            DisplayMode: IconAndTextRadio.IsChecked == true ? ToolbarDisplayMode.IconAndText : ToolbarDisplayMode.IconOnly,
            IconSize: CompactSizeRadio.IsChecked == true ? ToolbarIconSize.Compact : ToolbarIconSize.Standard,
            GroupVisibility: groups,
            Entries: [.. _entries]);
        Close();
    }
}
