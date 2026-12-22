using BluePointLilac.Methods;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BluePointLilac.Controls
{
    /// <summary>工具栏右侧的搜索框：停止输入片刻后触发 Search，清空（或按 Esc）时关键字为空</summary>
    public sealed class SearchBox : Panel
    {
        public SearchBox(string hint)
        {
            this.SuspendLayout();
            this.BackColor = Color.White;
            this.Cursor = Cursors.IBeam;
            this.Size = new Size(MaxWidth, 28.DpiZoom());
            txtKeyword.Font = lblClear.Font = new Font(SystemFonts.MenuFont.FontFamily, SystemFonts.MenuFont.Size + 1F);
            this.Controls.AddRange(new Control[] { txtKeyword, lblClear });
            txtKeyword.HandleCreated += (sender, e) => SendMessage(txtKeyword.Handle, EM_SETCUEBANNER, new IntPtr(1), hint);
            txtKeyword.TextChanged += (sender, e) =>
            {
                lblClear.Visible = txtKeyword.TextLength > 0;
                timer.Stop();
                if(isSettingText) return;
                if(txtKeyword.TextLength == 0) RaiseSearch();
                else timer.Start();
            };
            txtKeyword.KeyDown += (sender, e) =>
            {
                if(e.KeyCode == Keys.Enter) RaiseSearch();
                else if(e.KeyCode == Keys.Escape) txtKeyword.Clear();
                else return;
                e.Handled = e.SuppressKeyPress = true;
            };
            //跳到某一页之后关键字还留着，点一下回到搜索结果
            txtKeyword.MouseDown += (sender, e) => { if(Keyword != "") RaiseSearch(); };
            this.MouseDown += (sender, e) => txtKeyword.Focus();
            lblClear.MouseDown += (sender, e) => { txtKeyword.Clear(); txtKeyword.Focus(); };
            timer.Tick += (sender, e) => RaiseSearch();
            this.ResumeLayout();
        }

        public static readonly int MaxWidth = 230.DpiZoom();
        public string Keyword => txtKeyword.Text.Trim();
        public event EventHandler Search;

        private bool isSettingText;
        private readonly Timer timer = new Timer { Interval = 200 };
        private readonly TextBox txtKeyword = new TextBox { BorderStyle = BorderStyle.None };
        private readonly Label lblClear = new Label
        {
            Text = "\u00D7",
            Visible = false,
            Cursor = Cursors.Hand,
            ForeColor = Color.Gray,
            TextAlign = ContentAlignment.MiddleCenter
        };

        private const int EM_SETCUEBANNER = 0x1501;
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        private void RaiseSearch()
        {
            timer.Stop();
            Search?.Invoke(this, null);
        }

        /// <summary>清空关键字，不触发 Search</summary>
        public void ClearSilently()
        {
            isSettingText = true;
            txtKeyword.Clear();
            isSettingText = false;
        }

        public void FocusAndSelectAll()
        {
            txtKeyword.Focus();
            txtKeyword.SelectAll();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int space = 8.DpiZoom();
            lblClear.SetBounds(this.Width - this.Height, 0, this.Height, this.Height);
            txtKeyword.SetBounds(space, (this.Height - txtKeyword.Height) / 2, Math.Max(0, lblClear.Left - space), txtKeyword.Height);
        }

        /// <summary>放到工具栏最右边（工具栏是流式布局，靠左边距顶过去），窗口太窄时缩短</summary>
        public void AddToToolBar(MyToolBar toolBar)
        {
            void Place()
            {
                int left = 0, space = 20.DpiZoom();
                foreach(Control ctr in toolBar.Controls)
                    if(ctr != this) left += ctr.Width + ctr.Margin.Horizontal;
                int free = toolBar.ClientSize.Width - left - 2 * space;
                bool enough = free >= 80.DpiZoom();//窗口还没显示时 Visible 读出来总是 false，不能拿它判断
                this.Visible = enough;
                if(!enough) return;
                this.Width = Math.Min(MaxWidth, free);
                this.Margin = new Padding(space + free - this.Width, (toolBar.Height - this.Height) / 2, 0, 0);
            }
            toolBar.Controls.Add(this);
            toolBar.Resize += (sender, e) => Place();
            Place();
        }
    }
}
