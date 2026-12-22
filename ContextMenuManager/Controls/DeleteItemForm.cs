using BluePointLilac.Methods;
using ContextMenuManager.Methods;
using System.Drawing;
using System.Windows.Forms;

namespace ContextMenuManager.Controls
{
    /// <summary>确认删除菜单项，并选择软件以后再加回来时要不要自动关掉</summary>
    sealed class DeleteItemForm : Form
    {
        /// <summary>问用户是否删除。canKeepClosed 为 false 时（不能记录的项）只问是否删除</summary>
        public static bool Confirm(IWin32Window owner, string text, bool canKeepClosed, out bool keepClosed)
        {
            keepClosed = false;
            if(!canKeepClosed) return AppMessageBox.Show(text, MessageBoxButtons.YesNo) == DialogResult.Yes;
            using(DeleteItemForm form = new DeleteItemForm(text))
            {
                if(form.ShowDialog(owner) != DialogResult.Yes) return false;
                keepClosed = form.chkKeepClosed.Checked;
                return true;
            }
        }

        public DeleteItemForm(string text)
        {
            this.SuspendLayout();
            this.Font = SystemFonts.MessageBoxFont;
            this.Text = AppString.General.AppName;
            this.ShowIcon = this.ShowInTaskbar = false;
            this.MinimizeBox = this.MaximizeBox = false;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.StartPosition = FormStartPosition.CenterParent;
            this.TopMost = AppConfig.TopMost;
            this.AcceptButton = btnYes;
            this.CancelButton = btnNo;
            lblText.Text = text;
            this.Controls.AddRange(new Control[] { picIcon, lblText, chkKeepClosed, btnYes, btnNo });
            ToolTipBox.SetToolTip(chkKeepClosed, AppString.Tip.KeepDeletedClosed);
            this.ResumeLayout();

            int a = 20.DpiZoom();
            picIcon.Location = new Point(a, a);
            lblText.MaximumSize = new Size(420.DpiZoom(), 0);
            lblText.Location = new Point(picIcon.Right + a, a);
            chkKeepClosed.Location = new Point(lblText.Left, System.Math.Max(lblText.Bottom, picIcon.Bottom) + a);
            int width = System.Math.Max(System.Math.Max(lblText.Right, chkKeepClosed.Right) + a, 360.DpiZoom());
            btnNo.Location = new Point(width - a - btnNo.Width, chkKeepClosed.Bottom + a);
            btnYes.Location = new Point(btnNo.Left - a / 2 - btnYes.Width, btnNo.Top);
            this.ClientSize = new Size(width, btnNo.Bottom + a * 3 / 4);
        }

        readonly PictureBox picIcon = new PictureBox
        {
            SizeMode = PictureBoxSizeMode.AutoSize,
            Image = SystemIcons.Warning.ToBitmap()
        };
        readonly Label lblText = new Label { AutoSize = true };
        readonly CheckBox chkKeepClosed = new CheckBox
        {
            Text = AppString.Dialog.KeepDeletedClosed, AutoSize = true, Checked = true, Cursor = Cursors.Hand
        };
        readonly Button btnYes = new Button { Text = AppString.Menu.Delete, AutoSize = true, DialogResult = DialogResult.Yes };
        readonly Button btnNo = new Button { Text = ResourceString.Cancel, AutoSize = true, DialogResult = DialogResult.Cancel };
    }
}
