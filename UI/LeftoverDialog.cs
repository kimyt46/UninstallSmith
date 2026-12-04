using System.Drawing;
using UninstallSmith.Services;

namespace UninstallSmith.UI;

public sealed class LeftoverDialog : Form
{
    private readonly CheckedListBox _list = new();

    public LeftoverDialog(IReadOnlyList<LeftoverItem> items)
    {
        Text = "选择要删除的残留项";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(760, 460);

        var label = new Label
        {
            Dock = DockStyle.Top,
            Height = 58,
            Padding = new Padding(10, 10, 10, 4),
            Text = "程序注册信息 / UWP 包将被移除。下面列出可能相关的残留项，" +
                   "请确认后勾选（目录默认选中，快捷方式和注册表键默认不选）："
        };

        _list.Dock = DockStyle.Fill;
        _list.CheckOnClick = true;
        _list.IntegralHeight = false;
        foreach (var item in items)
        {
            _list.Items.Add(item, item.DefaultChecked);
        }

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            Height = 48,
            Padding = new Padding(10, 8, 10, 8)
        };

        var okButton = new Button
        {
            Text = "删除选中项",
            DialogResult = DialogResult.OK,
            Width = 110,
            Height = 28
        };
        var cancelButton = new Button
        {
            Text = "取消",
            DialogResult = DialogResult.Cancel,
            Width = 80,
            Height = 28
        };

        var selectAllButton = new Button { Text = "全选", Width = 70, Height = 28 };
        selectAllButton.Click += (_, _) => SetAllChecked(true);
        var selectNoneButton = new Button { Text = "全不选", Width = 70, Height = 28 };
        selectNoneButton.Click += (_, _) => SetAllChecked(false);

        buttons.Controls.Add(okButton);
        buttons.Controls.Add(cancelButton);
        buttons.Controls.Add(selectAllButton);
        buttons.Controls.Add(selectNoneButton);

        Controls.Add(_list);
        Controls.Add(buttons);
        Controls.Add(label);

        AcceptButton = okButton;
        CancelButton = cancelButton;
    }

    public IReadOnlyList<LeftoverItem> SelectedItems =>
        _list.CheckedItems.Cast<LeftoverItem>().ToList();

    private void SetAllChecked(bool value)
    {
        for (var i = 0; i < _list.Items.Count; i++)
        {
            _list.SetItemChecked(i, value);
        }
    }
}
