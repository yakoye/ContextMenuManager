using BluePointLilac.Methods;
using ContextMenuManager.Controls;
using ContextMenuManager.Controls.Interfaces;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;

namespace ContextMenuManager.Methods
{
    /// <summary>
    /// 记住用户关掉的右键菜单项，程序启动时检查一遍：被软件（百度网盘、夸克、WPS 等更新时）重新打开的，自动再关掉。
    /// 规则存在配置目录的 DisabledRules.xml。用户在界面上把某项重新打开，对应规则就删掉。
    /// </summary>
    static class DisableRules
    {
        public enum Kinds
        {
            /// <summary>shell 动词：LegacyDisable 等值（与 ShellItem 关闭方式相同）</summary>
            ShellVerb,
            /// <summary>ShellEx 处理程序、新建菜单：键从 ContextMenuHandlers 挪到 -ContextMenuHandlers（ShellNew 挪到 -ShellNew）</summary>
            MoveKey,
            /// <summary>给注册表项加一个值，如“打开方式”的 NoOpenWith</summary>
            RegValue,
            /// <summary>CLSID 加入 Shell Extensions\Blocked（Win11 新式菜单、UWP 菜单）</summary>
            BlockedGuid
        }

        public sealed class Rule
        {
            public Kinds Kind { get; set; }
            /// <summary>ShellVerb、RegValue：注册表项；MoveKey：启用时的完整路径</summary>
            public string Path { get; set; }
            /// <summary>MoveKey：关闭后挪到的完整路径</summary>
            public string DisabledPath { get; set; }
            /// <summary>RegValue：值名称</summary>
            public string ValueName { get; set; }
            /// <summary>MoveKey（ShellEx）、BlockedGuid：CLSID。软件更新后换了键名时靠它认出来</summary>
            public Guid Guid { get; set; }
            /// <summary>界面上显示的名称，提示时用</summary>
            public string Text { get; set; }

            public string Id => $"{Kind}|{Path}|{ValueName}|{(Kind == Kinds.BlockedGuid ? Guid.ToString("B") : "")}".ToLowerInvariant();
        }

        private static string RulesPath => $@"{AppConfig.ConfigDir}\DisabledRules.xml";
        private static List<Rule> rules;

        /// <summary>启动时重新关闭的项（名称），主窗口显示后提示用户</summary>
        public static List<string> LastReapplied { get; } = new List<string>();
        /// <summary>重新关闭的项里有需要重启资源管理器才生效的</summary>
        public static bool NeedRestartExplorer { get; private set; }

        private static List<Rule> Rules
        {
            get
            {
                if(rules == null) rules = Load();
                return rules;
            }
        }

        /// <summary>
        /// 启动时调用：第一次运行（还没有规则文件）先把当前已关闭的项记成规则，再逐条检查、把被重新打开的关掉
        /// </summary>
        public static void ApplyOnStartup()
        {
            try
            {
                if(!File.Exists(RulesPath))
                {
                    rules = ImportCurrentlyDisabled();
                    Save();
                }
                LastReapplied.Clear();
                foreach(Rule rule in Rules)
                {
                    try
                    {
                        if(Reapply(rule)) LastReapplied.Add(string.IsNullOrEmpty(rule.Text) ? rule.Path : rule.Text);
                    }
                    catch { }
                }
            }
            catch { }
        }

        /// <summary>用户在界面上切换开关之后调用：关了就记下，开了就删掉</summary>
        public static void OnItemVisibleChanged(IChkVisibleItem item)
        {
            try
            {
                List<Rule> itemRules = CreateRules(item);
                if(itemRules.Count == 0) return;
                bool visible = item.ItemVisible;
                foreach(Rule rule in itemRules)
                {
                    Rules.RemoveAll(r => r.Id == rule.Id);
                    if(!visible) Rules.Add(rule);
                }
                Save();
            }
            catch { }
        }

        /// <summary>用户在“GUID 锁定”页删除了某个 CLSID，删掉对应规则</summary>
        public static void ForgetBlockedGuid(Guid guid)
        {
            try
            {
                if(Rules.RemoveAll(r => r.Kind == Kinds.BlockedGuid && r.Guid == guid) > 0) Save();
            }
            catch { }
        }

        #region 界面项 -> 规则

