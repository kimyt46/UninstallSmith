using System.Diagnostics;
using System.Drawing;
using Microsoft.Win32;
using UninstallSmith.Models;
using UninstallSmith.Services;
using UninstallSmith.UI;

namespace UninstallSmith;

public sealed class MainForm : Form
{
    private readonly ListView _listView = new();
    private readonly ToolStripTextBox _searchBox = new();
    private readonly ToolStripComboBox _kindFilter = new();
    private readonly ToolStripButton _showSystemButton = new("显示系统组件") { CheckOnClick = true };
    private readonly ToolStripButton _showUpdatesButton = new("显示更新") { CheckOnClick = true };
    private readonly Label _statusLabel = new() { AutoSize = true };
    private readonly Label _adminLabel = new() { AutoSize = true };
    private readonly ImageList _iconList = new()
    {
        ColorDepth = ColorDepth.Depth32Bit,
        ImageSize = new Size(16, 16)
    };

    private List<InstalledProgram> _all = [];
    private List<InstalledProgram> _view = [];
    private string _filter = string.Empty;
    private int _sortColumn;
    private bool _sortAscending = true;
    private bool _busy;

    public MainForm()
    {
        Text = "UninstallSmith - 软件卸载助手";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(980, 560);
        Size = new Size(1280, 760);

        BuildUi();
        Shown += async (_, _) => await RefreshListAsync();
    }

