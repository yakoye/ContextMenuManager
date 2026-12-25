using BluePointLilac.Methods;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace BluePointLilac.Controls
{
    public sealed class MyToolBar : FlowLayoutPanel
    {
        public MyToolBar()
        {
            this.Height = 72.DpiZoom();
            this.Dock = DockStyle.Top;
            this.DoubleBuffered = true;
            this.BackColor = Theme.Bar;
        }

        private MyToolBarButton selectedButton;
        public MyToolBarButton SelectedButton
        {
            get => selectedButton;
            set
            {
                if(selectedButton == value) return;
                if(selectedButton != null)
                {
                    selectedButton.IsSelected = false;
                    selectedButton.Cursor = Cursors.Hand;
                }
                selectedButton = value;
                if(selectedButton != null)
                {
                    selectedButton.IsSelected = true;
                    selectedButton.Cursor = Cursors.Default;
                }
                SelectedButtonChanged?.Invoke(this, null);
            }
        }

        public event EventHandler SelectedButtonChanged;

        public int SelectedIndex
        {
            get
            {
                if(SelectedButton == null) return -1;
                else return Controls.GetChildIndex(SelectedButton);
            }
            set
            {
                if(value < 0 || value >= this.Controls.Count) SelectedButton = null;
                else SelectedButton = (MyToolBarButton)Controls[value];
            }
        }

        public void AddButton(MyToolBarButton button)
        {
            this.SuspendLayout();
            button.Parent = this;
            button.Margin = new Padding(8, 6, 0, 0).DpiZoom();
            button.MouseDown += (sender, e) =>
            {
                if(e.Button == MouseButtons.Left && button.CanBeSelected) SelectedButton = button;
            };
            button.MouseEnter += (sender, e) => button.IsHovered = true;
            button.MouseLeave += (sender, e) => button.IsHovered = false;
            this.ResumeLayout();
        }

        public void AddButtons(MyToolBarButton[] buttons)
        {
            int maxWidth = 72.DpiZoom();
            Array.ForEach(buttons, button => maxWidth = Math.Max(maxWidth, TextRenderer.MeasureText(button.Text, button.Font).Width + 8.DpiZoom()));
            Array.ForEach(buttons, button => { button.Width = maxWidth; AddButton(button); });
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using(Pen pen = new Pen(Theme.Border)) e.Graphics.DrawLine(pen, 0, Height - 1, Width, Height - 1);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            this.Invalidate();
        }
    }

    public sealed class MyToolBarButton : Panel
    {
        private static readonly int GlyphSize = 26.DpiZoom();

        public MyToolBarButton(Glyph glyph, string text)
        {
            this.glyph = glyph;
            this.text = text;
            this.DoubleBuffered = true;
            this.Cursor = Cursors.Hand;
            this.Font = SystemFonts.MenuFont;
            this.Size = new Size(72, 60).DpiZoom();
        }

        private readonly Glyph glyph;

        private string text;
        public new string Text
        {
            get => text;
            set { text = value; this.Invalidate(); }
        }

        private bool isSelected;
        public bool IsSelected
        {
            get => isSelected;
            set { isSelected = value; this.Invalidate(); }
        }

        private bool isHovered;
        public bool IsHovered
        {
            get => isHovered;
            set { isHovered = value; this.Invalidate(); }
        }

        public bool CanBeSelected { get; set; } = true;

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            if(IsSelected || IsHovered)
                g.FillRoundedRect(IsSelected ? Theme.AccentBack : Theme.BarHover, new RectangleF(0, 0, Width - 1, Height - 1), 6F.DpiZoom());
            g.DrawImageUnscaled(glyph.GetImage(GlyphSize, GlyphSize, IsSelected ? Theme.Accent : Theme.SubText), (Width - GlyphSize) / 2, 7.DpiZoom());
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 35.DpiZoom(), Width, 22.DpiZoom()), IsSelected ? Theme.Accent : Theme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}
