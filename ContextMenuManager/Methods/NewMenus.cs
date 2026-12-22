using BluePointLilac.Methods;
using ContextMenuManager.Controls;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;

namespace ContextMenuManager.Methods
{
    /// <summary>
    /// 新菜单提醒：记下见过的右键菜单项，有软件新加了就找出来，由主窗口或自动检查提示用户。
    /// 见过的项存在 %AppData%\ContextMenuManager\KnownMenus.xml，第一次运行时把现有的全部记下，不提示。
    /// “打开方式”里的程序不算（装什么软件都会加，提示太多）。
    /// </summary>
    static class NewMenus
    {
        public sealed class Item
        {
            /// <summary>认出同一项用：ShellEx 按 CLSID 认，软件更新后换键名不算新的</summary>
            public string Key { get; set; }
            public bool Enabled { get; set; }
            /// <summary>菜单文字，ShellEx 的要用 Resolve 取</summary>
            public string Text { get; set; }
            /// <summary>出现在哪里：文件、文件夹……</summary>
            public string Place { get; set; }
            /// <summary>所属程序文件或应用名称</summary>
            public string Program { get; set; }
            /// <summary>关掉它用的规则</summary>
            public DisableRules.Rule Rule { get; set; }
            /// <summary>列出来时是否默认勾选</summary>
            public bool Checked { get; set; }
        }

        private sealed class State
        {
            public bool Notify = true;
            /// <summary>哪个版本的程序记的：1 没有“发送到”的项</summary>
            public int Version = StateVersion;
            public readonly HashSet<string> Known = new HashSet<string>();
            /// <summary>自动检查时已经弹过通知、用户还没在程序里处理的，不重复弹</summary>
            public readonly HashSet<string> Notified = new HashSet<string>();
        }

        private static string StatePath => $@"{AppConfig.AppDataDir}\KnownMenus.xml";
        private const int StateVersion = 2;
        private static readonly object stateLock = new object();

        /// <summary>是否提醒，默认提醒</summary>
        public static bool IsNotifyEnabled
        {
            get { lock(stateLock) return Load()?.Notify ?? true; }
            set
            {
                lock(stateLock)
                {
                    State state = Load() ?? new State();
                    state.Notify = value;
                    Save(state);
                }
            }
        }

        /// <summary>找出上次之后新加的、开着的菜单项。只读注册表和文件，可在后台线程调用</summary>
        public static List<Item> FindNew(bool exceptNotified = false)
        {
            List<Item> items = Scan();
            lock(stateLock)
            {
                State state = Load();
                bool firstRun = state == null || state.Known.Count == 0;
                if(state == null) state = new State();
                if(state.Version < StateVersion)
                {
                    //旧版本没记过“发送到”，把现有的都当成见过的，不能一下子全提示出来
                    foreach(Item item in items.Where(item => item.Rule.Kind == DisableRules.Kinds.SendTo)) state.Known.Add(item.Key);
                    state.Version = StateVersion;
                    Save(state);
                }
                List<Item> newItems = items.Where(item => item.Enabled && !state.Known.Contains(item.Key)).ToList();
                if(firstRun || !state.Notify)
                {
                    //第一次运行，或关了提醒：都当成见过的，以后打开提醒时不会一下子冒出一堆
                    if(items.Count(item => state.Known.Add(item.Key)) > 0) Save(state);
                    return new List<Item>();
                }
                //已经关着的（用户关的、按规则重新关掉的）也算见过，用户以后自己打开时不提示
                if(items.Count(item => !item.Enabled && state.Known.Add(item.Key)) > 0) Save(state);
                if(exceptNotified) newItems.RemoveAll(item => state.Notified.Contains(item.Key));
                return newItems;
            }
        }

        /// <summary>用户处理过了，以后不再提示</summary>
        public static void MarkKnown(IEnumerable<Item> items) => MarkKnown(items.Select(item => item.Key));

        private static void MarkKnown(IEnumerable<string> keys)
        {
            lock(stateLock)
            {
                State state = Load();
                if(state == null) return;//还没记过现有的项，之后第一次扫描会全部记下
                foreach(string key in keys)
                {
                    state.Known.Add(key);
                    state.Notified.Remove(key);
                }
                Save(state);
            }
        }

        public static void MarkNotified(IEnumerable<Item> items)
        {
            lock(stateLock)
            {
                State state = Load();
                if(state == null) return;
                foreach(Item item in items) state.Notified.Add(item.Key);
                Save(state);
            }
        }

