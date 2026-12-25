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
            this.BackColor = Theme.Bar;
            this.DoubleBuffered = true;
            this.ResizeRedraw = true;
            this.Cursor = Cursors.IBeam;
            this.Size = new Size(MaxWidth, 32.DpiZoom());
            txtKeyword.Font = new Font(SystemFonts.MenuFont.FontFamily, SystemFonts.MenuFont.Size + 1F);
            this.Controls.AddRange(new Control[] { txtKeyword, picClear });
            txtKeyword.HandleCreated += (sender, e) => SendMessage(txtKeyword.Handle, EM_SETCUEBANNER, new IntPtr(1), hint);
            txtKeyword.TextChanged += (sender, e) =>
            {
                picClear.Visible = txtKeyword.TextLength > 0;
                this.PerformLayout();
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
            picClear.MouseDown += (sender, e) => { txtKeyword.Clear(); txtKeyword.Focus(); };
            txtKeyword.GotFocus += (sender, e) => this.Invalidate();
            txtKeyword.LostFocus += (sender, e) => this.Invalidate();
            timer.Tick += (sender, e) => RaiseSearch();
            this.ResumeLayout();
        }

        public static readonly int MaxWidth = 250.DpiZoom();
        public string Keyword => txtKeyword.Text.Trim();
        public event EventHandler Search;

        private bool isSettingText;
        private readonly Timer timer = new Timer { Interval = 200 };
        private readonly TextBox txtKeyword = new TextBox { BorderStyle = BorderStyle.None, BackColor = Color.White, ForeColor = Theme.Text };
        private static readonly Glyph SearchGlyph = new Glyph("O 10.5 10.5 6 M 15 15 L 20 20");
        private static readonly Glyph ClearGlyph = new Glyph("M 6 6 L 18 18 M 18 6 L 6 18");
        private readonly PictureBox picClear = new PictureBox
        {
            Image = ClearGlyph.GetImage(14.DpiZoom(), 14.DpiZoom(), Theme.SubText),
            SizeMode = PictureBoxSizeMode.CenterImage,
            BackColor = Color.White,
            Visible = false,
            Cursor = Cursors.Hand
        };

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using(var path = Theme.RoundedRect(new RectangleF(0.5F, 0.5F, Width - 2, Height - 2), 5F.DpiZoom()))
            using(Pen pen = new Pen(txtKeyword.Focused ? Theme.Accent : Color.FromArgb(205, 205, 205)))
            {
                e.Graphics.FillPath(Brushes.White, path);
                e.Graphics.DrawPath(pen, path);
            }
            int size = 16.DpiZoom();
            e.Graphics.DrawImageUnscaled(SearchGlyph.GetImage(size, size, Theme.SubText), 9.DpiZoom(), (Height - size) / 2);
        }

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
            int left = 31.DpiZoom(), border = 4.DpiZoom(), size = this.Height - 2 * border;
            picClear.SetBounds(this.Width - size - border, border, size, size);
            txtKeyword.SetBounds(left, (this.Height - txtKeyword.Height) / 2, Math.Max(0, (txtKeyword.TextLength > 0 ? picClear.Left : this.Width - 2 * border) - left), txtKeyword.Height);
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
