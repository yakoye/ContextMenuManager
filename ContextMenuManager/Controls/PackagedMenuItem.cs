using BluePointLilac.Controls;
using BluePointLilac.Methods;
using ContextMenuManager.Controls.Interfaces;
using ContextMenuManager.Methods;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ContextMenuManager.Controls
{
    /// <summary>
    /// 打包应用的 Win11 新式右键菜单项（如“上传到百度网盘”），开关方式是把 CLSID 加入/移出 Shell Extensions\Blocked。
    /// 同一个应用在同一页的多个菜单（如 OneDrive 有 6 个 CLSID）合成一项，一起开关。
    /// </summary>
    sealed class PackagedMenuItem : MyListItem, IChkVisibleItem, IBtnShowMenuItem,
        ITsiWebSearchItem, ITsiFilePathItem, ITsiRegPathItem
    {
        public PackagedMenuItem(IList<PackagedMenu> menus)
        {
            this.Menus = menus;
            this.Guids = menus.Select(m => m.Clsid).Distinct().ToArray();
            InitializeComponents();
            this.Text = $"{Menu.DisplayName}\n{AppString.Other.PackagedMenu}";
            this.Image = GetImage(Menu) ?? AppImage.SystemFile;
        }

        public IList<PackagedMenu> Menus { get; }
        public Guid[] Guids { get; }
        public PackagedMenu Menu => Menus[0];
        private static readonly Dictionary<string, Image> ImageCache = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);

        public bool ItemVisible
        {
            get
            {
                foreach(string path in GuidBlockedList.BlockedPaths)
                {
                    using(RegistryKey key = RegistryEx.GetRegistryKey(path))
                    {
                        if(key == null) continue;
                        if(Guids.Any(guid => key.GetValue(guid.ToString("B")) != null)) return false;
                    }
                }
                return true;
            }
            set
            {
                foreach(string path in GuidBlockedList.BlockedPaths)
                {
                    foreach(Guid guid in Guids)
                    {
                        if(value) RegistryEx.DeleteValue(path, guid.ToString("B"));
                        else Registry.SetValue(path, guid.ToString("B"), "");
                    }
                }
                ExplorerRestarter.Show();
            }
        }

        public string SearchText => Menu.DisplayName;
        public string ItemFilePath => Menu.DllPath != null && File.Exists(Menu.DllPath) ? Menu.DllPath : null;
        public string RegPath => $@"HKEY_CLASSES_ROOT\PackagedCom\Package\{Menu.PackageFullName}\Class\{Guids[0]:B}";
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
            ToolTipBox.SetToolTip(ChkVisible, Menu.PackageFullName + "\n" + string.Join("\n", Guids.Select(g => g.ToString("B")).ToArray()));
        }

        /// <summary>解析打包应用图标（走 MRT 资源查找，较慢），按包缓存，各页共用</summary>
        private static Image GetImage(PackagedMenu menu)
        {
            string cacheKey = menu.LogoIndirect ?? menu.DllPath ?? menu.PackageFullName;
            lock(ImageCache)
            {
                if(ImageCache.TryGetValue(cacheKey, out Image cached)) return cached;
            }
            Image image = LoadImage(menu);
            lock(ImageCache) ImageCache[cacheKey] = image;
            return image;
        }

        private static Image LoadImage(PackagedMenu menu)
        {
            try
            {
                if(menu.LogoIndirect != null)
                {
                    string path = ResourceString.GetDirectString(menu.LogoIndirect);
                    if(File.Exists(path))
                    {
                        using(Image image = Image.FromFile(path))
                            return image.ResizeImage(32.DpiZoom(), 32.DpiZoom());
                    }
                }
                if(menu.DllPath != null && File.Exists(menu.DllPath))
                {
                    using(Icon icon = Icon.ExtractAssociatedIcon(menu.DllPath))
                        return icon?.ToBitmap();
                }
            }
            catch { }
            return null;
        }
    }
}