        /// <summary>用户自己在本程序里新建了菜单项，不用提示</summary>
        public static void MarkCreated(string regPath)
        {
            DisableRules.OnItemCreated(regPath);
            try
            {
                string name = RegistryEx.GetKeyName(regPath);
                string parent = RegistryEx.GetParentPath(regPath);
                string parentName = RegistryEx.GetKeyName(parent);
                if(name.Equals(ShellNewItem.SnParts[0], StringComparison.OrdinalIgnoreCase)) MarkKnown(new[] { GetShellNewKey(regPath) });
                else if(parentName.Equals("shell", StringComparison.OrdinalIgnoreCase))
                    MarkKnown(new[] { GetKey("shell", RegistryEx.GetParentPath(parent), name) });
                else
                {
                    string scene = RegistryEx.GetParentPath(RegistryEx.GetParentPath(parent));
                    using(RegistryKey key = RegistryEx.GetRegistryKey(parent))
                    {
                        if(key != null) MarkKnown(new[] { GetKey(parentName, scene, DisableRules.GetHandlerGuid(key, name).ToString()) });
                    }
                }
            }
            catch { }
        }

        /// <summary>用户在本程序里新建了“发送到”的项，不算软件新加的</summary>
        public static void MarkSendToCreated(string filePath)
        {
            try { MarkKnown(new[] { GetSendToKey(filePath) }); }
            catch { }
        }

        /// <summary>用户删除了这些项，并且没有选“再加回来时自动关掉”：忘掉它们，加回来时当成新菜单提醒</summary>
        public static void MarkDeleted(IEnumerable<DisableRules.Rule> rules)
        {
            lock(stateLock)
            {
                State state = Load();
                if(state == null) return;
                void Forget(string key)
                {
                    state.Known.Remove(key);
                    state.Notified.Remove(key);
                }
                foreach(DisableRules.Rule rule in rules)
                {
                    string parent = RegistryEx.GetParentPath(rule.Path), name = RegistryEx.GetKeyName(rule.Path);
                    if(rule.Kind == DisableRules.Kinds.ShellVerb) Forget(GetKey("shell", RegistryEx.GetParentPath(parent), name));
                    else if(rule.Kind == DisableRules.Kinds.SendTo) Forget(GetSendToKey(rule.Path));
                    else if(rule.Kind != DisableRules.Kinds.MoveKey) continue;
                    else if(rule.Guid == Guid.Empty) Forget(GetShellNewKey(rule.Path));
                    //同一位置下还有 CLSID 相同的键没删，忘掉的话会马上把它当成新的
                    else if(rule.KeepNames == null || rule.KeepNames.Count == 0)
                        Forget(GetKey(RegistryEx.GetKeyName(parent), RegistryEx.GetParentPath(RegistryEx.GetParentPath(parent)), rule.Guid.ToString()));
                }
                Save(state);
            }
        }

        /// <summary>取 ShellEx 项的显示文字。GuidInfo 的缓存不能多线程同时用，要在界面线程（或没有界面时）调用</summary>
        public static void Resolve(IEnumerable<Item> items)
        {
            foreach(Item item in items)
            {
                if(item.Rule.Kind == DisableRules.Kinds.MoveKey && item.Rule.Guid != Guid.Empty)
                {
                    string text = GuidInfo.GetText(item.Rule.Guid);
                    if(!string.IsNullOrEmpty(text)) item.Text = item.Rule.Text = text;
                }
                //去掉快捷键标记：“打开(&V)”“&Open”
                item.Text = Regex.Replace(item.Text ?? "", @"\(&\w\)", "").Replace("&", "").Trim();
            }
        }

        #region 扫描

        private static string GetKey(string kind, string scene, string name)
        {
            string key = $"{kind}|{scene}|{name}".ToLowerInvariant();
            //注册表键名里可能有 XML 不允许的控制字符
            return new string(key.Select(c => c < ' ' || c >= '\uFFFE' || char.IsSurrogate(c) ? '?' : c).ToArray());
        }

        private static string GetShellNewKey(string regPath) => GetKey("shellnew", RegistryEx.GetParentPath(regPath), "");

        private static string GetSendToKey(string filePath) => GetKey("sendto", "", Path.GetFileName(filePath));

