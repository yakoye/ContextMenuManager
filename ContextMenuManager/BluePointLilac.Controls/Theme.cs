using System.Drawing;
using System.Drawing.Drawing2D;

namespace BluePointLilac.Controls
{
    /// <summary>界面用到的颜色和圆角，集中在这里改</summary>
    public static class Theme
    {
        /// <summary>主题色：选中、打开、鼠标经过</summary>
        public static readonly Color Accent = Color.FromArgb(0, 103, 192);
        /// <summary>选中项的底色</summary>
        public static readonly Color AccentBack = Color.FromArgb(222, 236, 249);
        /// <summary>从搜索结果跳过来时闪一下的底色</summary>
        public static readonly Color Highlight = Color.FromArgb(200, 226, 248);
        /// <summary>删除等操作鼠标经过时的颜色</summary>
        public static readonly Color Danger = Color.FromArgb(196, 43, 28);
        /// <summary>工具栏、侧边栏、状态栏的底色</summary>
        public static readonly Color Bar = Color.FromArgb(243, 243, 243);
        /// <summary>工具栏、侧边栏上鼠标经过的底色</summary>
        public static readonly Color BarHover = Color.FromArgb(230, 230, 230);
        /// <summary>内容区的底色</summary>
        public static readonly Color Content = Color.FromArgb(253, 253, 253);
        /// <summary>内容区鼠标经过的底色</summary>
        public static readonly Color ContentHover = Color.FromArgb(243, 247, 252);
        public static readonly Color Border = Color.FromArgb(229, 229, 229);
        /// <summary>开关、搜索框的边框</summary>
        public static readonly Color ControlBorder = Color.FromArgb(138, 138, 138);
        public static readonly Color Text = Color.FromArgb(36, 36, 36);
        /// <summary>次要文字（路径等）和图标</summary>
        public static readonly Color SubText = Color.FromArgb(100, 100, 100);

        public static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            float d = System.Math.Min(radius * 2, System.Math.Min(r.Width, r.Height));
            GraphicsPath path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRoundedRect(this Graphics g, Color color, RectangleF r, float radius)
        {
            SmoothingMode mode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using(GraphicsPath path = RoundedRect(r, radius))
            using(Brush brush = new SolidBrush(color)) g.FillPath(brush, path);
            g.SmoothingMode = mode;
        }
    }
}
