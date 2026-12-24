using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using XiaohanXiufu.Services;

namespace XiaohanXiufu;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private readonly List<SlimCategory> _slimCategories = SlimService.CreateCategories();
    private readonly Dictionary<string, (CheckBox Check, TextBlock Size)> _slimRows = new();
    private List<SnapshotInfo> _snapshots = new();
    private List<LargeFile> _largeFiles = new();
    private CancellationTokenSource? _cts;
    private bool _busy;
    private readonly List<DateTime> _contactRightClicks = new();

    public MainWindow()
    {
        InitializeComponent();
        _settings = SettingsService.Load();
        Title = $"{AppInfo.Name} v{AppInfo.Version}";
        HelpBox.Text = HelpTexts.Help;
        SnapshotFolderText.Text = SettingsService.EffectiveSnapshotFolder(_settings);
        UpdateAdminStatus();
        BuildRepairPanel();
        BuildSlimPanel();
        BuildDownloadPanel();
        RefreshSnapshots();
        Log($"{AppInfo.Name} v{AppInfo.Version} 已启动，当前权限：" +
            (CommandRunner.IsAdministrator() ? "管理员" : "普通用户"));
        Log("建议顺序：先建快照 → 电脑检测 → 一键修复 / C盘瘦身。");
        Loaded += (_, _) => ShowFirstRunSnapshotPrompt();
    }

    // ── 通用 ────────────────────────────────────────────────────

    private void Log(string message)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => Log(message));
            return;
        }
        LogBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}\r\n");
        LogBox.ScrollToEnd();
    }

    private void UpdateAdminStatus()
    {
        bool admin = CommandRunner.IsAdministrator();
        AdminStatusText.Text = admin ? "✔ 管理员权限" : "普通权限";
        AdminStatusText.Foreground = (System.Windows.Media.Brush)FindResource(
            admin ? "OkText" : "DangerText");
        BtnAdmin.Visibility = admin ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>统一任务执行：防并发、可取消、状态栏与日志收尾。</summary>
    private async Task RunTaskAsync(string title, Func<CancellationToken, Task> work)
    {
        if (_busy)
        {
            MessageBox.Show(this, "已有任务正在运行，请等待完成或点「取消当前任务」。", "请稍候");
            return;
        }
        _busy = true;
        _cts = new CancellationTokenSource();
        BtnCancelTask.IsEnabled = true;
        StatusText.Text = "正在运行：" + title;
        try
        {
            await work(_cts.Token);
            StatusText.Text = "完成：" + title;
        }
        catch (OperationCanceledException)
        {
            Log("任务已取消：" + title);
            StatusText.Text = "已取消：" + title;
        }
        catch (Exception ex)
        {
            Log("出错：" + ex.Message);
            StatusText.Text = "出错：" + title;
            MessageBox.Show(this, ex.Message, "出错", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _busy = false;
            BtnCancelTask.IsEnabled = false;
            _cts.Dispose();
            _cts = null;
        }
    }

    /// <summary>需要管理员时提示提升；返回 false 表示本次不执行。</summary>
    private bool EnsureAdmin(string actionName)
    {
        if (CommandRunner.IsAdministrator()) return true;
        var result = MessageBox.Show(this,
            $"「{actionName}」需要管理员权限。\n\n点「是」以管理员身份重启本工具（会弹出 UAC 授权），重启后请重新执行该操作；点「否」取消本次操作。",
            "需要管理员权限", MessageBoxButton.YesNo, MessageBoxImage.Information);
        if (result != MessageBoxResult.Yes) return false;
        RelaunchAsAdmin();
        return false;
    }

    private void RelaunchAsAdmin()
    {
        if (CommandRunner.RelaunchAsAdministrator(out var error))
            Application.Current.Shutdown();
        else
            MessageBox.Show(this, error, "管理员重启", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    /// <summary>危险操作二次确认：两道确认框都点「是」才执行。</summary>
    private bool ConfirmDanger(string title, string text)
    {
        if (MessageBox.Show(this, text, title, MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return false;
        return MessageBox.Show(this, "再次确认：真的要执行吗？此操作可能无法撤销。",
                   title + "（二次确认）", MessageBoxButton.YesNo,
                   MessageBoxImage.Warning) == MessageBoxResult.Yes;
    }

    private void BtnAdmin_Click(object sender, RoutedEventArgs e) => RelaunchAsAdmin();

    private void BtnCancelTask_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();

    private void BtnCopyLog_Click(object sender, RoutedEventArgs e) => Clipboard.SetText(LogBox.Text);

    private void BtnClearLog_Click(object sender, RoutedEventArgs e) => LogBox.Clear();

    // ── 导航与快捷键 ────────────────────────────────────────────

    private void ShowPage(string page)
    {
        PageSnapshot.Visibility = page == "snapshot" ? Visibility.Visible : Visibility.Collapsed;
        PageDetect.Visibility = page == "detect" ? Visibility.Visible : Visibility.Collapsed;
        PageRepair.Visibility = page == "repair" ? Visibility.Visible : Visibility.Collapsed;
        PageSlim.Visibility = page == "slim" ? Visibility.Visible : Visibility.Collapsed;
        PageDownload.Visibility = page == "download" ? Visibility.Visible : Visibility.Collapsed;
        PageHelp.Visibility = page == "help" ? Visibility.Visible : Visibility.Collapsed;
        NavSnapshot.Tag = page == "snapshot" ? "active" : null;
        NavDetect.Tag = page == "detect" ? "active" : null;
        NavRepair.Tag = page == "repair" ? "active" : null;
        NavSlim.Tag = page == "slim" ? "active" : null;
        NavDownload.Tag = page == "download" ? "active" : null;
        NavHelp.Tag = page == "help" ? "active" : null;
    }

    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        ShowPage(btn.Name switch
        {
            nameof(NavSnapshot) => "snapshot",
            nameof(NavDetect) => "detect",
            nameof(NavRepair) => "repair",
            nameof(NavSlim) => "slim",
            nameof(NavDownload) => "download",
            _ => "help"
        });
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        bool alt = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);

        if (alt && key is >= Key.D1 and <= Key.D6)
        {
            ShowPage(new[] { "snapshot", "detect", "repair", "slim", "download", "help" }[key - Key.D1]);
            e.Handled = true;
        }
        else if (key == Key.F1) { ShowPage("help"); e.Handled = true; }
        else if (key == Key.F2) { ShowPage("detect"); _ = DetectAsync(); e.Handled = true; }
        else if (key == Key.F5) { ShowPage("slim"); _ = SlimScanAsync(); e.Handled = true; }
        else if (ctrl && key == Key.N) { ShowPage("snapshot"); SnapshotNameBox.Focus(); e.Handled = true; }
        else if (ctrl && key == Key.E) { ShowPage("detect"); ExportReport(); e.Handled = true; }
        else if (ctrl && key == Key.L) { LogBox.Clear(); e.Handled = true; }
        else if (ctrl && shift && key == Key.A) { RelaunchAsAdmin(); e.Handled = true; }
        else if (key == Key.Escape && _busy) { _cts?.Cancel(); e.Handled = true; }
    }

    // ── 顶栏：分享/更新说明/帮助/联系作者 ───────────────────────

    private void BtnShare_Click(object sender, RoutedEventArgs e) =>
        new ShareWindow { Owner = this }.ShowDialog();

    private void BtnChangelog_Click(object sender, RoutedEventArgs e) =>
        new TextWindow("更新说明", AppInfo.ChangelogV100, allowExport: false) { Owner = this }.ShowDialog();

    private void BtnHelp_Click(object sender, RoutedEventArgs e) => ShowPage("help");

    private void BtnContact_Click(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText(AppInfo.AuthorQQ);
        Log($"作者 QQ {AppInfo.AuthorQQ} 已复制到剪贴板。");
        MessageBox.Show(this, $"作者：{AppInfo.Author}\nQQ：{AppInfo.AuthorQQ}（已复制）", "联系作者");
    }

    /// <summary>开发者文档入口（kfzwd11）：「联系作者」上鼠标三击右键，抑制右键菜单。</summary>
    private void BtnContact_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true; // 不弹系统右键菜单
        var now = DateTime.Now;
        _contactRightClicks.RemoveAll(t => (now - t).TotalMilliseconds > 1200);
        _contactRightClicks.Add(now);
        if (_contactRightClicks.Count >= 3)
        {
            _contactRightClicks.Clear();
            new TextWindow("开发者文档", HelpTexts.DeveloperDoc, allowExport: true)
                { Owner = this }.ShowDialog();
        }
    }

    // ── 首启快照引导 ────────────────────────────────────────────

    private void ShowFirstRunSnapshotPrompt()
    {
        if (_settings.FirstRunDone || _settings.HideSnapshotPrompt) return;

        var dialog = new Window
        {
            Title = "先建个快照，修坏了能还原",
            Width = 520,
            Height = 360,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Background = (System.Windows.Media.Brush)FindResource("WindowBg")
        };
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock
        {
            Text = "欢迎使用小韩电脑修复工具",
            FontSize = 20,
            FontWeight = FontWeights.Bold
        });
        panel.Children.Add(new TextBlock
        {
            Text = "修电脑的第一件事：先新建一个快照（系统还原点 + 注册表/配置备份）。\n" +
                   "之后无论修复、瘦身还是装软件出了问题，都能一键还原到现在的状态。\n\n" +
                   $"快照默认保存在：{SettingsService.EffectiveSnapshotFolder(_settings)}\n" +
                   "（默认非桌面，避免系统盘出问题时快照一起丢失）",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 12, 0, 12)
        });
        var noMore = new CheckBox { Content = "不再提示", Margin = new Thickness(0, 0, 0, 16) };
        panel.Children.Add(noMore);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var createNow = new Button
        {
            Content = "📸 立即新建快照",
            Style = (Style)FindResource("FxButton")
        };
        var later = new Button
        {
            Content = "稍后再说",
            Style = (Style)FindResource("GhostButton"),
            Margin = new Thickness(12, 0, 0, 0)
        };
        bool goCreate = false;
        createNow.Click += (_, _) => { goCreate = true; dialog.Close(); };
        later.Click += (_, _) => dialog.Close();
        buttons.Children.Add(createNow);
        buttons.Children.Add(later);
        panel.Children.Add(buttons);
        dialog.Content = panel;
        dialog.ShowDialog();

        _settings.FirstRunDone = true;
        _settings.HideSnapshotPrompt = noMore.IsChecked == true;
        SettingsService.Save(_settings);

        if (goCreate)
        {
            ShowPage("snapshot");
            _ = CreateSnapshotAsync();
        }
    }

    // ── 快照页 ──────────────────────────────────────────────────

    private void RefreshSnapshots()
    {
        _snapshots = SnapshotService.ListSnapshots(SnapshotFolderText.Text.Trim());
        SnapshotList.ItemsSource = _snapshots;
        SnapshotList.DisplayMemberPath = nameof(SnapshotInfo.Display);
        SnapshotBanner.Text = _snapshots.Count == 0
            ? "⚠ 还没有快照。修电脑前先建一个：系统还原点 + 注册表/配置备份，修坏了一键还原。"
            : $"已有 {_snapshots.Count} 个快照。修电脑前建议再建一个新的，保留最新可还原状态。";
    }

    private void BtnRefreshSnapshots_Click(object sender, RoutedEventArgs e)
    {
        RefreshSnapshots();
        Log($"快照列表已刷新，共 {_snapshots.Count} 个。");
    }

    private void BtnChooseSnapshotFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "选择快照保存位置（建议 D 盘等非系统盘，不要选桌面）",
            InitialDirectory = Directory.Exists(SnapshotFolderText.Text)
                ? SnapshotFolderText.Text
                : SettingsService.DefaultSnapshotFolder()
        };
        if (dlg.ShowDialog(this) != true) return;
        var chosen = dlg.FolderName;

        // 选桌面拦截提醒：桌面在 C 盘且易被清理，默认拦截、二次确认才放行
        if (SettingsService.IsOnDesktop(chosen))
        {
            var result = MessageBox.Show(this,
                "⚠ 不建议把快照存在桌面！\n\n桌面位于 C 盘：系统损坏/重装时快照会一起丢失，" +
                "也容易被清理软件误删。建议存 D 盘或「文档」。\n\n点「是」重新选择位置；点「否」仍要存桌面（需二次确认）。",
                "快照位置提醒", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result == MessageBoxResult.Yes)
            {
                BtnChooseSnapshotFolder_Click(sender, e);
                return;
            }
            if (!ConfirmDanger("快照存桌面", "确定把快照存在桌面吗？系统盘出问题时快照可能一起丢失。"))
                return;
        }

        _settings.SnapshotFolder = chosen;
        SettingsService.Save(_settings);
        SnapshotFolderText.Text = chosen;
        RefreshSnapshots();
        Log("快照位置已设置为：" + chosen);
    }

    private void BtnCreateSnapshot_Click(object sender, RoutedEventArgs e) => _ = CreateSnapshotAsync();

    private async Task CreateSnapshotAsync()
    {
        var folder = SnapshotFolderText.Text.Trim();
        if (SettingsService.IsOnDesktop(folder) &&
            !ConfirmDanger("快照存桌面", "当前快照位置在桌面上，系统盘出问题时快照可能一起丢失。确定继续创建吗？"))
            return;
        if (!CommandRunner.IsAdministrator())
        {
            var result = MessageBox.Show(this,
                "当前非管理员：只能备份注册表/配置，建不了系统还原点（快照不完整）。\n\n" +
                "点「是」以管理员身份重启后创建完整快照；点「否」先创建不完整快照；点「取消」放弃。",
                "建议管理员创建快照", MessageBoxButton.YesNoCancel, MessageBoxImage.Information);
            if (result == MessageBoxResult.Yes) { RelaunchAsAdmin(); return; }
            if (result == MessageBoxResult.Cancel) return;
        }
        await RunTaskAsync("新建快照", async ct =>
        {
            await SnapshotService.CreateAsync(folder, SnapshotNameBox.Text, Log, ct);
            Dispatcher.Invoke(RefreshSnapshots);
        });
    }

    private SnapshotInfo? SelectedSnapshot()
    {
        if (SnapshotList.SelectedItem is SnapshotInfo info) return info;
        MessageBox.Show(this, "请先在列表中选中一个快照。", "未选中快照");
        return null;
    }

    private async void BtnRestoreSystem_Click(object sender, RoutedEventArgs e)
    {
        var snapshot = SelectedSnapshot();
        if (snapshot == null) return;
        if (snapshot.RestorePointSequence <= 0)
        {
            MessageBox.Show(this,
                "该快照没有系统还原点（创建时可能非管理员），无法做系统还原。\n可改用「还原注册表/配置」，或打开 Windows 系统还原查看其他还原点。",
                "无系统还原点");
            return;
        }
        if (!EnsureAdmin("一键还原系统")) return;
        if (!ConfirmDanger("一键还原系统",
                $"将还原到快照「{snapshot.Name}」（{snapshot.CreatedAt:yyyy-MM-dd HH:mm}，还原点 #{snapshot.RestorePointSequence}）。\n\n" +
                "系统会立即重启并回滚系统文件与注册表，个人文档不受影响；快照之后安装的软件/驱动会被移除。\n请先保存正在编辑的文件。确定继续？"))
            return;
        await RunTaskAsync("一键还原系统",
            ct => SnapshotService.RestoreSystemAsync(snapshot, Log, ct));
    }

    private async void BtnRestoreRegistry_Click(object sender, RoutedEventArgs e)
    {
        var snapshot = SelectedSnapshot();
        if (snapshot == null) return;
        if (!ConfirmDanger("还原注册表/配置",
                $"将把快照「{snapshot.Name}」的注册表与配置文件写回系统，覆盖当前对应设置。确定继续？"))
            return;
        if (!CommandRunner.IsAdministrator())
            Log("⚠ 当前非管理员：HKLM 注册表与 hosts 写回可能失败，建议以管理员身份重启后重试。");
        await RunTaskAsync("还原注册表/配置",
            ct => SnapshotService.RestoreRegistryAsync(snapshot, Log, ct));
    }

    private void BtnDeleteSnapshot_Click(object sender, RoutedEventArgs e)
    {
        var snapshot = SelectedSnapshot();
        if (snapshot == null) return;
        if (!ConfirmDanger("删除快照",
                $"删除快照「{snapshot.Name}」的备份文件夹？\n注意：系统还原点本身由 Windows 管理，不会随之删除。"))
            return;
        try
        {
            SnapshotService.DeleteSnapshot(snapshot, Log);
            RefreshSnapshots();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "删除失败：" + ex.Message, "删除快照");
        }
    }

    private void BtnOpenRstrui_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            SnapshotService.OpenSystemRestoreUi();
            Log("已打开 Windows 系统还原界面（rstrui.exe）。");
        }
        catch (Exception ex) { MessageBox.Show(this, "打开失败：" + ex.Message, "系统还原"); }
    }

    // ── 检测页 ──────────────────────────────────────────────────

    private void BtnDetect_Click(object sender, RoutedEventArgs e) => _ = DetectAsync();

    private async Task DetectAsync()
    {
        await RunTaskAsync("电脑检测", async _ =>
        {
            Log("正在检测系统/CPU/内存/磁盘/启动项/网络……");
            var report = await Task.Run(SystemInfoService.BuildReport);
            Dispatcher.Invoke(() => ReportBox.Text = report);
            Log("检测完成，报告已生成（可导出 TXT）。");
        });
    }

    private void ExportReport()
    {
        if (string.IsNullOrWhiteSpace(ReportBox.Text) || ReportBox.Text.StartsWith("点「开始检测」"))
        {
            MessageBox.Show(this, "还没有检测报告，请先点「开始检测」。", "导出报告");
            return;
        }
        var dlg = new SaveFileDialog
        {
            Title = "导出检测报告",
            Filter = "文本文件 (*.txt)|*.txt",
            FileName = $"电脑检测报告-{DateTime.Now:yyyyMMdd-HHmm}.txt"
        };
        if (dlg.ShowDialog(this) == true)
        {
            File.WriteAllText(dlg.FileName, ReportBox.Text);
            Log("检测报告已导出：" + dlg.FileName);
        }
    }

    private void BtnExportReport_Click(object sender, RoutedEventArgs e) => ExportReport();

    private void BtnCopyReport_Click(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText(ReportBox.Text);
        Log("检测报告已复制到剪贴板。");
    }

    // ── 修复页 ──────────────────────────────────────────────────

    private void BuildRepairPanel()
    {
        foreach (var action in RepairService.Actions)
        {
            var btn = new Button
            {
                Content = (action.Danger ? "⚠ " : "") + action.Title +
                          (action.NeedsAdmin ? "（需管理员）" : ""),
                Style = (Style)FindResource(action.Danger ? "DangerButton" : "FxButton"),
                Margin = new Thickness(0, 0, 12, 12),
                ToolTip = action.Description,
                Tag = action
            };
            btn.Click += RepairButton_Click;
            RepairPanel.Children.Add(btn);
        }
        // 每项说明也列在按钮下方区域外太占版面，改用悬停提示 + 点击前日志说明
    }

    private async void RepairButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: RepairAction action }) return;
        Log($"【{action.Title}】{action.Description}");
        if (action.NeedsAdmin && !EnsureAdmin(action.Title)) return;
        if (action.Danger && !ConfirmDanger(action.Title, action.ConfirmText)) return;
        await RunTaskAsync(action.Title,
            ct => RepairService.ExecuteAsync(action, Log, ct));
    }

    // ── C盘瘦身页 ───────────────────────────────────────────────

    private void BuildSlimPanel()
    {
        foreach (var c in _slimCategories)
        {
            var row = new Border
            {
                Background = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(0x14, 0x1D, 0x3D)),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel();
            var check = new CheckBox
            {
                Content = (c.Danger ? "⚠ " : "") + c.Title +
                          (c.NeedsAdmin ? "（需管理员）" : "") +
                          (c.Cleanable ? "" : "（仅提示，不清理）"),
                IsChecked = c.DefaultChecked && c.Cleanable,
                IsEnabled = c.Cleanable,
                FontWeight = FontWeights.Bold
            };
            left.Children.Add(check);
            left.Children.Add(new TextBlock
            {
                Text = c.Description,
                Style = (Style)FindResource("Muted"),
                Margin = new Thickness(24, 4, 0, 0)
            });
            Grid.SetColumn(left, 0);
            grid.Children.Add(left);

            var size = new TextBlock
            {
                Text = "未扫描",
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(size, 1);
            grid.Children.Add(size);

            row.Child = grid;
            SlimPanel.Children.Add(row);
            _slimRows[c.Id] = (check, size);
        }
    }

    private void RefreshSlimSizes()
    {
        long cleanableTotal = 0;
        foreach (var c in _slimCategories)
        {
            var (_, sizeText) = _slimRows[c.Id];
            sizeText.Text = c.SizeBytes < 0
                ? "待 DISM 分析"
                : FileCleaner.FormatSize(c.SizeBytes) +
                  (string.IsNullOrEmpty(c.Note) ? "" : $"\n{c.Note}");
            if (c.Cleanable && c.SizeBytes > 0) cleanableTotal += c.SizeBytes;
        }
        SlimSummary.Text =
            $"扫描完成：可清理分类合计约 {FileCleaner.FormatSize(cleanableTotal)}" +
            "（组件存储未计入；实际释放以清理后空间对比为准）。勾选后点「清理勾选项」。";
    }

    private void BtnSlimScan_Click(object sender, RoutedEventArgs e) => _ = SlimScanAsync();

    private async Task SlimScanAsync()
    {
        await RunTaskAsync("C盘瘦身扫描", async _ =>
        {
            Log("正在扫描 C 盘各分类可释放空间……");
            await Task.Run(() => SlimService.Scan(_slimCategories, Log));
            Dispatcher.Invoke(RefreshSlimSizes);
            Log("扫描完成。");
        });
    }

    private async void BtnSlimClean_Click(object sender, RoutedEventArgs e)
    {
        var selected = _slimCategories
            .Where(c => c.Cleanable && _slimRows[c.Id].Check.IsChecked == true)
            .ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "请先勾选要清理的分类（建议先扫描看大小）。", "C盘瘦身");
            return;
        }
        if (selected.Any(c => c.NeedsAdmin) && !EnsureAdmin("C盘瘦身清理")) return;
        foreach (var danger in selected.Where(c => c.Danger))
        {
            if (!ConfirmDanger(danger.Title, danger.ConfirmText))
            {
                Log($"已取消清理（危险项「{danger.Title}」未确认）。");
                return;
            }
        }
        if (MessageBox.Show(this,
                "将清理以下分类：\n· " + string.Join("\n· ", selected.Select(c => c.Title)) +
                "\n\n不涉及桌面/文档/下载等用户文件。确定开始？",
                "C盘一键瘦身", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        await RunTaskAsync("C盘瘦身清理", async ct =>
        {
            long freeBefore = SystemInfoService.SystemDriveFreeBytes();
            Log($"清理前 C 盘可用空间：{FileCleaner.FormatSize(freeBefore)}");
            long freed = await SlimService.CleanAsync(selected, Log, ct);
            long freeAfter = SystemInfoService.SystemDriveFreeBytes();
            Log($"清理后 C 盘可用空间：{FileCleaner.FormatSize(freeAfter)}");
            long actual = freeBefore >= 0 && freeAfter >= 0 ? freeAfter - freeBefore : freed;
            Log($"[完成] 本次瘦身实际释放约 {FileCleaner.FormatSize(Math.Max(0, actual))}" +
                $"（分类统计释放 {FileCleaner.FormatSize(freed)}，差值来自系统同时写入/缓存重建）。");
            await Task.Run(() => SlimService.Scan(_slimCategories, _ => { }), ct);
            Dispatcher.Invoke(RefreshSlimSizes);
        });
    }

    private void BtnPagefileSettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            CommandRunner.StartTool("SystemPropertiesAdvanced.exe");
            Log("已打开系统属性（高级）：点「性能 → 设置 → 高级 → 虚拟内存 → 更改」调整。" +
                "虚拟内存不要手动删 pagefile.sys，改小后内存不足可能导致程序崩溃。");
        }
        catch (Exception ex) { MessageBox.Show(this, "打开失败：" + ex.Message, "虚拟内存设置"); }
    }

    private void BtnOpenCleanmgr_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var drive = (Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\").TrimEnd('\\');
            CommandRunner.StartTool("cleanmgr.exe", "/d " + drive);
            Log("已打开磁盘清理：点「清理系统文件」后勾选「以前的 Windows 安装」可正规删除 Windows.old（删后不能回退旧系统）。");
        }
        catch (Exception ex) { MessageBox.Show(this, "打开失败：" + ex.Message, "磁盘清理"); }
    }

    private async void BtnLargeScan_Click(object sender, RoutedEventArgs e)
    {
        await RunTaskAsync("大文件扫描", async _ =>
        {
            Log("正在扫描大文件（≥500MB，只列出不删除）……");
            _largeFiles = await Task.Run(() => SlimService.ScanLargeFiles(Log));
            Dispatcher.Invoke(() =>
            {
                LargeFileList.ItemsSource = _largeFiles
                    .Select(f => $"{FileCleaner.FormatSize(f.SizeBytes),12}  {f.Path}")
                    .ToList();
            });
            Log($"大文件扫描完成，共列出 {_largeFiles.Count} 个（最多 30 个）。请自行判断，工具不会删除它们。");
        });
    }

    private void BtnLargeReveal_Click(object sender, RoutedEventArgs e)
    {
        int index = LargeFileList.SelectedIndex;
        if (index < 0 || index >= _largeFiles.Count)
        {
            MessageBox.Show(this, "请先选中一个大文件。", "大文件定位");
            return;
        }
        try { CommandRunner.RevealInExplorer(_largeFiles[index].Path); }
        catch (Exception ex) { MessageBox.Show(this, "打开失败：" + ex.Message, "大文件定位"); }
    }

    // ── 系统下载页 ──────────────────────────────────────────────

    private void BuildDownloadPanel()
    {
        foreach (var item in DownloadCatalog.Items)
        {
            var card = new Border
            {
                Background = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(0x14, 0x1D, 0x3D)),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0, 0, 0, 10)
            };
            var panel = new StackPanel();
            panel.Children.Add(new TextBlock
            {
                Text = item.Title + (item.OfficialIsoAvailable ? "" : "  ⚠"),
                FontWeight = FontWeights.Bold,
                FontSize = 15
            });
            panel.Children.Add(new TextBlock
            {
                Text = item.Note,
                Style = (Style)FindResource("Muted"),
                Margin = new Thickness(0, 6, 0, 6)
            });
            panel.Children.Add(new TextBlock
            {
                Text = item.Url,
                Style = (Style)FindResource("Muted"),
                Margin = new Thickness(0, 0, 0, 10)
            });
            var buttons = new WrapPanel();
            var open = new Button
            {
                Content = item.OfficialIsoAvailable ? "打开微软官方下载页" : "打开微软官方说明页",
                Style = (Style)FindResource("FxButton"),
                Margin = new Thickness(0, 0, 10, 0),
                Tag = item
            };
            open.Click += (_, _) =>
            {
                try
                {
                    CommandRunner.OpenExternal(item.Url);
                    Log("已在浏览器打开：" + item.Url);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "打开浏览器失败：" + ex.Message + "\n可手动复制链接打开。", "系统下载");
                }
            };
            var copy = new Button
            {
                Content = "复制链接",
                Style = (Style)FindResource("GhostButton")
            };
            copy.Click += (_, _) =>
            {
                Clipboard.SetText(item.Url);
                Log("链接已复制：" + item.Url);
            };
            buttons.Children.Add(open);
            buttons.Children.Add(copy);
            panel.Children.Add(buttons);
            card.Child = panel;
            DownloadPanel.Children.Add(card);
        }
    }

    private void BtnPickIso_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择要校验 SHA256 的文件（ISO 等）",
            Filter = "ISO 镜像 (*.iso)|*.iso|所有文件 (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) == true)
        {
            IsoPathText.Text = dlg.FileName;
            HashResultBox.Text = "已选择文件，点「计算 SHA256」。";
            HashCompareText.Text = "";
        }
    }

    private async void BtnHash_Click(object sender, RoutedEventArgs e)
    {
        var path = IsoPathText.Text.Trim();
        if (!File.Exists(path))
        {
            MessageBox.Show(this, "请先选择要校验的文件。", "SHA256 校验");
            return;
        }
        await RunTaskAsync("计算 SHA256", async ct =>
        {
            Log("正在计算 SHA256：" + path);
            int lastPct = -1;
            var progress = new Progress<double>(pct =>
            {
                int p = (int)pct;
                if (p != lastPct && p % 10 == 0) { lastPct = p; Log($"  SHA256 计算进度 {p}%"); }
            });
            var hash = await DownloadCatalog.ComputeSha256Async(path, progress, ct);
            Dispatcher.Invoke(() => HashResultBox.Text = hash);
            Log("SHA256 = " + hash);
        });
    }

    private void BtnCompareHash_Click(object sender, RoutedEventArgs e)
    {
        var actual = HashResultBox.Text.Trim();
        var expected = ExpectedHashBox.Text.Trim();
        if (actual.Length != 64 || expected.Length == 0)
        {
            HashCompareText.Text = "请先计算 SHA256，并粘贴官方公布的哈希再对比。";
            return;
        }
        bool match = string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
        HashCompareText.Text = match
            ? "✔ 校验一致：文件与官方公布哈希相同，可以使用。"
            : "✘ 校验不一致：文件可能损坏或被篡改，不要使用，请重新从官方渠道下载！";
        HashCompareText.Foreground = (System.Windows.Media.Brush)FindResource(
            match ? "OkText" : "DangerText");
        Log("SHA256 对比结果：" + (match ? "一致" : "不一致"));
    }
}
