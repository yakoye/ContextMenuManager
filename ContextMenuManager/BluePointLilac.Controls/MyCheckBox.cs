using BluePointLilac.Methods;
using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace BluePointLilac.Controls
{
    [DefaultProperty("Checked")]
    public class MyCheckBox : PictureBox
    {
        public MyCheckBox()
        {
            this.Image = TurnOff;
            this.Cursor = Cursors.Hand;
            this.SizeMode = PictureBoxSizeMode.AutoSize;
        }

        private bool? _Checked = null;
        public bool Checked
        {
            get => _Checked == true;
            set
            {
                if(_Checked == value) return;
                this.Image = SwitchImage(value);
                if(_Checked == null)
                {
                    _Checked = value;
                    return;
                }
                if(PreCheckChanging != null && !PreCheckChanging.Invoke())
                {
                    this.Image = SwitchImage(!value);
                    return;
                }
                else CheckChanging?.Invoke();
                if(PreCheckChanged != null && !PreCheckChanged.Invoke())
                {
                    this.Image = SwitchImage(!value);
                    return;
                }
                else
                {
                    _Checked = value;
                    CheckChanged?.Invoke();
                }
            }
        }

        /// <summary>只更新显示的状态，不触发事件（状态已经在别处改过了）</summary>
        public void SetCheckedSilently(bool value)
        {
            _Checked = value;
            this.Image = SwitchImage(value);
        }

        public Func<bool> PreCheckChanging;
        public Func<bool> PreCheckChanged;
        public Action CheckChanging;
        public Action CheckChanged;

        public Image TurnOnImage { get; set; } = TurnOn;
        public Image TurnOffImage { get; set; } = TurnOff;

        private Image SwitchImage(bool value)
        {
            return value ? TurnOnImage : TurnOffImage;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(e.Button == MouseButtons.Left) this.Checked = !this.Checked;
        }

        private static readonly Image TurnOn = DrawImage(true);
        private static readonly Image TurnOff = DrawImage(false);

        private static Image DrawImage(bool value)
        {
            int w = 44.DpiZoom(), h = 22.DpiZoom();
            float line = 1.2F.DpiZoom(), knob = (value ? 14F : 12F).DpiZoom(), space = (h - knob) / 2;
            Bitmap bitmap = new Bitmap(w, h);
            using(Graphics g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                RectangleF rect = new RectangleF(line / 2, line / 2, w - line, h - line);
                using(GraphicsPath path = Theme.RoundedRect(rect, h / 2F))
                using(Brush back = new SolidBrush(value ? Theme.Accent : Color.White))
                using(Pen border = new Pen(value ? Theme.Accent : Theme.ControlBorder, line))
                using(Brush front = new SolidBrush(value ? Color.White : Theme.SubText))
                {
                    g.FillPath(back, path);
                    g.DrawPath(border, path);
                    g.FillEllipse(front, value ? w - space - knob : space, space, knob, knob);
                }
            }
            return bitmap;
        }
    }
}
