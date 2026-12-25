using BluePointLilac.Controls;
using BluePointLilac.Methods;
using ContextMenuManager.Controls.Interfaces;
using ContextMenuManager.Methods;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ContextMenuManager.Controls
{
    sealed class OpenWithItem : MyListItem, IChkVisibleItem, IBtnShowMenuItem, ITsiTextItem,
        ITsiCommandItem, ITsiWebSearchItem, ITsiFilePathItem, ITsiRegPathItem, ITsiRegDeleteItem, ITsiRegExportItem
    {

        public OpenWithItem(string regPath)
        {
            InitializeComponents();
            this.RegPath = regPath;
        }

        private string regPath;
        public string RegPath
        {
            get => regPath;
            set
            {
                regPath = value;
                this.ItemFilePath = ObjectPath.ExtractFilePath(ItemCommand);
                this.UpdateText();
                this.Image = GetFileImage(ItemFilePath);
            }
        }
        /// <summary>装了几个同名的程序时，第二行显示路径来区分</summary>
        public bool ShowPath
        {
            get => showPath;
            set { showPath = value; this.UpdateText(); }
        }
        private bool showPath;

        public void UpdateText() => this.Text = showPath ? $"{ItemText}\n{ItemFilePath}" : ItemText;

        //改名时输入框里只要名称，不要路径
        string ITsiTextItem.Text { get => ItemText; set => this.Text = value; }

        public string ValueName => null;
        private string ShellPath => RegistryEx.GetParentPath(RegPath);
        private string AppPath => RegistryEx.GetParentPath(RegistryEx.GetParentPath(ShellPath));
        private bool NameEquals => RegistryEx.GetKeyName(AppPath).Equals(Path.GetFileName(ItemFilePath), StringComparison.OrdinalIgnoreCase);

        private static readonly Dictionary<string, Image> FileImages = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);

        /// <summary>程序文件的图标，取过的记下来（点刷新时清空）。会在后台线程调用</summary>
        public static Image GetFileImage(string filePath)
        {
            lock(FileImages)
            {
                if(FileImages.TryGetValue(filePath, out Image image)) return image;
            }
            Image newImage;
            using(Icon icon = Icon.ExtractAssociatedIcon(filePath)) newImage = icon.ToBitmap();
            lock(FileImages)
            {
                //两个线程同时取了同一个图标时，都用先放进去的那个
                if(!FileImages.ContainsKey(filePath)) FileImages.Add(filePath, newImage);
                return FileImages[filePath];
            }
        }

        public static void ClearFileImages()
        {
            lock(FileImages) FileImages.Clear();
        }

        public string ItemText
        {
            get
            {
                string name = null;
                if(NameEquals)
                {
                    name = Registry.GetValue(AppPath, "FriendlyAppName", null)?.ToString();
                    name = ResourceString.GetDirectString(name);
                }
                if(string.IsNullOrEmpty(name)) name = FileVersionInfo.GetVersionInfo(ItemFilePath).FileDescription;
                if(string.IsNullOrEmpty(name)) name = Path.GetFileName(ItemFilePath);
                return name;
            }
            set
            {
                //只改这一个程序，装在别处的同名程序不跟着变
                OpenWithHandlers.RenameApplication(AppPath, ItemFilePath, value);
                this.UpdateText();
            }
        }

        public string ItemCommand
        {
            get => Registry.GetValue(RegPath, "", null)?.ToString();
            set
            {
                if(ObjectPath.ExtractFilePath(value) != ItemFilePath)
                {
                    AppMessageBox.Show(AppString.Message.CannotChangePath);
                }
                else Registry.SetValue(RegPath, "", value);
            }
        }

        public bool ItemVisible
        {
            get => Registry.GetValue(AppPath, "NoOpenWith", null) == null;
            set
            {
                if(value) RegistryEx.DeleteValue(AppPath, "NoOpenWith");
                else Registry.SetValue(AppPath, "NoOpenWith", "");
            }
        }

        public string SearchText => $"{AppString.SideBar.OpenWith} {ItemText}";
        public string ItemFilePath { get; private set; }

        public VisibleCheckBox ChkVisible { get; set; }
        public MenuButton BtnShowMenu { get; set; }
        public ChangeTextMenuItem TsiChangeText { get; set; }
        public ChangeCommandMenuItem TsiChangeCommand { get; set; }
        public WebSearchMenuItem TsiSearch { get; set; }
        public FilePropertiesMenuItem TsiFileProperties { get; set; }
        public FileLocationMenuItem TsiFileLocation { get; set; }
        public RegLocationMenuItem TsiRegLocation { get; set; }
        public DeleteMeMenuItem TsiDeleteMe { get; set; }
        public RegExportMenuItem TsiRegExport { get; set; }

        /// <summary>装在别处的同名程序</summary>
        public List<OpenWithHandler> GetOtherPrograms() => OpenWithHandlers.GetOtherPrograms(AppPath, ItemFilePath);

        readonly ToolStripMenuItem TsiResetName = new ToolStripMenuItem(AppString.Menu.ResetOpenWithName);
        readonly ToolStripMenuItem TsiDetails = new ToolStripMenuItem(AppString.Menu.Details);

        private void InitializeComponents()
        {
            BtnShowMenu = new MenuButton(this);
            ChkVisible = new VisibleCheckBox(this);
            TsiChangeText = new ChangeTextMenuItem(this);
            TsiChangeCommand = new ChangeCommandMenuItem(this);
            TsiSearch = new WebSearchMenuItem(this);
            TsiFileProperties = new FilePropertiesMenuItem(this);
            TsiFileLocation = new FileLocationMenuItem(this);
            TsiRegLocation = new RegLocationMenuItem(this);
            TsiRegExport = new RegExportMenuItem(this);
            TsiDeleteMe = new DeleteMeMenuItem(this);

            ContextMenuStrip.Items.AddRange(new ToolStripItem[] { TsiChangeText, TsiResetName,
                new ToolStripSeparator(), TsiDetails, new ToolStripSeparator(), TsiDeleteMe });

            TsiDetails.DropDownItems.AddRange(new ToolStripItem[] { TsiSearch, new ToolStripSeparator(),
                TsiChangeCommand, TsiFileProperties, TsiFileLocation, TsiRegLocation, TsiRegExport });

            ContextMenuStrip.Opening += (sender, e) =>
            {
                TsiChangeText.Enabled = this.NameEquals;
                TsiResetName.Visible = this.NameEquals && OpenWithHandlers.IsApplicationRenamed(AppPath);
            };
            TsiResetName.Click += (sender, e) =>
            {
                OpenWithHandlers.ResetApplicationName(AppPath, ItemFilePath);
                this.UpdateText();
                (this.Parent as OpenWithList)?.RefreshNames();
            };
        }

        public void DeleteMe()
        {
            RegistryEx.DeleteKeyTree(this.RegPath);
            using(RegistryKey key = RegistryEx.GetRegistryKey(ShellPath))
            {
                if(key.GetSubKeyNames().Length == 0) RegistryEx.DeleteKeyTree(this.AppPath);
            }
        }
    }
}