        private static List<Rule> CreateRules(IChkVisibleItem item)
        {
            List<Rule> list = new List<Rule>();
            string text = GetFirstLine(item);
            switch(item)
            {
                //子菜单项（ShellItem 的子类）不记
                case ShellItem shellItem when shellItem.GetType() == typeof(ShellItem):
                    list.Add(new Rule { Kind = Kinds.ShellVerb, Path = shellItem.RegPath, Text = text });
                    break;
                case ShellExItem exItem:
                    {
                        string[] parts = exItem.IsDragDropItem ? ShellExItem.DdhParts : ShellExItem.CmhParts;
                        string shellExPath = RegistryEx.GetParentPath(RegistryEx.GetParentPath(exItem.RegPath));
                        string keyName = RegistryEx.GetKeyName(exItem.RegPath);
                        list.Add(new Rule
                        {
                            Kind = Kinds.MoveKey,
                            Path = $@"{shellExPath}\{parts[0]}\{keyName}",
                            DisabledPath = $@"{shellExPath}\{parts[1]}\{keyName}",
                            Guid = exItem.Guid,
                            Text = text
                        });
                        break;
                    }
                case ShellNewItem snItem:
                    {
                        string parent = RegistryEx.GetParentPath(snItem.RegPath);
                        list.Add(new Rule
                        {
                            Kind = Kinds.MoveKey,
                            Path = $@"{parent}\{ShellNewItem.SnParts[0]}",
                            DisabledPath = $@"{parent}\{ShellNewItem.SnParts[1]}",
                            Text = text
                        });
                        break;
                    }
                case OpenWithItem owItem:
                    {
                        //RegPath 是 ...\Applications\xxx.exe\shell\open\command
                        string appPath = RegistryEx.GetParentPath(RegistryEx.GetParentPath(RegistryEx.GetParentPath(owItem.RegPath)));
                        list.Add(new Rule { Kind = Kinds.RegValue, Path = appPath, ValueName = OpenWithHandlers.NoOpenWith, Text = text });
                        break;
                    }
                case ExtOpenWithItem extItem:
                    foreach(string keyPath in extItem.Handler.KeyPaths)
                        list.Add(new Rule { Kind = Kinds.RegValue, Path = keyPath, ValueName = OpenWithHandlers.NoOpenWith, Text = extItem.Handler.Name });
                    break;
                case UwpModeItem uwpItem:
                    list.Add(new Rule { Kind = Kinds.BlockedGuid, Guid = uwpItem.Guid, Text = text });
                    break;
                case PackagedMenuItem pmItem:
                    foreach(Guid guid in pmItem.Guids)
                        list.Add(new Rule { Kind = Kinds.BlockedGuid, Guid = guid, Text = pmItem.Menu.DisplayName });
                    break;
            }
            return list;
        }

        /// <summary>取列表项第一行文字（第二行通常是路径）</summary>
        private static string GetFirstLine(IChkVisibleItem item)
        {
            string text = (item as BluePointLilac.Controls.MyListItem)?.Text ?? "";
            int index = text.IndexOf('\n');
            return index >= 0 ? text.Substring(0, index) : text;
        }

        #endregion

        #region 重新关闭

        /// <summary>检查一条规则，项被重新打开了就关掉，返回是否做了改动</summary>
        private static bool Reapply(Rule rule)
        {
            switch(rule.Kind)
            {
                case Kinds.ShellVerb:
                    return ReapplyShellVerb(rule.Path);
                case Kinds.MoveKey:
                    return ReapplyMoveKey(rule);
                case Kinds.RegValue:
                    {
                        using(RegistryKey key = RegistryEx.GetRegistryKey(rule.Path))
                        {
                            if(key == null || key.GetValue(rule.ValueName) != null) return false;
                        }
                        Registry.SetValue(rule.Path, rule.ValueName, "");
                        return true;
                    }
                case Kinds.BlockedGuid:
                    {
                        bool changed = false;
                        string name = rule.Guid.ToString("B");
                        foreach(string path in GuidBlockedList.BlockedPaths)
                        {
                            if(Registry.GetValue(path, name, null) != null) continue;
                            Registry.SetValue(path, name, "");
                            changed = true;
                        }
                        if(changed) NeedRestartExplorer = true;
                        return changed;
                    }
            }
            return false;
        }

