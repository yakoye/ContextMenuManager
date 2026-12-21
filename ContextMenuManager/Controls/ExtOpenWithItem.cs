using BluePointLilac.Controls;
using BluePointLilac.Methods;
using ContextMenuManager.Controls.Interfaces;
using ContextMenuManager.Methods;
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ContextMenuManager.Controls
{
    /// <summary>某个扩展名“打开方式”菜单里的一个程序；开关通过 NoOpenWith 隐藏/显示</summary>
    sealed class ExtOpenWithItem : MyListItem, IChkVisibleItem, IBtnShowMenuItem,
        ITsiWebSearchItem, ITsiFilePathItem, ITsiRegPathItem
    {
        public ExtOpenWithItem(OpenWithHandler handler)
        {
            this.Handler = handler;
            InitializeComponents();
            //同名的程序（比如装了两份 Typora）靠第二行的路径区分
            string location = handler.ExePath ?? AppString.Other.PackagedApp;
            this.Text = $"{handler.Name}\n{location}";
            this.Image = GetImage(handler) ?? AppImage.NotFound;
        }

        public OpenWithHandler Handler { get; }

        public bool ItemVisible
        {
            get => OpenWithHandlers.IsVisible(Handler.KeyPaths);
            set => OpenWithHandlers.SetVisible(Handler.KeyPaths, value);
        }

        public string SearchText => $"{AppString.SideBar.OpenWith} {Handler.Name}";
        public string ItemFilePath => Handler.ExePath;
        public string RegPath => Handler.KeyPaths.Count > 0 ? Handler.KeyPaths[0] : null;
        public string ValueName => null;

        public VisibleCheckBox ChkVisible { get; set; }
        public MenuButton BtnShowMenu { get; set; }
        public WebSearchMenuItem TsiSearch { get; set; }
        public FilePropertiesMenuItem TsiFileProperties { get; set; }
        public FileLocationMenuItem TsiFileLocation { get; set; }
        public RegLocationMenuItem TsiRegLocation { get; set; }

        private void InitializeComponents()
        {
            BtnShowMenu = new MenuButton(this);
            ChkVisible = new VisibleCheckBox(this);
            TsiSearch = new WebSearchMenuItem(this);
            TsiFileProperties = new FilePropertiesMenuItem(this);
            TsiFileLocation = new FileLocationMenuItem(this);
            TsiRegLocation = new RegLocationMenuItem(this);
            ContextMenuStrip.Items.AddRange(new ToolStripItem[] { TsiSearch, new ToolStripSeparator(),
                TsiFileProperties, TsiFileLocation, TsiRegLocation });
            //一个程序可能同时由多个注册表项（ProgID、Applications\xxx.exe）带进菜单，开关会一起改
            ToolTipBox.SetToolTip(ChkVisible, string.Join("\n", Handler.KeyPaths.ToArray()));
        }

        private static Image GetImage(OpenWithHandler handler)
        {
            try
            {
                string location = handler.IconLocation;
                if(!string.IsNullOrEmpty(location) && location.StartsWith("@"))
                {
                    //打包应用的图标是 @{包名?ms-resource://...png}，解析后是图片文件路径
                    string path = ResourceString.GetDirectString(location);
                    if(File.Exists(path))
                    {
                        using(Image image = Image.FromFile(path))
                            return image.ResizeImage(32.DpiZoom(), 32.DpiZoom());
                    }
                }
                else if(!string.IsNullOrEmpty(location))
                {
                    using(Icon icon = ResourceIcon.GetIcon(location))
                        if(icon != null) return icon.ToBitmap();
                }
                if(handler.ExePath != null && File.Exists(handler.ExePath))
                {
                    using(Icon icon = Icon.ExtractAssociatedIcon(handler.ExePath))
                        return icon?.ToBitmap();
                }
            }
            catch { }
            return null;
        }
    }
}
