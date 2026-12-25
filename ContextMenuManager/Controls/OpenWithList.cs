using BluePointLilac.Controls;
using BluePointLilac.Methods;
using ContextMenuManager.Methods;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ContextMenuManager.Controls
{
    sealed class OpenWithList : MyList
    {
        /// <summary>当前查看的扩展名（如 .md）；为 null 时显示通用的“所有程序”列表</summary>
        public static string CurrentExtension { get; set; }

        public void LoadItems()
        {
            if(CurrentExtension != null)
            {
                this.LoadExtensionItems();
                this.InsertItem(new ExtensionSelectItem(this), 0);
                return;
            }
            List<MyListItem> items = new List<MyListItem>();
            foreach(OpenWithItem item in GetCommandPaths().Select(path => new OpenWithItem(path)))
            {
                items.Add(item);
                //注册表里同一个程序文件名只登记一项，装在别处的同名程序也列出来
                List<OpenWithHandler> others = item.GetOtherPrograms();
                if(others.Count == 0) continue;
                item.ShowPath = true;
                items.AddRange(others.Select(handler => (MyListItem)new ExtOpenWithItem(handler)));
            }
            items.Sort(new TextComparer());
            this.AddItems(items);
            this.AddNewItem();
            VisibleRegRuleItem storeItem = new VisibleRegRuleItem(VisibleRegRuleItem.UseStoreOpenWith)
            {
                //Win8及以上版本系统才有在应用商店中查找应用
                Visible = WinOsVersion.Current >= WinOsVersion.Win8
            };
            this.InsertItem(storeItem, 1);
            this.InsertItem(new ExtensionSelectItem(this), 0);
        }

        public void ReloadItems()
        {
            this.ClearItems();
            this.LoadItems();
        }

        /// <summary>改名后按系统接口重新读一遍名称，就地更新各项文字（不重建列表，滚动位置不变）</summary>
        public void RefreshNames()
        {
            var handlers = CurrentExtension != null ? OpenWithHandlers.GetHandlers(CurrentExtension)
                : this.Controls.OfType<OpenWithItem>().Where(item => item.ShowPath).SelectMany(item => item.GetOtherPrograms()).ToList();
            foreach(ExtOpenWithItem item in this.Controls.OfType<ExtOpenWithItem>())
            {
                OpenWithHandler fresh = handlers.Find(h =>
                    string.Equals(h.ExePath, item.Handler.ExePath, StringComparison.OrdinalIgnoreCase)
                    && h.KeyPaths.SequenceEqual(item.Handler.KeyPaths, StringComparer.OrdinalIgnoreCase));
                if(fresh == null || fresh.Name == item.Handler.Name) continue;
                item.Handler.Name = fresh.Name;
                item.UpdateText();
            }
        }

        /// <summary>按扩展名列出“打开方式”菜单里的程序，和系统右键菜单里看到的一致</summary>
        private void LoadExtensionItems()
        {
            var handlers = OpenWithHandlers.GetHandlers(CurrentExtension)
                .OrderBy(h => h.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            foreach(OpenWithHandler handler in handlers)
            {
                this.AddItem(new ExtOpenWithItem(handler));
            }
        }

        /// <summary>在后台线程先把各程序的图标取好（第一次取要读程序文件，最慢），加载这一页时直接用</summary>
        public static void Prefetch()
        {
            OpenWithHandlers.Prefetch();
            foreach(string path in GetCommandPaths())
            {
                try { OpenWithItem.GetFileImage(ObjectPath.ExtractFilePath(Registry.GetValue(path, "", null)?.ToString())); }
                catch { }
            }
        }

        /// <summary>HKCR\Applications 下各程序的打开命令所在注册表路径</summary>
        private static List<string> GetCommandPaths()
        {
            List<string> paths = new List<string>();
            using(RegistryKey root = Registry.ClassesRoot)
            using(RegistryKey appKey = root.OpenSubKey("Applications"))
            {
                foreach(string appName in appKey.GetSubKeyNames())
                {
                    if(!appName.Contains('.')) continue;//需要为有扩展名的文件名
                    using(RegistryKey shellKey = appKey.OpenSubKey($@"{appName}\shell"))
                    {
                        if(shellKey == null) continue;

                        List<string> names = shellKey.GetSubKeyNames().ToList();
                        if(names.Contains("open", StringComparer.OrdinalIgnoreCase)) names.Insert(0, "open");

                        string keyName = names.Find(name =>
                        {
                            using(RegistryKey cmdKey = shellKey.OpenSubKey(name))
                                return cmdKey.GetValue("NeverDefault") == null;
                        });
                        if(keyName == null) continue;

                        using(RegistryKey commandKey = shellKey.OpenSubKey($@"{keyName}\command"))
                        {
                            string command = commandKey?.GetValue("")?.ToString();
                            if(ObjectPath.ExtractFilePath(command) != null)
                                paths.Add(commandKey.Name);
                        }
                    }
                }
            }
            return paths;
        }

        private void AddNewItem()
        {
            NewItem newItem = new NewItem();
            this.InsertItem(newItem, 0);
            newItem.AddNewItem += () =>
            {
                using(NewOpenWithDialog dlg = new NewOpenWithDialog())
                {
                    //第 0 项是扩展名选择，第 1 项是新建，第 2 项是应用商店
                    if(dlg.ShowDialog() != DialogResult.OK) return;
                    OpenWithItem item = new OpenWithItem(dlg.RegPath);
                    DisableRules.OnItemVisibleChanged(item);//以前删除过同一个程序、留着记录的话，去掉记录
                    this.InsertItem(item, 3);
                }
            };
        }

        /// <summary>列表顶部：选择要查看“打开方式”菜单的扩展名，或回到通用的所有程序列表</summary>
        sealed class ExtensionSelectItem : MyListItem
        {
            public ExtensionSelectItem(OpenWithList list)
            {
                this.list = list;
                this.AddCtr(btnSelect);
                this.AddCtr(btnReset);
                btnReset.Visible = CurrentExtension != null;
                ToolTipBox.SetToolTip(btnSelect, AppString.Dialog.SelectExtension);
                ToolTipBox.SetToolTip(btnReset, AppString.Other.OpenWithAllPrograms);
                if(CurrentExtension == null)
                {
                    this.Text = AppString.Other.OpenWithSelectExtension;
                    this.Image = AppImage.SelectItem;
                }
                else
                {
                    this.Text = AppString.Other.OpenWithCurrentExtension.Replace("%s", CurrentExtension);
                    using(Icon icon = ResourceIcon.GetExtensionIcon(CurrentExtension))
                        this.Image = icon?.ToBitmap() ?? AppImage.SelectItem;
                }
                btnSelect.MouseDown += (sender, e) => SelectExtension();
                this.MouseDoubleClick += (sender, e) => SelectExtension();
                btnReset.MouseDown += (sender, e) =>
                {
                    CurrentExtension = null;
                    list.ReloadItems();
                };
            }

            readonly OpenWithList list;
            readonly PictureButton btnSelect = new PictureButton(AppImage.Filter);
            readonly PictureButton btnReset = new PictureButton(AppImage.ClearFilter);

            private void SelectExtension()
            {
                using(FileExtensionDialog dlg = new FileExtensionDialog())
                {
                    dlg.Selected = CurrentExtension?.Substring(1);
                    if(dlg.ShowDialog() != DialogResult.OK) return;
                    if(string.IsNullOrEmpty(dlg.Extension) || dlg.Extension == ".") return;
                    CurrentExtension = dlg.Extension;
                }
                list.ReloadItems();
            }
        }
    }
}