        private static List<Item> Scan()
        {
            List<Item> items = new List<Item>();
            HashSet<Guid> blocked = GetBlockedGuids();
            Dictionary<Guid, string> servers = new Dictionary<Guid, string>();
            foreach(string scene in DisableRules.GetAllScenePaths())
            {
                try { ScanShell(items, scene); }
                catch { }
                try { ScanShellEx(items, scene, blocked, servers); }
                catch { }
            }
            try
            {
                foreach(string path in ShellNewList.GetAllItemPaths())
                {
                    string parent = RegistryEx.GetParentPath(path);
                    string extension = path.Split('\\')[1];
                    items.Add(new Item
                    {
                        Key = GetShellNewKey(path),
                        Enabled = RegistryEx.GetKeyName(path).Equals(ShellNewItem.SnParts[0], StringComparison.OrdinalIgnoreCase),
                        Text = extension,
                        Place = AppString.SideBar.New,
                        Program = ShellNewList.GetTypeName(extension),
                        Rule = new DisableRules.Rule
                        {
                            Kind = DisableRules.Kinds.MoveKey,
                            Path = $@"{parent}\{ShellNewItem.SnParts[0]}",
                            DisabledPath = $@"{parent}\{ShellNewItem.SnParts[1]}",
                            Text = $"{AppString.SideBar.New} {extension}"
                        }
                    });
                }
            }
            catch { }
            try { ScanSendTo(items); }
            catch { }
            foreach(PackagedMenu menu in PackagedMenus.GetAll())
            {
                items.Add(new Item
                {
                    Key = GetKey("packaged", "", menu.Clsid.ToString()),
                    Enabled = !blocked.Contains(menu.Clsid),
                    Text = menu.DisplayName,
                    Place = AppString.Other.PackagedMenu,
                    Program = menu.DllPath ?? menu.PackageFullName,
                    Rule = new DisableRules.Rule { Kind = DisableRules.Kinds.BlockedGuid, Guid = menu.Clsid, Text = menu.DisplayName }
                });
            }
            return items;
        }

