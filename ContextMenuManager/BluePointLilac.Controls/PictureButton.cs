using BluePointLilac.Methods;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace BluePointLilac.Controls
{
    /// <summary>图标按钮：平时灰色，鼠标经过时变成主题色并显示圆角底色</summary>
    public class PictureButton : PictureBox
    {
        private static readonly int BoxSize = 32.DpiZoom();
        private static readonly int GlyphSize = 20.DpiZoom();

        public PictureButton(Glyph glyph)
        {
            this.SizeMode = PictureBoxSizeMode.AutoSize;
            this.Cursor = Cursors.Hand;
            this.Glyph = glyph;
        }

        private bool isHovered;

        private Glyph glyph;
        public Glyph Glyph
        {
            get => glyph;
            set { glyph = value; UpdateImage(); }
        }

        private Color hoverColor = Theme.Accent;
        /// <summary>鼠标经过时的颜色</summary>
        public Color HoverColor
        {
            get => hoverColor;
            set { hoverColor = value; UpdateImage(); }
        }

        private void UpdateImage()
        {
            this.Image = isHovered ? glyph.GetImage(GlyphSize, BoxSize, HoverColor, Color.FromArgb(28, HoverColor))
                : glyph.GetImage(GlyphSize, BoxSize, Theme.SubText);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            isHovered = true;
            UpdateImage();
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            isHovered = false;
            UpdateImage();
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if(e.Button == MouseButtons.Left) base.OnMouseDown(e);
        }
    }
}
