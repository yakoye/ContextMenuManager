using BluePointLilac.Methods;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace BluePointLilac.Controls
{
    /// <summary>
    /// 线条图标：在 24×24 的格子里用几条命令描述，按需要的大小和颜色画出来，任何缩放比例下都清晰。
    /// 命令（用空格分隔）：M x y 移动，L x y 直线，H x / V y 水平/垂直线，C 三次贝塞尔曲线，Z 闭合，
    /// O cx cy r 圆，D cx cy r 实心圆点，A cx cy r 起始角 扫过角 圆弧（顺时针为正），R x y w h r 圆角矩形
    /// </summary>
    public sealed class Glyph
    {
        private const float GridSize = 24F;
        private const float StrokeWidth = 1.75F;

        private readonly string data;
        private readonly Dictionary<string, Image> images = new Dictionary<string, Image>();

        public Glyph(string data) { this.data = data; }

        /// <summary>画成 boxSize 见方的图片，图标本身占 glyphSize，居中；同样的图片只画一次</summary>
        /// <param name="back">圆角底色，不需要时为 Color.Empty</param>
        public Image GetImage(int glyphSize, int boxSize, Color color, Color back = default(Color))
        {
            string key = $"{glyphSize},{boxSize},{color.ToArgb()},{back.ToArgb()}";
            lock(images)
            {
                if(images.TryGetValue(key, out Image image)) return image;
                Bitmap bitmap = new Bitmap(boxSize, boxSize);
                using(Graphics g = Graphics.FromImage(bitmap))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    if(back.A > 0) g.FillRoundedRect(back, new RectangleF(0, 0, boxSize, boxSize), boxSize / 6F);
                    float offset = (boxSize - glyphSize) / 2;
                    g.TranslateTransform(offset, offset);
                    g.ScaleTransform(glyphSize / GridSize, glyphSize / GridSize);
                    Draw(g, color);
                }
                images.Add(key, bitmap);
                return bitmap;
            }
        }

        private void Draw(Graphics g, Color color)
        {
            string[] parts = data.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            int i = 0;
            float Next() => float.Parse(parts[i++], CultureInfo.InvariantCulture);
            using(GraphicsPath path = new GraphicsPath())
            using(Brush brush = new SolidBrush(color))
            using(Pen pen = new Pen(color, StrokeWidth) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                PointF current = PointF.Empty;
                void LineTo(float x, float y)
                {
                    path.AddLine(current, new PointF(x, y));
                    current = new PointF(x, y);
                }
                while(i < parts.Length)
                {
                    switch(parts[i++])
                    {
                        case "M": path.StartFigure(); current = new PointF(Next(), Next()); break;
                        case "L": LineTo(Next(), Next()); break;
                        case "H": LineTo(Next(), current.Y); break;
                        case "V": LineTo(current.X, Next()); break;
                        case "C":
                            PointF p1 = new PointF(Next(), Next()), p2 = new PointF(Next(), Next()), p3 = new PointF(Next(), Next());
                            path.AddBezier(current, p1, p2, p3);
                            current = p3;
                            break;
                        case "Z": path.CloseFigure(); break;
                        case "A":
                            {
                                float cx = Next(), cy = Next(), r = Next();
                                path.StartFigure();
                                path.AddArc(cx - r, cy - r, r * 2, r * 2, Next(), Next());
                                break;
                            }
                        case "O":
                            {
                                float cx = Next(), cy = Next(), r = Next();
                                path.StartFigure();
                                path.AddEllipse(cx - r, cy - r, r * 2, r * 2);
                                break;
                            }
                        case "D":
                            {
                                float cx = Next(), cy = Next(), r = Next();
                                g.FillEllipse(brush, cx - r, cy - r, r * 2, r * 2);
                                break;
                            }
                        case "R":
                            {
                                RectangleF rect = new RectangleF(Next(), Next(), Next(), Next());
                                using(GraphicsPath rounded = Theme.RoundedRect(rect, Next())) path.AddPath(rounded, false);
                                break;
                            }
                    }
                }
                g.DrawPath(pen, path);
            }
        }
    }
}
