using BluePointLilac.Controls;
using BluePointLilac.Methods;
using ContextMenuManager.Controls.Interfaces;
using ContextMenuManager.Methods;
using System;
using System.Drawing;
using System.IO;
using System.Linq;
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
            UpdateText();
            this.Image = GetImage(handler) ?? AppImage.NotFound;
        }

        /// <summary>同名的程序（比如装了两份 Typora）靠第二行的路径区分</summary>
        public void UpdateText()
        {
            string location = Handler.ExePath ?? AppString.Other.PackagedApp;
            if(!CanHide) location += $"  ({AppString.Other.OpenWithCannotHide})";
            this.Text = $"{Handler.Name}\n{location}";
        }

        public OpenWithHandler Handler { get; }

        /// <summary>找不到是哪个注册表项让它出现在菜单里，就没法隐藏</summary>
        private bool CanHide => Handler.KeyPaths.Count > 0;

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
        readonly ToolStripMenuItem TsiRename = new ToolStripMenuItem(AppString.Menu.RenameOpenWith);
        readonly ToolStripMenuItem TsiResetName = new ToolStripMenuItem(AppString.Menu.ResetOpenWithName);

        private void InitializeComponents()
        {
            BtnShowMenu = new MenuButton(this);
            ChkVisible = new VisibleCheckBox(this);
            TsiSearch = new WebSearchMenuItem(this);
            TsiFileProperties = new FilePropertiesMenuItem(this);
            TsiFileLocation = new FileLocationMenuItem(this);
            TsiRegLocation = new RegLocationMenuItem(this);
            ContextMenuStrip.Items.AddRange(new ToolStripItem[] { TsiRename, TsiResetName, new ToolStripSeparator(),
                TsiSearch, new ToolStripSeparator(), TsiFileProperties, TsiFileLocation, TsiRegLocation });
            ContextMenuStrip.Opening += (sender, e) =>
            {
                TsiRename.Enabled = OpenWithHandlers.CanRename(Handler);
                TsiResetName.Visible = OpenWithHandlers.IsRenamed(Handler);
            };
            TsiRename.Click += (sender, e) => Rename();
            TsiResetName.Click += (sender, e) =>
            {
                OpenWithHandlers.ResetName(Handler);
                (this.Parent as OpenWithList)?.RefreshExtensionNames();
            };
            //关不掉的项不给开关，免得显示成“关”却什么都没改
            ChkVisible.Visible = CanHide;
            //一个程序可能同时由多个注册表项（ProgID、Applications\xxx.exe）带进菜单，开关会一起改
            ToolTipBox.SetToolTip(ChkVisible, string.Join("\n", Handler.KeyPaths.ToArray()));
        }

        /// <summary>改的是右键“打开方式”菜单里显示的名称，不改程序本身</summary>
        private void Rename()
        {
            using(InputDialog dlg = new InputDialog { Text = Handler.Name, Title = AppString.Menu.RenameOpenWith })
            {
                if(dlg.ShowDialog() != DialogResult.OK) return;
                string name = dlg.Text.Trim();
                if(name.Length == 0)
                {
                    AppMessageBox.Show(AppString.Message.TextCannotBeEmpty);
                    return;
                }
                if(name == Handler.Name) return;
                OpenWithList list = this.Parent as OpenWithList;
                var others = list?.Controls.OfType<ExtOpenWithItem>().Select(item => item.Handler).ToList()
                    ?? new System.Collections.Generic.List<OpenWithHandler>();
                OpenWithHandlers.Rename(Handler, others, name);
                if(list != null) list.RefreshExtensionNames();
                else { Handler.Name = name; UpdateText(); }
            }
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