        /// <summary>与 ShellItem.ItemVisible 的关闭方式相同，但不创建界面控件（启动时窗口还没建）</summary>
        private static bool ReapplyShellVerb(string path)
        {
            using(RegistryKey key = RegistryEx.GetRegistryKey(path))
            {
                if(key == null) return false;
                bool newOs = WinOsVersion.Current >= WinOsVersion.Win10_1703;
                if(newOs && Convert.ToInt32(key.GetValue("HideBasedOnVelocityId", 0)) == 0x639bc8) return false;
                if(key.GetValue("LegacyDisable") != null || key.GetValue("ProgrammaticAccessOnly") != null) return false;
                if(WinOsVersion.Current > WinOsVersion.Vista && Convert.ToInt32(key.GetValue("CommandFlags", 0)) % 16 >= 8) return false;
                //用户选了“隐藏时显示为灰色”：只加 HideBasedOnVelocityId
                if(newOs && key.GetValue("ShowAsDisabledIfHidden") != null)
                {
                    Registry.SetValue(path, "HideBasedOnVelocityId", 0x639bc8);
                    return true;
                }
            }
            if(WinOsVersion.Current >= WinOsVersion.Win10_1703) Registry.SetValue(path, "HideBasedOnVelocityId", 0x639bc8);
            //文件夹“在新窗口中打开”加 LegacyDisable 会让 Win+E 出错，ShellItem 也是这么跳过的
            if(!path.StartsWith(ShellItem.OpenInNewWindowPath, StringComparison.OrdinalIgnoreCase))
                Registry.SetValue(path, "LegacyDisable", "");
            Registry.SetValue(path, "ProgrammaticAccessOnly", "");
            return true;
        }

        /// <summary>
        /// ShellEx / ShellNew：启用位置又出现了同名键（或同 CLSID 的键，软件换了键名）就挪回关闭位置。
        /// 关闭位置已有旧备份时先删掉旧备份，用软件新写的这份。
        /// </summary>
        private static bool ReapplyMoveKey(Rule rule)
        {
            string enabledParent = RegistryEx.GetParentPath(rule.Path);
            string disabledParent = RegistryEx.GetParentPath(rule.DisabledPath);
            string keyName = RegistryEx.GetKeyName(rule.Path);
            List<string> names = new List<string>();
            using(RegistryKey parentKey = RegistryEx.GetRegistryKey(enabledParent))
            {
                if(parentKey == null) return false;
                foreach(string name in parentKey.GetSubKeyNames())
                {
                    if(name.Equals(keyName, StringComparison.OrdinalIgnoreCase)) { names.Add(name); continue; }
                    if(rule.Guid == Guid.Empty) continue;
                    using(RegistryKey key = parentKey.OpenSubKey(name))
                    {
                        if(key == null) continue;
                        if(!GuidEx.TryParse(key.GetValue("")?.ToString(), out Guid guid)) GuidEx.TryParse(name, out guid);
                        if(guid == rule.Guid) names.Add(name);
                    }
                }
            }
            if(names.Count == 0) return false;
            bool changed = false;
            foreach(string name in names)
            {
                string src = $@"{enabledParent}\{name}";
                bool sameName = name.Equals(keyName, StringComparison.OrdinalIgnoreCase);
                //ShellEx 是父项改名（ContextMenuHandlers -> -ContextMenuHandlers），ShellNew 是键本身改名（ShellNew -> -ShellNew）
                string dst = sameName ? rule.DisabledPath : $@"{disabledParent}\{name}";
                RegistryEx.DeleteKeyTree(dst);
                //软件换了键名重新加回来：旧名字的备份已经过时，删掉，免得界面上出现两个一样的关闭项
                if(!sameName) RegistryEx.DeleteKeyTree(rule.DisabledPath);
                RegistryEx.MoveTo(src, dst);
                changed = true;
            }
            return changed;
        }

        #endregion

        #region 第一次运行：把当前已关闭的项记成规则

        private static readonly string[] ScenePaths =
        {
            ShellList.MENUPATH_FILE, ShellList.MENUPATH_FOLDER, ShellList.MENUPATH_DIRECTORY, ShellList.MENUPATH_BACKGROUND,
            ShellList.MENUPATH_DESKTOP, ShellList.MENUPATH_DRIVE, ShellList.MENUPATH_ALLOBJECTS, ShellList.MENUPATH_COMPUTER,
            ShellList.MENUPATH_RECYCLEBIN, ShellList.MENUPATH_LIBRARY, ShellList.MENUPATH_LIBRARY_BACKGROUND,
            ShellList.MENUPATH_LIBRARY_USER, @"HKEY_CLASSES_ROOT\lnkfile", @"HKEY_CLASSES_ROOT\exefile"
        };

