using BluePointLilac.Methods;
using ContextMenuManager.Methods;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ContextMenuManager.Controls
{
    /// <summary>
    /// 列出软件新加的右键菜单，勾选要关掉的。
    /// OK：关掉勾选的，其余保留；No：都保留；直接关窗口（Cancel）：下次打开程序时再提示
    /// </summary>
    sealed class NewMenusForm : Form
    {
        public NewMenusForm(List<NewMenus.Item> items) : this(items, AppString.Dialog.NewMenusTitle, AppString.Dialog.NewMenusInfo,
            AppString.Dialog.NewMenusProgram, AppString.Dialog.NewMenusClose, AppString.Dialog.NewMenusKeep) { }

        public NewMenusForm(List<NewMenus.Item> items, string title, string info, string programHeader, string okText, string noText)
        {
            this.SuspendLayout();
            this.Font = SystemFonts.MessageBoxFont;
            this.Text = title;
            lblInfo.Text = info;
            btnClose.Text = okText;
            btnKeep.Text = noText;
            this.ShowIcon = this.ShowInTaskbar = false;
            this.MinimizeBox = this.MaximizeBox = false;
            this.SizeGripStyle = SizeGripStyle.Hide;
            this.StartPosition = FormStartPosition.CenterParent;
            this.TopMost = AppConfig.TopMost;
            this.ClientSize = new Size(720, 400).DpiZoom();
            this.MinimumSize = new Size(520, 300).DpiZoom();
            this.Controls.AddRange(new Control[] { lblInfo, listView, chkSelectAll, btnClose, btnKeep });

            listView.Columns.Add(AppString.Dialog.NewMenusName, 200.DpiZoom());
            listView.Columns.Add(AppString.Dialog.NewMenusPlace, 190.DpiZoom());
            listView.Columns.Add(programHeader, 270.DpiZoom());
            //同一个菜单常常同时加到文件、文件夹等好几处，合成一行
            foreach(var group in items.GroupBy(item => new { item.Text, item.Program }).OrderBy(g => g.Key.Program).ThenBy(g => g.Key.Text))
            {
                string places = string.Join(" / ", group.Select(item => item.Place).Distinct().ToArray());
                listView.Items.Add(new ListViewItem(new[] { group.Key.Text, places, group.Key.Program ?? "" })
                {
                    Tag = group.ToList(),
                    Checked = group.All(item => item.Checked),
                    ToolTipText = $"{group.Key.Text}\r\n{places}\r\n{group.Key.Program}"
                });
            }
            chkSelectAll.Click += (sender, e) =>
            {
                foreach(ListViewItem item in listView.Items) item.Checked = chkSelectAll.Checked;
            };
            void UpdateButtons()
            {
                btnClose.Enabled = listView.CheckedItems.Count > 0;
                chkSelectAll.Checked = listView.CheckedItems.Count == listView.Items.Count;
            }
            listView.ItemChecked += (sender, e) => UpdateButtons();
            UpdateButtons();
            this.ResumeLayout();
        }

        /// <summary>勾选要关掉的菜单项</summary>
        public List<NewMenus.Item> SelectedItems => listView.CheckedItems.Cast<ListViewItem>()
            .SelectMany(item => (List<NewMenus.Item>)item.Tag).ToList();

        readonly Label lblInfo = new Label { AutoSize = false };
        readonly ListView listView = new ListView
        {
            View = View.Details,
            CheckBoxes = true,
            FullRowSelect = true,
            ShowItemToolTips = true,
            HeaderStyle = ColumnHeaderStyle.Nonclickable
        };
        readonly CheckBox chkSelectAll = new CheckBox { Text = AppString.Dialog.SelectAll, AutoSize = true, Cursor = Cursors.Hand };
        readonly Button btnClose = new Button { AutoSize = true, Enabled = false, DialogResult = DialogResult.OK };
        readonly Button btnKeep = new Button { AutoSize = true, DialogResult = DialogResult.No };

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int a = 16.DpiZoom(), w = this.ClientSize.Width, h = this.ClientSize.Height;
            lblInfo.SetBounds(a, a, w - 2 * a, 40.DpiZoom());
            btnKeep.Location = new Point(w - a - btnKeep.Width, h - a - btnKeep.Height);
            btnClose.Location = new Point(btnKeep.Left - a - btnClose.Width, btnKeep.Top);
            chkSelectAll.Location = new Point(a, btnKeep.Top + (btnKeep.Height - chkSelectAll.Height) / 2);
            listView.SetBounds(a, lblInfo.Bottom, w - 2 * a, btnKeep.Top - a - lblInfo.Bottom);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if(e.KeyCode == Keys.Escape) this.Close();
            base.OnKeyDown(e);
        }
    }
}