        private static void ScanSendTo(List<Item> items)
        {
            DirectoryInfo dir = new DirectoryInfo(Environment.ExpandEnvironmentVariables(DisableRules.SendToDir));
            foreach(FileSystemInfo info in dir.GetFileSystemInfos())
            {
                if(info.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                string program = GetSendToProgram(info);
                if(program == null) continue;
                DisableRules.Rule rule = DisableRules.CreateSendToRule(info.FullName);
                items.Add(new Item
                {
                    Key = GetSendToKey(info.FullName),
                    Enabled = (info.Attributes & FileAttributes.Hidden) == 0,
                    Text = rule.Text,
                    Place = AppString.SideBar.SendTo,
                    Program = program,
                    Rule = rule
                });
            }
        }

        /// <summary>“发送到”的项打开的是哪个程序；Windows 自带的（蓝牙、压缩文件夹、邮件收件人等）返回 null</summary>
        private static string GetSendToProgram(FileSystemInfo info)
        {
            string target = null;
            if(info.Extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                try { using(ShellLink link = new ShellLink(info.FullName)) target = link.TargetPath; }
                catch { }
            }
            else
            {
                //.DeskLink、.MAPIMail 等：扩展名对应一个 CLSID，由它的 dll 处理
                using(RegistryKey key = RegistryEx.GetRegistryKey($@"{RegistryEx.CLASSES_ROOT}\{info.Extension}"))
                {
                    string type = info.Extension == "" ? null : key?.GetValue("")?.ToString();
                    if(type != null && type.StartsWith(@"CLSID\", StringComparison.OrdinalIgnoreCase) && GuidEx.TryParse(type.Substring(6), out Guid guid))
                        target = GetServerPath(guid);
                }
            }
            if(string.IsNullOrEmpty(target)) return info.FullName;
            target = Environment.ExpandEnvironmentVariables(target);
            //注册的 dll 可能只写了文件名（在 System32 里）
            if(!Path.IsPathRooted(target)) return null;
            return DisableRules.IsThirdPartyFile(target) ? target : null;
        }

        private static HashSet<Guid> GetBlockedGuids()
        {
            HashSet<Guid> guids = new HashSet<Guid>();
            foreach(string path in GuidBlockedList.BlockedPaths)
            {
                using(RegistryKey key = RegistryEx.GetRegistryKey(path))
                {
                    if(key == null) continue;
                    foreach(string name in key.GetValueNames())
                    {
                        if(GuidEx.TryParse(name, out Guid guid)) guids.Add(guid);
                    }
                }
            }
            return guids;
        }

        private static void ScanShell(List<Item> items, string scene)
        {
            using(RegistryKey shellKey = RegistryEx.GetRegistryKey($@"{scene}\shell"))
            {
                if(shellKey == null) return;
                foreach(string name in shellKey.GetSubKeyNames())
                {
                    using(RegistryKey verbKey = shellKey.OpenSubKey(name))
                    {
                        if(verbKey == null || !IsThirdPartyVerb(verbKey, out string program)) continue;
                        string text = verbKey.GetValue("MUIVerb")?.ToString() ?? verbKey.GetValue("")?.ToString();
                        if(!string.IsNullOrEmpty(text) && text.StartsWith("@")) text = ResourceString.GetDirectString(text);
                        if(string.IsNullOrEmpty(text)) text = name;
                        items.Add(new Item
                        {
                            Key = GetKey("shell", scene, name),
                            Enabled = !DisableRules.IsVerbDisabled(verbKey),
                            Text = text,
                            Place = GetPlaceName(scene),
                            Program = program,
                            Rule = new DisableRules.Rule { Kind = DisableRules.Kinds.ShellVerb, Path = $@"{scene}\shell\{name}", Text = text }
                        });
                    }
                }
            }
        }

        /// <summary>不是 Windows 自带的命令。Windows 更新时自带命令会变，不提示</summary>
        private static bool IsThirdPartyVerb(RegistryKey verbKey, out string program)
        {
            program = null;
            string command = null, handler = verbKey.GetValue("ExplorerCommandHandler")?.ToString();
            using(RegistryKey cmdKey = verbKey.OpenSubKey("command"))
            {
                command = cmdKey?.GetValue("")?.ToString();
                if(string.IsNullOrEmpty(handler)) handler = cmdKey?.GetValue("DelegateExecute")?.ToString();
            }
            foreach(string text in new[] { command, verbKey.GetValue("Icon")?.ToString() })
            {
                program = FindThirdPartyPath(text);
                if(program != null) return true;
            }
            if(GuidEx.TryParse(handler, out Guid guid))
            {
                program = FindThirdPartyPath(GetServerPath(guid));
                return program != null;
            }
            //没有命令的多级菜单看不出是谁的，当成软件加的
            return string.IsNullOrEmpty(command) && (verbKey.GetValue("SubCommands") != null || verbKey.GetValue("ExtendedSubCommandsKey") != null);
        }

        /// <summary>命令里第一个不在 Windows 目录的完整路径，如 rundll32.exe "D:\xx\a.dll" 里的 D:\xx\a.dll；没有返回 null</summary>
        private static string FindThirdPartyPath(string command)
        {
            if(string.IsNullOrEmpty(command)) return null;
            command = Environment.ExpandEnvironmentVariables(command);
            foreach(Match match in Regex.Matches(command, @"[A-Za-z]:\\[^""*?<>|]*"))
            {
                //路径没加引号时后面会带上参数，取到扩展名为止
                Match file = Regex.Match(match.Value, @"^.*?\.(exe|dll|bat|cmd|vbs|js|ps1|py|ico|com)\b", RegexOptions.IgnoreCase);
                string path = file.Success ? file.Value : match.Value.Trim();
                if(DisableRules.IsThirdPartyFile(path)) return path;
            }
            return null;
        }

        private static void ScanShellEx(List<Item> items, string scene, HashSet<Guid> blocked, Dictionary<Guid, string> servers)
        {
            foreach(string[] parts in new[] { ShellExItem.CmhParts, ShellExItem.DdhParts })
            {
                foreach(string part in parts)
                {
                    using(RegistryKey key = RegistryEx.GetRegistryKey($@"{scene}\ShellEx\{part}"))
                    {
                        if(key == null) continue;
                        foreach(string name in key.GetSubKeyNames())
                        {
                            Guid guid = DisableRules.GetHandlerGuid(key, name);
                            if(guid == Guid.Empty) continue;
                            if(!servers.TryGetValue(guid, out string program))
                            {
                                program = FindThirdPartyPath(GetServerPath(guid));
                                servers.Add(guid, program);
                            }
                            if(program == null) continue;//Windows 自带的，或没有注册、不会显示的
                            string place = GetPlaceName(scene);
                            if(parts == ShellExItem.DdhParts) place = $"{place} ({AppString.SideBar.DragDrop})";
                            items.Add(new Item
                            {
                                Key = GetKey(parts[0], scene, guid.ToString()),
                                Enabled = part == parts[0] && !blocked.Contains(guid),
                                Text = name,
                                Place = place,
                                Program = program,
                                Rule = new DisableRules.Rule
                                {
                                    Kind = DisableRules.Kinds.MoveKey,
                                    Path = $@"{scene}\ShellEx\{parts[0]}\{name}",
                                    DisabledPath = $@"{scene}\ShellEx\{parts[1]}\{name}",
                                    Guid = guid,
                                    Text = name
                                }
                            });
                        }
                    }
                }
            }
        }

        private static string GetServerPath(Guid guid)
        {
            foreach(string clsidPath in GuidInfo.ClsidPaths)
            {
                foreach(string name in new[] { "InprocServer32", "LocalServer32" })
                {
                    using(RegistryKey key = RegistryEx.GetRegistryKey($@"{clsidPath}\{guid:B}\{name}"))
                    {
                        string path = key?.GetValue("")?.ToString();
                        //.NET 写的扩展，默认值是 mscoree.dll，实际文件在 CodeBase
                        string codeBase = key?.GetValue("CodeBase")?.ToString();
                        if(!string.IsNullOrEmpty(codeBase)) path = codeBase.Replace("file:///", "").Replace('/', '\\');
                        if(!string.IsNullOrEmpty(path)) return path;
                    }
                }
            }
            return null;
        }

        public static string GetPlaceName(string scene)
        {
            switch(scene)
            {
                case ShellList.MENUPATH_FILE: return AppString.SideBar.File;
                case ShellList.MENUPATH_FOLDER: return AppString.SideBar.Folder;
                case ShellList.MENUPATH_DIRECTORY: return AppString.SideBar.Directory;
                case ShellList.MENUPATH_BACKGROUND: return AppString.SideBar.Background;
                case ShellList.MENUPATH_DESKTOP: return AppString.SideBar.Desktop;
                case ShellList.MENUPATH_DRIVE: return AppString.SideBar.Drive;
                case ShellList.MENUPATH_ALLOBJECTS: return AppString.SideBar.AllObjects;
                case ShellList.MENUPATH_COMPUTER: return AppString.SideBar.Computer;
                case ShellList.MENUPATH_RECYCLEBIN: return AppString.SideBar.RecycleBin;
                case ShellList.MENUPATH_LIBRARY:
                case ShellList.MENUPATH_LIBRARY_BACKGROUND:
                case ShellList.MENUPATH_LIBRARY_USER: return AppString.SideBar.Library;
                case DisableRules.LnkFilePath: return AppString.SideBar.LnkFile;
                case DisableRules.ExeFilePath: return AppString.SideBar.ExeFile;
            }
            return RegistryEx.GetKeyName(scene);//SystemFileAssociations\.jpg 等
        }

        #endregion

        #region 读写

        /// <summary>没有文件或文件损坏时返回 null，当成第一次运行</summary>
        private static State Load()
        {
            if(!File.Exists(StatePath)) return null;
            try
            {
                XmlDocument doc = new XmlDocument();
                doc.Load(StatePath);
                State state = new State { Notify = doc.DocumentElement.GetAttribute("Notify") != "0" };
                state.Version = int.TryParse(doc.DocumentElement.GetAttribute("Version"), out int version) ? version : 1;
                foreach(XmlElement xe in doc.DocumentElement.ChildNodes.OfType<XmlElement>())
                {
                    if(xe.Name == "Known") state.Known.Add(xe.GetAttribute("Key"));
                    else if(xe.Name == "Notified") state.Notified.Add(xe.GetAttribute("Key"));
                }
                return state;
            }
            catch(XmlException) { return null; }
        }

        private static void Save(State state)
        {
            XmlDocument doc = new XmlDocument();
            doc.AppendChild(doc.CreateXmlDeclaration("1.0", "utf-8", null));
            doc.AppendChild(doc.CreateComment(" 见过的右键菜单项，不在这里面的会当成新加的菜单提示。删掉本文件会重新记录，不提示。 "));
            XmlElement root = doc.CreateElement("KnownMenus");
            root.SetAttribute("Version", state.Version.ToString());
            root.SetAttribute("Notify", state.Notify ? "1" : "0");
            doc.AppendChild(root);
            void Append(string name, IEnumerable<string> keys)
            {
                foreach(string key in keys.OrderBy(k => k, StringComparer.Ordinal))
                {
                    XmlElement xe = doc.CreateElement(name);
                    xe.SetAttribute("Key", key);
                    root.AppendChild(xe);
                }
            }
            Append("Known", state.Known);
            Append("Notified", state.Notified);
            DisableRules.SaveXml(doc, StatePath);
        }

        #endregion
    }
}
