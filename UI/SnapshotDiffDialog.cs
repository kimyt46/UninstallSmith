using System.Drawing;
using UninstallSmith.Services;

namespace UninstallSmith.UI;

public sealed class SnapshotDiffDialog : Form
{
    public SnapshotDiffDialog(SnapshotComparison comparison, DateTime snapshotTime)
    {
        Text = "安装快照对比";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(860, 520);
        MinimumSize = new Size(700, 400);

        var summary = new Label
        {
            Dock = DockStyle.Top,
            Height = 44,
            Padding = new Padding(10, 10, 10, 4),
            Text = $"快照时间：{snapshotTime.ToLocalTime():yyyy-MM-dd HH:mm:ss}    " +
                   $"新增 {comparison.Added.Count}，移除 {comparison.Removed.Count}，版本变化 {comparison.Changed.Count}"
        };

        var list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true
        };
        list.Columns.Add("变化", 90);
        list.Columns.Add("名称", 320);
        list.Columns.Add("类型", 80);
        list.Columns.Add("旧版本", 150);
        list.Columns.Add("新版本", 150);

        foreach (var entry in comparison.Added)
        {
            var item = new ListViewItem("新增") { ForeColor = Color.DarkGreen };
            item.SubItems.Add(entry.Name);
            item.SubItems.Add(entry.Kind);
            item.SubItems.Add(string.Empty);
            item.SubItems.Add(entry.Version ?? string.Empty);
            list.Items.Add(item);
        }

        foreach (var entry in comparison.Removed)
        {
            var item = new ListViewItem("移除") { ForeColor = Color.Firebrick };
            item.SubItems.Add(entry.Name);
            item.SubItems.Add(entry.Kind);
            item.SubItems.Add(entry.Version ?? string.Empty);
            item.SubItems.Add(string.Empty);
            list.Items.Add(item);
        }

        foreach (var (before, after) in comparison.Changed)
        {
            var item = new ListViewItem("版本变化") { ForeColor = Color.DarkOrange };
            item.SubItems.Add(after.Name);
            item.SubItems.Add(after.Kind);
            item.SubItems.Add(before.Version ?? string.Empty);
            item.SubItems.Add(after.Version ?? string.Empty);
            list.Items.Add(item);
        }

        if (comparison.TotalChanges == 0)
        {
            var item = new ListViewItem("无变化");
            item.SubItems.Add("与快照相比没有检测到变化");
            list.Items.Add(item);
        }

        var closeButton = new Button
        {
            Text = "关闭",
            DialogResult = DialogResult.OK,
            Width = 80,
            Height = 28
        };
        var buttonPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            Height = 44,
            Padding = new Padding(10, 6, 10, 6)
        };
        buttonPanel.Controls.Add(closeButton);

        Controls.Add(list);
        Controls.Add(buttonPanel);
        Controls.Add(summary);
        AcceptButton = closeButton;
        CancelButton = closeButton;
    }
}
