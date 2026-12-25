using BluePointLilac.Methods;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace BluePointLilac.Controls
{
    public class MyListBox : Panel
    {
        public MyListBox()
        {
            this.AutoScroll = true;
            this.BackColor = Theme.Content;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            //使滚动幅度与MyListItem的高度相配合，防止滚动过快导致来不及重绘界面变花
            base.OnMouseWheel(new MouseEventArgs(e.Button, e.Clicks, e.X, e.Y, Math.Sign(e.Delta) * 50.DpiZoom()));
        }
    }

    public class MyList : FlowLayoutPanel
    {
        public MyListBox Owner
        {
            get => (MyListBox)this.Parent;
            set => this.Parent = value;
        }

        public MyList(MyListBox owner) : this()
        {
            this.Owner = owner;
        }

        public MyList()
        {
            this.AutoSize = true;
            this.WrapContents = true;
            this.Dock = DockStyle.Top;
            this.DoubleBuffered = true;
            this.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            this.MouseWheel += (sender, e) =>
            {
                foreach(Control ctr in this.Controls) ctr.ContextMenuStrip?.Close();
            };
        }

        private Control resizeSource;
        /// <summary>所在容器改变大小时调整各项宽度（整个列表只订阅一次，不随列表项增加、残留）</summary>
        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            if(resizeSource != null) resizeSource.Resize -= OwnerResize;
            resizeSource = this.Parent;
            if(resizeSource != null) resizeSource.Resize += OwnerResize;
        }

        private void OwnerResize(object sender, EventArgs e)
        {
            this.SuspendLayout();
            foreach(Control ctr in this.Controls) ResizeItem(ctr);
            this.ResumeLayout();
        }

        private void ResizeItem(Control item)
        {
            if(this.Parent != null) item.Width = this.Parent.Width - item.Margin.Horizontal;
        }

        /// <summary>加载一批列表项：中途不排版，全部加完再排一次</summary>
        public void LoadInBatch(Action load)
        {
            Control parent = this.Parent;
            parent?.SuspendLayout();
            this.SuspendLayout();
            try { load(); }
            finally
            {
                this.ResumeLayout();
                parent?.ResumeLayout();
            }
        }

        /// <summary>
        /// 空闲预加载后提前把各列表项的窗口建好（此时排版已完成，不会反复调整），显示时就不用再等。
        /// 每次最多做 maxMilliseconds，免得卡住界面，返回是否已全部建好
        /// </summary>
        public bool CreateHandles(int maxMilliseconds)
        {
            void Create(Control ctr)
            {
                if(ctr.Handle == IntPtr.Zero) return;
                foreach(Control child in ctr.Controls) Create(child);
            }
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            foreach(Control item in this.Controls)
            {
                if(item.IsHandleCreated) continue;
                if(watch.ElapsedMilliseconds >= maxMilliseconds) return false;
                Create(item);
            }
            return true;
        }

        /// <summary>鼠标经过列表项时是否把焦点移过去（旧系统上滚轮只对有焦点的控件有效）</summary>
        public bool FocusHoveredItem { get; set; } = true;

        private MyListItem hoveredItem;
        public MyListItem HoveredItem
        {
            get => hoveredItem;
            set
            {
                if(hoveredItem == value) return;
                if(hoveredItem != null)
                {
                    hoveredItem.ForeColor = Theme.Text;
                    hoveredItem.BackColor = Theme.Content;
                }
                hoveredItem = value;
                if(hoveredItem != null)
                {
                    value.ForeColor = Theme.Accent;
                    value.BackColor = Theme.ContentHover;
                    if(FocusHoveredItem) value.Focus();
                }
                HoveredItemChanged?.Invoke(this, null);
            }
        }

        public event EventHandler HoveredItemChanged;

        public void AddItem(MyListItem item)
        {
            this.SuspendLayout();
            item.Parent = this;
            item.MouseEnter += (sender, e) => HoveredItem = item;
            ResizeItem(item);
            this.ResumeLayout();
        }

        public void AddItems(MyListItem[] items)
        {
            Array.ForEach(items, item => AddItem(item));
        }

        public void AddItems(List<MyListItem> items)
        {
            items.ForEach(item => AddItem(item));
        }

        public void SetItemIndex(MyListItem item, int newIndex)
        {
            this.Controls.SetChildIndex(item, newIndex);
        }

        public int GetItemIndex(MyListItem item)
        {
            return Controls.GetChildIndex(item);
        }

        public void InsertItem(MyListItem item, int index)
        {
            if(item == null) return;
            this.AddItem(item);
            this.SetItemIndex(item, index);
        }

        public virtual void ClearItems()
        {
            if(this.Controls.Count == 0) return;
            this.SuspendLayout();
            for(int i = this.Controls.Count - 1; i >= 0; i--)
            {
                Control ctr = this.Controls[i];
                this.Controls.Remove(ctr);
                ctr.Dispose();
            }
            this.ResumeLayout();
        }

        public void SortItemByText()
        {
            List<MyListItem> items = new List<MyListItem>();
            foreach(MyListItem item in this.Controls) items.Add(item);
            this.SuspendLayout();
            this.Controls.Clear();
            items.Sort(new TextComparer());
            items.ForEach(item => this.AddItem(item));
            this.ResumeLayout();
        }

        public class TextComparer : IComparer<MyListItem>
        {
            public int Compare(MyListItem x, MyListItem y)
            {
                if(x.Equals(y)) return 0;
                string[] strs = { x.Text, y.Text };
                Array.Sort(strs);
                if(strs[0] == x.Text) return -1;
                else return 1;
            }
        }
    }

    public class MyListItem : Panel
    {
        public MyListItem()
        {
            this.SuspendLayout();
            this.HasImage = true;
            this.DoubleBuffered = true;
            this.Height = 50.DpiZoom();
            this.Margin = new Padding(0);
            this.Font = SystemFonts.IconTitleFont;
            this.ForeColor = Theme.Text;
            this.BackColor = Theme.Content;
            this.Controls.AddRange(new Control[] { lblSeparator, flpControls, lblText, picImage });
            this.Resize += (Sender, e) => pnlScrollbar.Height = this.ClientSize.Height - lblSeparator.Height;
            flpControls.SizeChanged += (sender, e) => UpdateTextWidth();
            flpControls.LocationChanged += (sender, e) => UpdateTextWidth();
            flpControls.MouseClick += (sender, e) => this.OnMouseClick(e);
            flpControls.MouseEnter += (sender, e) => this.OnMouseEnter(e);
            flpControls.MouseDown += (sender, e) => this.OnMouseDown(e);
            lblSeparator.SetEnabled(false);
            lblText.SetEnabled(false);
            CenterControl(lblText);
            CenterControl(picImage);
            AddCtr(pnlScrollbar, 0);
            this.ResumeLayout();
        }

        public Image Image
        {
            get => picImage.Image;
            set => picImage.Image = value;
        }
        public new string Text
        {
            get => lblText.Text;
            set => lblText.Text = value;
        }
        public new Font Font
        {
            get => lblText.Font;
            set => lblText.Font = value;
        }
        public new Color ForeColor
        {
            get => lblText.ForeColor;
            set => lblText.ForeColor = value;
        }

        private bool hasImage;
        public bool HasImage
        {
            get => hasImage;
            set
            {
                hasImage = value;
                picImage.Visible = value;
                lblText.Left = (value ? 60 : 20).DpiZoom();
            }
        }

        private readonly ItemLabel lblText = new ItemLabel
        {
            AutoSize = true,
            Name = "Text"
        };
        private readonly PictureBox picImage = new PictureBox
        {
            SizeMode = PictureBoxSizeMode.AutoSize,
            Left = 20.DpiZoom(),
            Enabled = false,
            Name = "Image"
        };
        private readonly FlowLayoutPanel flpControls = new FlowLayoutPanel
        {
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            Anchor = AnchorStyles.Right,
            AutoSize = true,
            Name = "Controls"
        };
        private readonly Label lblSeparator = new Label
        {
            BackColor = Theme.Border,
            Dock = DockStyle.Bottom,
            Name = "Separator",
            Height = 1
        };//分割线
        private readonly Panel pnlScrollbar = new Panel
        {
            Width = SystemInformation.VerticalScrollBarWidth,
            Enabled = false
        };//预留滚动条宽度

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e); OnMouseEnter(null);
        }

        /// <summary>文字太长时在右边的按钮前截断</summary>
        private void UpdateTextWidth() => lblText.VisibleWidth = flpControls.Left - lblText.Left - 8.DpiZoom();

        /// <summary>第一行是名称，后面的行（路径等）用次要颜色；放不下时末尾显示省略号</summary>
        private sealed class ItemLabel : Label
        {
            /// <summary>文字放不下，末尾要显示省略号</summary>
            private bool isCut;
            private int visibleWidth = int.MaxValue;
            public int VisibleWidth
            {
                get => visibleWidth;
                set
                {
                    if(visibleWidth == value) return;
                    visibleWidth = value;
                    //原来被截断的，或现在放不下的，才需要重新调整大小
                    if(isCut || value < this.Width) this.Size = this.GetPreferredSize(Size.Empty);
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                string[] lines = GetLines();
                TextFormatFlags ellipsis = isCut ? TextFormatFlags.EndEllipsis : TextFormatFlags.Default;
                for(int i = 0; i < lines.Length; i++)
                {
                    int top = this.Height * i / lines.Length;
                    Rectangle rect = new Rectangle(0, top, this.Width, this.Height * (i + 1) / lines.Length - top);
                    TextRenderer.DrawText(e.Graphics, lines[i], this.Font, rect, i == 0 ? this.ForeColor : Theme.SubText,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | ellipsis | GetPrefixFlag(i));
                }
            }

            private string[] GetLines() => this.Text.Replace("\r\n", "\n").Split('\n');

            /// <summary>名称里的 &amp; 是菜单快捷键标记，不显示；后面几行（路径）里的原样显示</summary>
            private static TextFormatFlags GetPrefixFlag(int line) => line == 0 ? TextFormatFlags.HidePrefix : TextFormatFlags.NoPrefix;

            public override Size GetPreferredSize(Size proposedSize)
            {
                Size size = base.GetPreferredSize(proposedSize);
                //系统按“& 不显示”来量，路径里有 & 时会量短
                if(this.Text.IndexOf('&') >= 0 && this.Text.IndexOf('\n') >= 0)
                {
                    string[] lines = GetLines();
                    for(int i = 0; i < lines.Length; i++)
                        size.Width = Math.Max(size.Width, TextRenderer.MeasureText(lines[i], this.Font, Size.Empty, GetPrefixFlag(i)).Width);
                }
                bool cut = size.Width > visibleWidth;
                if(cut != isCut) { isCut = cut; this.Invalidate(); }
                if(cut) size.Width = Math.Max(1, visibleWidth);
                return size;
            }
        }

        private void CenterControl(Control ctr)
        {
            void reSize()
            {
                if(ctr.Parent == null) return;
                int top = (this.ClientSize.Height - ctr.Height) / 2;
                ctr.Top = top;
                if(ctr.Parent == flpControls)
                {
                    //底下留出分割线的位置
                    ctr.Margin = new Padding(0, top, ctr.Margin.Right, Math.Max(0, this.ClientSize.Height - ctr.Height - top - lblSeparator.Height));
                }
            }
            ctr.Parent.Resize += (sender, e) => reSize();
            ctr.Resize += (sender, e) => reSize();
            reSize();
        }

        public void AddCtr(Control ctr)
        {
            //图标按钮自带一圈空白，间距小一些
            AddCtr(ctr, (ctr is PictureButton ? 8 : 16).DpiZoom());
        }

        public void AddCtr(Control ctr, int space)
        {
            this.SuspendLayout();
            ctr.Parent = flpControls;
            ctr.Margin = new Padding(0, 0, space, 0);
            ctr.MouseEnter += (sender, e) => this.OnMouseEnter(e);
            ctr.MouseDown += (sender, e) => this.OnMouseEnter(e);
            CenterControl(ctr);
            this.ResumeLayout();
        }

        public void AddCtrs(Control[] ctrs)
        {
            Array.ForEach(ctrs, ctr => AddCtr(ctr));
        }

        public void RemoveCtrAt(int index)
        {
            if(flpControls.Controls.Count > index) flpControls.Controls.RemoveAt(index + 1);
        }

        public int GetCtrIndex(Control ctr)
        {
            return flpControls.Controls.GetChildIndex(ctr, true) - 1;
        }

        public void SetCtrIndex(Control ctr, int newIndex)
        {
            flpControls.Controls.SetChildIndex(ctr, newIndex + 1);
        }
    }
}