    private void BuildUi()
    {
        var menu = new MenuStrip();

        var fileMenu = new ToolStripMenuItem("文件(&F)");
        var exportItem = new ToolStripMenuItem("导出 CSV...");
        exportItem.Click += (_, _) => ExportCsv();
        fileMenu.DropDownItems.Add(exportItem);
        fileMenu.DropDownItems.Add(new ToolStripSeparator());
        var exitItem = new ToolStripMenuItem("退出");
        exitItem.Click += (_, _) => Close();
        fileMenu.DropDownItems.Add(exitItem);
        menu.Items.Add(fileMenu);

        var toolsMenu = new ToolStripMenuItem("工具(&T)");
        var saveSnapshotItem = new ToolStripMenuItem("保存安装快照...");
        saveSnapshotItem.Click += (_, _) => SaveSnapshot();
        toolsMenu.DropDownItems.Add(saveSnapshotItem);
        var compareSnapshotItem = new ToolStripMenuItem("对比安装快照...");
        compareSnapshotItem.Click += (_, _) => CompareSnapshot();
        toolsMenu.DropDownItems.Add(compareSnapshotItem);
        toolsMenu.DropDownItems.Add(new ToolStripSeparator());
        var elevateItem = new ToolStripMenuItem("以管理员身份重启")
        {
            Enabled = !Elevation.IsAdministrator
        };
        elevateItem.Click += (_, _) =>
        {
            if (Elevation.RestartElevated())
            {
                Close();
            }
            else
            {
                MessageBox.Show(this, "提权失败或被取消。", "错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
        toolsMenu.DropDownItems.Add(elevateItem);
        menu.Items.Add(toolsMenu);

        var helpMenu = new ToolStripMenuItem("帮助(&H)");
        var aboutItem = new ToolStripMenuItem("关于 UninstallSmith");
        aboutItem.Click += (_, _) => MessageBox.Show(this,
            "UninstallSmith 1.0\r\n\r\n独立的 Windows 软件卸载与残留清理工具。\r\n" +
            "支持 Win32 / MSI / UWP 程序，提供快照对比与安全的批量清理。\r\n\r\n" +
            "本工具为独立实现，与 Geek Uninstaller 作者无关。",
            "关于", MessageBoxButtons.OK, MessageBoxIcon.Information);
        helpMenu.DropDownItems.Add(aboutItem);
        menu.Items.Add(helpMenu);
        MainMenuStrip = menu;

        var toolStrip = new ToolStrip
        {
            GripStyle = ToolStripGripStyle.Hidden,
            Padding = new Padding(6, 2, 6, 2)
        };

        var refreshButton = new ToolStripButton("刷新") { DisplayStyle = ToolStripItemDisplayStyle.Text };
        refreshButton.Click += async (_, _) => await RefreshListAsync();
        toolStrip.Items.Add(refreshButton);
        toolStrip.Items.Add(new ToolStripSeparator());

        var uninstallButton = new ToolStripButton("卸载") { DisplayStyle = ToolStripItemDisplayStyle.Text };
        uninstallButton.Click += async (_, _) => await UninstallSelectedAsync(quiet: false);
        toolStrip.Items.Add(uninstallButton);

        var quietButton = new ToolStripButton("静默卸载") { DisplayStyle = ToolStripItemDisplayStyle.Text };
        quietButton.Click += async (_, _) => await UninstallSelectedAsync(quiet: true);
        toolStrip.Items.Add(quietButton);

        var forceButton = new ToolStripButton("强制删除") { DisplayStyle = ToolStripItemDisplayStyle.Text };
        forceButton.ToolTipText = "单选取值清理残留；多选时批量删除安装记录";
        forceButton.Click += async (_, _) => await ForceRemoveSelectedAsync();
        toolStrip.Items.Add(forceButton);

        toolStrip.Items.Add(new ToolStripSeparator());
        toolStrip.Items.Add(new ToolStripLabel("类型:"));
        _kindFilter.DropDownStyle = ComboBoxStyle.DropDownList;
        _kindFilter.Items.AddRange(["全部", "Win32", "MSI", "UWP"]);
        _kindFilter.SelectedIndex = 0;
        _kindFilter.SelectedIndexChanged += (_, _) => ApplyFilter();
        toolStrip.Items.Add(_kindFilter);

        _showSystemButton.ToolTipText = "显示标记为系统组件的项目";
        _showSystemButton.CheckedChanged += (_, _) => ApplyFilter();
        toolStrip.Items.Add(_showSystemButton);

        _showUpdatesButton.ToolTipText = "显示更新/补丁类项目";
        _showUpdatesButton.CheckedChanged += (_, _) => ApplyFilter();
        toolStrip.Items.Add(_showUpdatesButton);

        toolStrip.Items.Add(new ToolStripSeparator());
        toolStrip.Items.Add(new ToolStripLabel("搜索:"));
        _searchBox.Width = 220;
        _searchBox.ToolTipText = "按名称、发布者、版本或安装位置筛选";
        _searchBox.TextChanged += (_, _) =>
        {
            _filter = _searchBox.Text.Trim();
            ApplyFilter();
        };
        toolStrip.Items.Add(_searchBox);

        _listView.Dock = DockStyle.Fill;
        _listView.View = View.Details;
        _listView.FullRowSelect = true;
        _listView.HideSelection = false;
        _listView.MultiSelect = true;
        _listView.ShowItemToolTips = true;
        _listView.SmallImageList = _iconList;
        _listView.Columns.Add("名称", 300);
        _listView.Columns.Add("类型", 70);
        _listView.Columns.Add("版本", 130);
        _listView.Columns.Add("发布者", 220);
        _listView.Columns.Add("安装日期", 100);
        _listView.Columns.Add("大小", 100);
        _listView.Columns.Add("安装位置", 320);
        _listView.ColumnClick += (_, e) =>
        {
            if (e.Column == _sortColumn)
            {
                _sortAscending = !_sortAscending;
            }
            else
            {
                _sortColumn = e.Column;
                _sortAscending = true;
            }

            ApplyFilter();
        };
        _listView.DoubleClick += async (_, _) => await UninstallSelectedAsync(quiet: false);

        var contextMenu = new ContextMenuStrip();
        contextMenu.Items.Add("卸载", null, async (_, _) => await UninstallSelectedAsync(false));
        contextMenu.Items.Add("静默卸载", null, async (_, _) => await UninstallSelectedAsync(true));
        contextMenu.Items.Add(new ToolStripSeparator());
        contextMenu.Items.Add("强制删除...", null, async (_, _) => await ForceRemoveSelectedAsync());
        contextMenu.Items.Add("打开安装位置", null, (_, _) => OpenInstallLocation());
        contextMenu.Items.Add("打开注册表位置", null, (_, _) => OpenRegistryLocation());
        contextMenu.Items.Add("复制名称", null, (_, _) => CopyName());
        _listView.ContextMenuStrip = contextMenu;

        var statusPanel = new Panel { Dock = DockStyle.Bottom, Height = 28 };
        _statusLabel.AutoSize = true;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _adminLabel.AutoSize = true;
        _adminLabel.TextAlign = ContentAlignment.MiddleRight;
        _adminLabel.Text = Elevation.IsAdministrator ? "管理员" : "普通用户";
        _adminLabel.ForeColor = Elevation.IsAdministrator ? Color.DarkGreen : Color.DimGray;

        void LayoutStatus()
        {
            _statusLabel.Location = new Point(10, (statusPanel.ClientSize.Height - _statusLabel.Height) / 2);
            _adminLabel.Location = new Point(
                statusPanel.ClientSize.Width - _adminLabel.Width - 10,
                (statusPanel.ClientSize.Height - _adminLabel.Height) / 2);
        }

        statusPanel.Resize += (_, _) => LayoutStatus();
        statusPanel.Controls.Add(_statusLabel);
        statusPanel.Controls.Add(_adminLabel);
        LayoutStatus();

        Controls.Add(_listView);
        Controls.Add(toolStrip);
        Controls.Add(menu);
        Controls.Add(statusPanel);
    }

    private async Task RefreshListAsync()
    {
        if (_busy) return;

        _busy = true;
        SetStatus("正在扫描 Win32 / MSI / UWP 程序...");
        try
        {
            var (programs, uwpError) = await Task.Run(() =>
            {
                var list = ProgramCatalog.ScanAll(out var error);
                return (list, error);
            });

            _listView.Items.Clear();
            _iconList.Images.Clear();
            foreach (var oldProgram in _all)
            {
                oldProgram.IconBitmap?.Dispose();
            }

            _all = programs;
            RebuildIconList();
            ApplyFilter();

            SetStatus(uwpError is null
                ? $"扫描完成：显示 {_view.Count} / 共 {_all.Count} 个程序"
                : $"扫描完成：显示 {_view.Count} / 共 {_all.Count} 个程序（UWP 枚举不可用：{uwpError}）");
        }
        catch (Exception ex)
        {
            SetStatus("扫描失败：" + ex.Message);
        }
        finally
        {
            _busy = false;
        }
    }

    private void RebuildIconList()
    {
        _listView.Items.Clear();
        _iconList.Images.Clear();

        foreach (var program in _all)
        {
            if (program.IconBitmap is null)
            {
                program.ImageIndex = -1;
                continue;
            }

            _iconList.Images.Add(program.IconBitmap);
            program.ImageIndex = _iconList.Images.Count - 1;
        }
    }

    private void ApplyFilter()
    {
        IEnumerable<InstalledProgram> query = _all;

        if (!_showSystemButton.Checked)
        {
            query = query.Where(p => !p.IsSystemComponent);
        }

        if (!_showUpdatesButton.Checked)
        {
            query = query.Where(p => !p.IsUpdate);
        }

        if (_kindFilter.SelectedItem is string kind && kind != "全部")
        {
            query = query.Where(p => string.Equals(p.KindText, kind, StringComparison.OrdinalIgnoreCase));
        }

        if (_filter.Length > 0)
        {
            var filter = _filter;
            query = query.Where(p =>
                Contains(p.DisplayName, filter) ||
                Contains(p.Publisher, filter) ||
                Contains(p.Version, filter) ||
                Contains(p.InstallLocation, filter));
        }

        query = _sortColumn switch
        {
            0 => Sort(query, p => p.DisplayName),
            1 => Sort(query, p => p.KindText),
            2 => Sort(query, p => p.Version ?? string.Empty),
            3 => Sort(query, p => p.Publisher ?? string.Empty),
            4 => Sort(query, p => p.DateText),
            5 => Sort(query, p => p.EstimatedSizeBytes ?? 0),
            6 => Sort(query, p => p.InstallLocation ?? string.Empty),
            _ => query
        };

        _view = query.ToList();

        _listView.BeginUpdate();
        try
        {
            _listView.Items.Clear();
            foreach (var program in _view)
            {
                var item = new ListViewItem(program.DisplayName)
                {
                    Tag = program,
                    ImageIndex = program.ImageIndex,
                    ToolTipText = BuildTooltip(program)
                };
                item.SubItems.Add(program.KindText);
                item.SubItems.Add(program.Version ?? string.Empty);
                item.SubItems.Add(program.Publisher ?? string.Empty);
                item.SubItems.Add(program.DateText);
                item.SubItems.Add(program.SizeText);
                item.SubItems.Add(program.InstallLocation ?? string.Empty);
                _listView.Items.Add(item);
            }
        }
        finally
        {
            _listView.EndUpdate();
        }

        SetStatus($"{_view.Count} / {_all.Count} 个程序");
    }

    private IEnumerable<InstalledProgram> Sort<TKey>(
        IEnumerable<InstalledProgram> source,
        Func<InstalledProgram, TKey> selector)
    {
        return _sortAscending ? source.OrderBy(selector) : source.OrderByDescending(selector);
    }

    private static bool Contains(string? value, string filter)
    {
        return !string.IsNullOrEmpty(value) &&
               value.Contains(filter, StringComparison.OrdinalIgnoreCase);
    }

    private static string BuildTooltip(InstalledProgram program)
    {
        var lines = new List<string>
        {
            "名称: " + program.DisplayName,
            "类型: " + program.KindText,
            "版本: " + (program.Version ?? "-"),
            "发布者: " + (program.Publisher ?? "-"),
            "安装位置: " + (program.InstallLocation ?? "-"),
            "卸载命令: " + (program.UninstallString ?? "-"),
            "注册表/包标识: " + program.RegistryPath
        };

        if (program.IsSystemComponent) lines.Add("标记: 系统组件");
        if (program.IsUpdate) lines.Add("标记: 更新/补丁");
        return string.Join(Environment.NewLine, lines);
    }

    private List<InstalledProgram> SelectedPrograms =>
        _listView.SelectedItems.Cast<ListViewItem>()
            .Select(item => item.Tag as InstalledProgram)
            .Where(program => program is not null)
            .Cast<InstalledProgram>()
            .ToList();

    private InstalledProgram? SelectedProgram => SelectedPrograms.FirstOrDefault();

    private async Task UninstallSelectedAsync(bool quiet)
    {
        try
        {
            var selected = SelectedPrograms;
            if (selected.Count == 0)
            {
                MessageBox.Show(this, "请先选择一个程序。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (selected.Count > 1)
            {
                MessageBox.Show(this,
                    "普通/静默卸载一次只能处理一个程序。\r\n多选时请使用“强制删除”进行批量删除安装记录。",
                    "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var program = selected[0];

            if (program.Kind == ProgramKind.Uwp)
            {
                if (MessageBox.Show(this,
                        $"确定要卸载 UWP 应用“{program.DisplayName}”吗？",
                        "卸载 UWP 应用", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                {
                    return;
                }

                SetStatus("正在卸载 UWP 应用...");
                var result = await new UwpPackageService().RemoveAsync(program);
                MessageBox.Show(this, result.Message, result.Success ? "已提交" : "卸载失败",
                    MessageBoxButtons.OK,
                    result.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                await RefreshListAsync();
                return;
            }

            var command = quiet
                ? (program.QuietUninstallString ?? program.UninstallString)
                : program.UninstallString;

            if (string.IsNullOrWhiteSpace(command))
            {
                if (MessageBox.Show(this, "该程序没有提供卸载命令，是否执行“强制删除”？",
                        "没有卸载命令", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    await ForceRemoveSelectedAsync();
                }
                return;
            }

            var launch = UninstallService.Launch(program, quiet);
            if (!launch.Success)
            {
                MessageBox.Show(this, launch.Error, "启动卸载失败",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            SetStatus($"已启动卸载：{program.DisplayName}");
            MessageBox.Show(this, "卸载程序已启动。完成卸载后请点击“刷新”。",
                "已启动", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "操作失败：" + ex.Message, "错误",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task ForceRemoveSelectedAsync()
    {
        try
        {
            var selected = SelectedPrograms;
            if (selected.Count == 0)
            {
                MessageBox.Show(this, "请先选择一个程序。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (selected.Count > 1)
            {
                await BatchForceRemoveAsync(selected);
                return;
            }

            var program = selected[0];

            if (program.Kind != ProgramKind.Uwp &&
                program.Hive == RegistryHive.LocalMachine &&
                !Elevation.IsAdministrator)
            {
                if (MessageBox.Show(this,
                        "删除 HKLM 下的注册表项需要管理员权限。是否以管理员身份重新启动本程序？",
                        "需要管理员权限", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    if (Elevation.RestartElevated())
                    {
                        Close();
                    }
                    else
                    {
                        MessageBox.Show(this, "提权失败或被取消。", "错误",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
                return;
            }

            var action = program.Kind == ProgramKind.Uwp
                ? "将卸载该 UWP 应用，并允许你选择删除其数据目录。"
                : "将删除注册表卸载项，并允许你选择删除残留文件、快捷方式和注册表键。";

            if (MessageBox.Show(this,
                    $"确定要强制删除“{program.DisplayName}”吗？\r\n\r\n{action}\r\n此操作不可撤销。",
                    "确认强制删除", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                return;
            }

            var leftovers = LeftoverScanner.Find(program);
            IReadOnlyList<LeftoverItem> items = [];

            if (leftovers.Count > 0)
            {
                using var dialog = new LeftoverDialog(leftovers);
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                items = dialog.SelectedItems;
            }

            SetStatus("正在删除...");
            var message = await ForceRemover.RemoveAsync(program, items, new UwpPackageService());
            MessageBox.Show(this, message, "操作结果",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            await RefreshListAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "操作失败：" + ex.Message, "错误",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task BatchForceRemoveAsync(IReadOnlyList<InstalledProgram> programs)
    {
        var needAdmin = programs.Any(p =>
            p.Kind != ProgramKind.Uwp && p.Hive == RegistryHive.LocalMachine);

        if (needAdmin && !Elevation.IsAdministrator)
        {
            if (MessageBox.Show(this,
                    "所选项目包含 HKLM 注册表项，需要管理员权限。是否以管理员身份重新启动本程序？",
                    "需要管理员权限", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
            {
                if (Elevation.RestartElevated()) Close();
            }
            return;
        }

        if (MessageBox.Show(this,
                $"将对选中的 {programs.Count} 个程序执行批量强制删除。\r\n\r\n" +
                "只删除安装记录（UWP 应用会调用系统卸载接口），不删除文件或目录。\r\n" +
                "如需清理残留，请逐个使用“强制删除”。\r\n\r\n此操作不可撤销，是否继续？",
                "批量强制删除", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return;
        }

        SetStatus("正在批量删除...");
        var messages = new List<string>();
        var uwpService = new UwpPackageService();

        foreach (var program in programs)
        {
            if (program.Kind == ProgramKind.Uwp)
            {
                var result = await uwpService.RemoveAsync(program);
                messages.Add($"{program.DisplayName}: {result.Message}");
            }
            else
            {
                messages.Add($"{program.DisplayName}: {ForceRemover.RemoveRegistryEntry(program)}");
            }
        }

        MessageBox.Show(this, string.Join(Environment.NewLine, messages), "批量删除结果",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
        await RefreshListAsync();
    }

    private void SaveSnapshot()
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "快照文件 (*.json)|*.json",
            FileName = $"snapshot-{DateTime.Now:yyyyMMdd-HHmm}.json",
            Title = "保存安装快照"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            SnapshotService.Save(_all, dialog.FileName);
            SetStatus("已保存快照：" + dialog.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "保存快照失败：" + ex.Message, "错误",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void CompareSnapshot()
    {
        if (_all.Count == 0)
        {
            MessageBox.Show(this, "当前列表为空，请先刷新。", "提示",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Filter = "快照文件 (*.json)|*.json",
            Title = "选择要对比的安装快照"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var snapshot = SnapshotService.Load(dialog.FileName);
            var comparison = SnapshotService.Compare(snapshot, _all);
            using var diffDialog = new SnapshotDiffDialog(comparison, snapshot.CreatedUtc);
            diffDialog.ShowDialog(this);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "对比快照失败：" + ex.Message, "错误",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OpenInstallLocation()
    {
        var program = SelectedProgram;
        if (program is null) return;

        var path = program.InstallLocation;
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            var exe = UninstallService.ExtractExecutablePath(program.UninstallString);
            if (!string.IsNullOrWhiteSpace(exe))
            {
                path = Path.GetDirectoryName(exe);
            }
        }

        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            MessageBox.Show(this, "未找到安装目录。", "提示",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "无法打开目录：" + ex.Message, "错误",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OpenRegistryLocation()
    {
        var program = SelectedProgram;
        if (program is null) return;

        if (program.Kind == ProgramKind.Uwp)
        {
            MessageBox.Show(this, "UWP 应用没有传统的注册表卸载项，其信息保存在系统包数据库中。",
                "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        Clipboard.SetText(program.RegistryPath);
        Process.Start(new ProcessStartInfo("regedit.exe") { UseShellExecute = true });
        MessageBox.Show(this,
            "注册表路径已复制到剪贴板：\r\n" + program.RegistryPath +
            "\r\n\r\n可在注册表编辑器中粘贴定位。",
            "注册表位置", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void CopyName()
    {
        var program = SelectedProgram;
        if (program is null) return;

        Clipboard.SetText(program.DisplayName);
        SetStatus("已复制名称：" + program.DisplayName);
    }

    private void ExportCsv()
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "CSV 文件 (*.csv)|*.csv",
            FileName = $"installed-programs-{DateTime.Now:yyyyMMdd}.csv",
            Title = "导出已安装程序列表"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            CsvExporter.Export(_view, dialog.FileName);
            SetStatus("已导出：" + dialog.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "导出失败：" + ex.Message, "错误",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SetStatus(string text)
    {
        _statusLabel.Text = text;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _iconList.Images.Clear();
        foreach (var program in _all)
        {
            program.IconBitmap?.Dispose();
        }
        _iconList.Dispose();
        base.OnFormClosed(e);
    }
}
