using BluePointLilac.Methods;
using ContextMenuManager.Methods;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ContextMenuManager.Controls
{
    /// <summary>
    /// 捐赠页：收款码图片左半是支付宝、右半是微信。点某个码单独放大显示，再点一下回到两个码并排。
    /// </summary>
    sealed class DonateBox : Panel
    {
        public DonateBox()
        {
            this.SuspendLayout();
            this.AutoScroll = true;
            this.Dock = DockStyle.Fill;
            this.BackColor = Color.White;
            this.Font = SystemFonts.MenuFont;
            this.Font = new Font(this.Font.FontFamily, this.Font.Size + 1F);
            this.Controls.AddRange(new Control[] { lblInfo, picQR });
            this.VisibleChanged += (sender, e) => this.SetEnabled(this.Visible);
            picQR.Resize += (sender, e) => this.OnResize(null);
            picQR.MouseDown += SwitchQR;
            this.ResumeLayout();
        }

        readonly Label lblInfo = new Label
        {
            Text = AppString.Other.Donate,
            AutoSize = true
        };

        readonly PictureBox picQR = new PictureBox
        {
            SizeMode = PictureBoxSizeMode.AutoSize,
            Cursor = Cursors.Hand,
            Image = AllQR,
        };

        static readonly Image Source = Properties.Resources.Donate;
        /// <summary>两个码并排，按 DPI 缩放</summary>
        static readonly Image AllQR = Scale(Source, new Rectangle(Point.Empty, Source.Size), 1F);
        static readonly Image AlipayQR = Scale(Source, new Rectangle(0, 0, Source.Width / 2, Source.Height), 1.6F);
        static readonly Image WechatQR = Scale(Source, new Rectangle(Source.Width / 2, 0, Source.Width - Source.Width / 2, Source.Height), 1.6F);

        private static Image Scale(Image image, Rectangle srcRect, float zoom)
        {
            int width = ((int)(srcRect.Width * zoom)).DpiZoom();
            int height = ((int)(srcRect.Height * zoom)).DpiZoom();
            Bitmap bitmap = new Bitmap(width, height);
            using(Graphics g = Graphics.FromImage(bitmap))
            {
                //二维码放大用最近邻，边缘保持清晰，便于扫码
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.Clear(Color.White);
                g.DrawImage(image, new Rectangle(0, 0, width, height), srcRect, GraphicsUnit.Pixel);
            }
            return bitmap;
        }

        protected override void OnResize(EventArgs e)
        {
            int a = 60.DpiZoom();
            base.OnResize(e);
            picQR.Left = Math.Max(0, (this.Width - picQR.Width) / 2);
            lblInfo.Left = Math.Max(0, (this.Width - lblInfo.Width) / 2);
            lblInfo.Top = a;
            picQR.Top = lblInfo.Bottom + a;
        }

        private void SwitchQR(object sender, MouseEventArgs e)
        {
            if(picQR.Image == AllQR)
            {
                picQR.Image = e.X < AllQR.Width / 2 ? AlipayQR : WechatQR;
            }
            else
            {
                picQR.Image = AllQR;
            }
        }
    }
}