        private static List<Rule> ImportCurrentlyDisabled()
        {
            List<Rule> list = new List<Rule>();
            List<string> scenes = ScenePaths.ToList();
            using(RegistryKey sfaKey = RegistryEx.GetRegistryKey(ShellList.SYSFILEASSPATH))
            {
                if(sfaKey != null) scenes.AddRange(sfaKey.GetSubKeyNames().Select(name => $@"{ShellList.SYSFILEASSPATH}\{name}"));
            }
            foreach(string scene in scenes)
            {
                //shellex：-ContextMenuHandlers / -DragDropHandlers 里的都是关掉的
                foreach(string[] parts in new[] { ShellExItem.CmhParts, ShellExItem.DdhParts })
                {
                    using(RegistryKey key = RegistryEx.GetRegistryKey($@"{scene}\ShellEx\{parts[1]}"))
                    {
                        if(key == null) continue;
                        foreach(string name in key.GetSubKeyNames())
                        {
                            Guid guid = Guid.Empty;
                            using(RegistryKey hKey = key.OpenSubKey(name))
                            {
                                if(hKey != null && !GuidEx.TryParse(hKey.GetValue("")?.ToString(), out guid)) GuidEx.TryParse(name, out guid);
                            }
                            string text = guid != Guid.Empty ? GuidInfo.GetText(guid) : null;
                            list.Add(new Rule
                            {
                                Kind = Kinds.MoveKey,
                                Path = $@"{scene}\ShellEx\{parts[0]}\{name}",
                                DisabledPath = $@"{scene}\ShellEx\{parts[1]}\{name}",
                                Guid = guid,
                                Text = string.IsNullOrEmpty(text) ? name : text
                            });
                        }
                    }
                }
                //shell：带 LegacyDisable / ProgrammaticAccessOnly / HideBasedOnVelocityId 的
                using(RegistryKey shellKey = RegistryEx.GetRegistryKey($@"{scene}\shell"))
                {
                    if(shellKey == null) continue;
                    foreach(string name in shellKey.GetSubKeyNames())
                    {
                        using(RegistryKey verbKey = shellKey.OpenSubKey(name))
                        {
                            if(verbKey == null) continue;
                            bool disabled = verbKey.GetValue("LegacyDisable") != null || verbKey.GetValue("ProgrammaticAccessOnly") != null
                                || Convert.ToInt32(verbKey.GetValue("HideBasedOnVelocityId", 0)) == 0x639bc8;
                            if(!disabled) continue;
                            //Windows 自带的项（explore、find、cmd 等）默认就带这些值，不是用户关的，不记
                            if(!IsThirdPartyCommand(verbKey.OpenSubKey("command")?.GetValue("")?.ToString())) continue;
                            string text = verbKey.GetValue("MUIVerb")?.ToString() ?? verbKey.GetValue("")?.ToString();
                            if(!string.IsNullOrEmpty(text) && text.StartsWith("@")) text = ResourceString.GetDirectString(text);
                            list.Add(new Rule { Kind = Kinds.ShellVerb, Path = $@"{shellKey.Name}\{name}", Text = string.IsNullOrEmpty(text) ? name : text });
                        }
                    }
                }
            }
            //打开方式：Applications\xxx.exe 上的 NoOpenWith
            using(RegistryKey appsKey = RegistryEx.GetRegistryKey($@"{RegistryEx.CLASSES_ROOT}\Applications"))
            {
                if(appsKey != null)
                {
                    foreach(string name in appsKey.GetSubKeyNames())
                    {
                        using(RegistryKey appKey = appsKey.OpenSubKey(name))
                        {
                            if(appKey?.GetValue(OpenWithHandlers.NoOpenWith) == null) continue;
                            //没有 shell 的项本来就不在“打开方式”里，NoOpenWith 可能是软件自己加的，不记
                            if(appKey.OpenSubKey("shell") == null) continue;
                            //iexplore.exe、notepad.exe 等是 Windows 自带的 NoOpenWith，不记
                            if(!IsThirdPartyCommand(appKey.OpenSubKey(@"shell\open\command")?.GetValue("")?.ToString())) continue;
                            list.Add(new Rule { Kind = Kinds.RegValue, Path = appKey.Name, ValueName = OpenWithHandlers.NoOpenWith, Text = name });
                        }
                    }
                }
            }
            //Shell Extensions\Blocked 里已有的 CLSID
            foreach(string path in GuidBlockedList.BlockedPaths)
            {
                using(RegistryKey key = RegistryEx.GetRegistryKey(path))
                {
                    if(key == null) continue;
                    foreach(string name in key.GetValueNames())
                    {
                        if(!GuidEx.TryParse(name, out Guid guid)) continue;
                        if(list.Any(r => r.Kind == Kinds.BlockedGuid && r.Guid == guid)) continue;
                        string text = GuidInfo.GetText(guid);
                        list.Add(new Rule { Kind = Kinds.BlockedGuid, Guid = guid, Text = string.IsNullOrEmpty(text) ? guid.ToString("B") : text });
                    }
                }
            }
            return list;
        }

