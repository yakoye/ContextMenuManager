using BluePointLilac.Methods;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace BluePointLilac.Controls
{
    public sealed class MySideBar : Panel
    {
        public MySideBar()
        {
            this.Dock = DockStyle.Left;
            this.ItemHeight = MaxItemHeight;
            this.Font = SystemFonts.MenuFont;
            this.Font = new Font(this.Font.FontFamily, this.Font.Size + 1F);
            this.ForeColor = Theme.Text;
            this.BackColor = Theme.Bar;
            this.BackgroundImageLayout = ImageLayout.None;
            this.Controls.AddRange(new Control[] { LblSeparator, PnlSelected, PnlHovered });
            PnlHovered.Paint += PaintItem;
            PnlSelected.Paint += PaintItem;
            this.SelectedIndex = -1;
        }

        private string[] itemNames;
        public string[] ItemNames
        {
            get => itemNames;
            set
            {
                itemNames = value;
                if(value != null && !IsFixedWidth)
                {
                    int maxWidth = 0;
                    Array.ForEach(value, str => maxWidth = Math.Max(maxWidth, GetItemWidth(str)));
                    this.Width = maxWidth + 2 * HorizontalSpace;
                }
                PnlHovered.Width = PnlSelected.Width = this.Width;
                ItemHeight = GetFitItemHeight();
                PaintItems();
                SelectedIndex = -1;
            }
        }

        private static readonly int MaxItemHeight = 31.DpiZoom();
        private static readonly int MinItemHeight = 24.DpiZoom();
        private int itemHeight;
        public int ItemHeight
        {
            get => itemHeight;
            set => PnlHovered.Height = PnlSelected.Height = itemHeight = value;
        }//项上下边缘距离
        public int TopSpace { get; set; } = 6.DpiZoom();//第一项顶部与上边缘的距离
        public int HorizontalSpace { get; set; } = 20.DpiZoom();//项文字与项左右边缘距离
        private float VerticalSpace => (itemHeight - TextHeight) * 0.5F;//项文字与项上下边缘距离
        private int TextHeight => TextRenderer.MeasureText(" ", Font).Height;//项文字高度
        public bool IsFixedWidth { get; set; } = true;//是否固定宽度

        public Color SeparatorColor
        {
            get => LblSeparator.BackColor;
            set => LblSeparator.BackColor = value;
        }//分隔线颜色
        public Color SelectedForeColor
        {
            get => PnlSelected.ForeColor;
            set => PnlSelected.ForeColor = value;
        }
        public Color HoveredForeColor
        {
            get => PnlHovered.ForeColor;
            set => PnlHovered.ForeColor = value;
        }

        readonly Panel PnlSelected = new Panel
        {
            BackColor = Theme.Bar,
            ForeColor = Theme.Accent,
            Enabled = false
        };
        readonly Panel PnlHovered = new Panel
        {
            BackColor = Theme.Bar,
            ForeColor = Theme.Text,
            Enabled = false
        };
        readonly Label LblSeparator = new Label
        {
            BackColor = Theme.Border,
            Dock = DockStyle.Right,
            Width = 1,
        };

        /// <summary>窗口较矮、放不下所有项时把每项的高度缩小一些</summary>
        private int GetFitItemHeight()
        {
            if(itemNames == null || itemNames.Length == 0 || this.ClientSize.Height <= 0) return MaxItemHeight;
            int height = (this.ClientSize.Height - TopSpace - 2) / itemNames.Length;
            return Math.Max(MinItemHeight, Math.Min(MaxItemHeight, height));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if(itemNames == null) return;
            int height = GetFitItemHeight();
            if(height == ItemHeight) return;
            ItemHeight = height;
            PaintItems();
            RefreshItem(PnlSelected, SelectedIndex);
            RefreshItem(PnlHovered, -1);
        }

        /// <summary>获取项目宽度</summary>
        public int GetItemWidth(string str)
        {
            return TextRenderer.MeasureText(str, Font).Width + 2 * HorizontalSpace;
        }

        /// <summary>绘制所有项目作为底图</summary>
        private void PaintItems()
        {
            this.BackgroundImage = new Bitmap(Width, ItemHeight * ItemNames.Length);
            using(Graphics g = Graphics.FromImage(BackgroundImage))
            {
                g.Clear(BackColor);
                if(itemNames == null) return;
                for(int i = 0; i < itemNames.Length; i++)
                {
                    if(itemNames[i] != null)
                    {
                        g.DrawString(itemNames[i], Font, new SolidBrush(ForeColor),
                            new PointF(HorizontalSpace, TopSpace + i * ItemHeight + VerticalSpace));
                    }
                    else
                    {
                        g.DrawLine(new Pen(SeparatorColor),
                            new PointF(HorizontalSpace, TopSpace + (i + 0.5F) * ItemHeight),
                            new PointF(Width - HorizontalSpace, TopSpace + (i + 0.5F) * ItemHeight)
                        );
                    }
                }
            }
        }

        /// <summary>刷新选中的项目</summary>
        private void RefreshItem(Panel panel, int index)
        {
            panel.Top = index < 0 ? -ItemHeight : (TopSpace + index * ItemHeight);
            panel.Text = index < 0 ? null : ItemNames[index];
            panel.Refresh();
        }

        /// <summary>绘制选中的项目</summary>
        private void PaintItem(object sender, PaintEventArgs e)
        {
            Control ctr = (Control)sender;
            bool isSelected = ctr == PnlSelected;
            float space = 5F.DpiZoom(), barHeight = 16F.DpiZoom();
            e.Graphics.FillRoundedRect(isSelected ? Theme.AccentBack : Theme.BarHover,
                new RectangleF(space, 1, ctr.Width - 2 * space - 1, ctr.Height - 3), 5F.DpiZoom());
            if(isSelected) e.Graphics.FillRoundedRect(Theme.Accent,
                new RectangleF(space, (ctr.Height - barHeight) / 2, 3F.DpiZoom(), barHeight), 1.5F.DpiZoom());
            e.Graphics.DrawString(ctr.Text, Font,
                new SolidBrush(ctr.ForeColor),
                new PointF(HorizontalSpace, VerticalSpace));
        }

        /// <summary>显示选中的项目</summary>
        private void ShowItem(Panel panel, MouseEventArgs e)
        {
            if(itemNames == null) return;
            int index = (e.Y - TopSpace) / ItemHeight;
            if(index >= itemNames.Length || index < 0 || string.IsNullOrEmpty(itemNames[index]) || index == SelectedIndex)
            {
                this.Cursor = Cursors.Default;
                HoveredIndex = SelectedIndex;
            }
            else
            {
                this.Cursor = Cursors.Hand;
                if(panel == PnlSelected) SelectedIndex = index;
                else HoveredIndex = index;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            ShowItem(PnlHovered, e);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(e.Button == MouseButtons.Left) ShowItem(PnlSelected, e);
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            HoveredIndex = SelectedIndex;
        }

        public event EventHandler SelectIndexChanged;

        public event EventHandler HoverIndexChanged;

        private int selectIndex;
        public int SelectedIndex
        {
            get => selectIndex;
            set
            {
                if(selectIndex == value) return;
                selectIndex = value;
                HoveredIndex = value;
                RefreshItem(PnlHovered, -1);//选中的项不再叠加鼠标经过的样子
                RefreshItem(PnlSelected, value);
                SelectIndexChanged?.Invoke(this, null);
            }
        }

        private int hoverIndex;
        public int HoveredIndex
        {
            get => hoverIndex;
            set
            {
                if(hoverIndex == value) return;
                RefreshItem(PnlHovered, value == SelectedIndex ? -1 : value);
                hoverIndex = value;
                HoverIndexChanged?.Invoke(this, null);
            }
        }
    }
}