        /// <summary>命令指向的程序不在 Windows 目录（及 Program Files 下的 Windows 组件目录）里</summary>
        private static bool IsThirdPartyCommand(string command)
        {
            if(string.IsNullOrWhiteSpace(command)) return false;
            string path;
            try { path = ObjectPath.ExtractFilePath(Environment.ExpandEnvironmentVariables(command))?.Trim(); }
            catch { return false; }
            if(string.IsNullOrEmpty(path)) return false;
            if(!System.IO.Path.IsPathRooted(path)) return false;
            string windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
            if(path.StartsWith(windir, StringComparison.OrdinalIgnoreCase)) return false;
            string dir = System.IO.Path.GetDirectoryName(path) ?? "";
            string parentName = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(dir) ?? "") ?? "";
            string dirName = System.IO.Path.GetFileName(dir) ?? "";
            bool inProgramFiles = parentName.StartsWith("Program Files", StringComparison.OrdinalIgnoreCase);
            if(inProgramFiles && (dirName.StartsWith("Windows ", StringComparison.OrdinalIgnoreCase)
                || dirName.Equals("Internet Explorer", StringComparison.OrdinalIgnoreCase))) return false;
            return true;
        }

        #endregion

        #region 读写规则文件

        private static List<Rule> Load()
        {
            List<Rule> list = new List<Rule>();
            try
            {
                if(!File.Exists(RulesPath)) return list;
                XmlDocument doc = new XmlDocument();
                doc.Load(RulesPath);
                foreach(XmlElement xe in doc.DocumentElement.ChildNodes.OfType<XmlElement>())
                {
                    if(!Enum.IsDefined(typeof(Kinds), xe.GetAttribute("Kind"))) continue;
                    Rule rule = new Rule
                    {
                        Kind = (Kinds)Enum.Parse(typeof(Kinds), xe.GetAttribute("Kind")),
                        Path = NullIfEmpty(xe.GetAttribute("Path")),
                        DisabledPath = NullIfEmpty(xe.GetAttribute("DisabledPath")),
                        ValueName = NullIfEmpty(xe.GetAttribute("ValueName")),
                        Text = NullIfEmpty(xe.GetAttribute("Text"))
                    };
                    if(GuidEx.TryParse(xe.GetAttribute("Guid"), out Guid guid)) rule.Guid = guid;
                    if(list.Any(r => r.Id == rule.Id)) continue;
                    list.Add(rule);
                }
            }
            catch { }
            return list;
        }

        private static void Save()
        {
            XmlDocument doc = new XmlDocument();
            doc.AppendChild(doc.CreateXmlDeclaration("1.0", "utf-8", null));
            doc.AppendChild(doc.CreateComment(" 关掉的右键菜单项。程序启动时会检查，被其他软件重新打开的会自动再关掉。在界面上重新打开某项，对应规则会自动删除。 "));
            XmlElement root = doc.CreateElement("DisabledRules");
            doc.AppendChild(root);
            foreach(Rule rule in Rules)
            {
                XmlElement xe = doc.CreateElement("Rule");
                xe.SetAttribute("Kind", rule.Kind.ToString());
                if(rule.Text != null) xe.SetAttribute("Text", rule.Text);
                if(rule.Path != null) xe.SetAttribute("Path", rule.Path);
                if(rule.DisabledPath != null) xe.SetAttribute("DisabledPath", rule.DisabledPath);
                if(rule.ValueName != null) xe.SetAttribute("ValueName", rule.ValueName);
                if(rule.Guid != Guid.Empty) xe.SetAttribute("Guid", rule.Guid.ToString("B"));
                root.AppendChild(xe);
            }
            Directory.CreateDirectory(AppConfig.ConfigDir);
            using(XmlTextWriter writer = new XmlTextWriter(RulesPath, new UTF8Encoding(false)) { Formatting = Formatting.Indented })
            {
                doc.Save(writer);
            }
        }

        private static string NullIfEmpty(string s) => string.IsNullOrEmpty(s) ? null : s;

        #endregion
    }
}
