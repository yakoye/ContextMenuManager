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
    /// 规则存在 %AppData%\ContextMenuManager\DisabledRules.xml，和配置目录、程序放在哪里无关，换新版本后接着用。
    /// 用户在界面上把某项重新打开，对应规则就删掉。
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
            BlockedGuid,
            /// <summary>“发送到”文件夹里的文件：加隐藏属性。Path 用 %AppData% 开头，导出到别的电脑也能用</summary>
            SendTo
        }

        public sealed class Rule
        {
            public Kinds Kind { get; set; }
            /// <summary>ShellVerb、RegValue：注册表项；MoveKey：启用时的完整路径；SendTo：文件路径</summary>
            public string Path { get; set; }
            /// <summary>MoveKey：关闭后挪到的完整路径</summary>
            public string DisabledPath { get; set; }
            /// <summary>RegValue：值名称</summary>
            public string ValueName { get; set; }
            /// <summary>MoveKey（ShellEx）、BlockedGuid：CLSID。软件更新后换了键名时靠它认出来</summary>
            public Guid Guid { get; set; }
            /// <summary>
            /// MoveKey（ShellEx）：同一位置下 CLSID 相同、但用户没关的其他键名（如 7-Zip 和 7-Zip32）。
            /// 不在这里面的同 CLSID 键才当成软件换名重新加回来的。null 表示旧版本存的规则，没有记录过
            /// </summary>
            public List<string> KeepNames { get; set; }
            /// <summary>界面上显示的名称，提示时用</summary>
            public string Text { get; set; }

            /// <summary>没能关掉时已经提示过用户，不用每次打开程序都提示</summary>
            public bool FailNotified { get; set; }

            public string Id => $"{Kind}|{Path}|{ValueName}|{(Kind == Kinds.BlockedGuid ? Guid.ToString("B") : "")}".ToLowerInvariant();
        }

        private static string RulesPath => $@"{AppConfig.AppDataDir}\DisabledRules.xml";
        /// <summary>规则文件格式：2 起包含“发送到”的项，更早的文件读进来时把当前隐藏的补上</summary>
        private const int FileVersion = 2;
        public const string SendToDir = @"%AppData%\Microsoft\Windows\SendTo";
        private static List<Rule> rules;
        /// <summary>rules 对应的文件修改时间，文件被另一个进程（自动检查）改过就重新读</summary>
        private static DateTime rulesTime;

        /// <summary>这次重新关闭的项（名称），主窗口显示后提示用户、自动检查时写日志</summary>
        public static List<string> LastReapplied { get; } = new List<string>();
        /// <summary>没能关掉的项（名称），多半是受安全软件保护、没有写入权限</summary>
        public static List<string> LastFailed { get; } = new List<string>();
        /// <summary>没能关掉的项里还没提示过用户的（名称）</summary>
        public static List<string> LastNewFailed { get; } = new List<string>();
        private static readonly List<Rule> lastFailedRules = new List<Rule>();
        /// <summary>重新关闭的项里有需要重启资源管理器才生效的</summary>
        public static bool NeedRestartExplorer { get; private set; }

        private static List<Rule> GetRules()
        {
            DateTime time = File.Exists(RulesPath) ? File.GetLastWriteTimeUtc(RulesPath) : DateTime.MinValue;
            if(rules != null && time == rulesTime) return rules;
            try
            {
                rules = Load(RulesPath, out int version);
                rulesTime = time;
                if(version < FileVersion && time != DateTime.MinValue)
                {
                    AddHiddenSendToItems(rules);
                    try { Save(); }
                    catch { }//下次再补
                }
            }
            catch(XmlException)
            {
                //文件损坏：留一份备份，不能当成“没有规则”直接覆盖掉；再按当前已关闭的项重建
                File.Copy(RulesPath, $"{RulesPath}.{DateTime.Now:yyyyMMdd-HHmmss}.bad", true);
                rules = ImportCurrentlyDisabled();
                Save();
            }
            return rules;
        }

        /// <summary>
        /// 启动时调用：还没有规则文件时，先接着用旧版本存的规则，没有旧规则就把当前已关闭的项记成规则；
        /// 再逐条检查、把被重新打开的关掉
        /// </summary>
        public static void ApplyOnStartup()
        {
            try
            {
                if(!File.Exists(RulesPath))
                {
                    rules = LoadOldRules();
                    if(rules != null) AddHiddenSendToItems(rules);
                    else rules = ImportCurrentlyDisabled();
                    Save();
                }
                ApplyAll();
            }
            catch { }
        }

        /// <summary>自动检查（没有界面）时调用：只按已有规则检查，还没有规则文件就什么都不做</summary>
        public static bool ApplySilently()
        {
            if(!File.Exists(RulesPath)) return false;
            ApplyAll();
            return true;
        }

        /// <summary>按所有记录检查一遍，把开着的关掉。结果在 LastReapplied、LastFailed、NeedRestartExplorer</summary>
        public static void ApplyAll() => Apply(GetRules().ToList(), false);

        /// <summary>检查这些规则（都已在规则列表里），把开着的关掉</summary>
        private static void Apply(List<Rule> toApply, bool rulesChanged)
        {
            LastReapplied.Clear();
            LastFailed.Clear();
            LastNewFailed.Clear();
            lastFailedRules.Clear();
            List<Rule> list = GetRules();
            foreach(Rule rule in toApply)
            {
                string text = string.IsNullOrEmpty(rule.Text) ? rule.Path : rule.Text;
                try
                {
                    bool changed;
                    try { changed = Reapply(rule, list, ref rulesChanged); }
                    catch(Exception e) when(e is UnauthorizedAccessException || e is System.Security.SecurityException)
                    {
                        //注册表项归 TrustedInstaller 所有时要先取得所有权（在界面上切换开关时也是这样）
                        if(rule.Path == null || rule.Kind == Kinds.SendTo) throw;
                        ShellList.EnsureOwnerShip(rule.Path, rule.Kind == Kinds.MoveKey);
                        changed = Reapply(rule, list, ref rulesChanged);
                    }
                    //写入时没报错，也可能没真的关掉（如被安全软件拦下），再看一眼实际状态
                    if(GetState(rule) == RuleStates.Open) throw new UnauthorizedAccessException();
                    if(changed) LastReapplied.Add(text);
                    if(rule.FailNotified)
                    {
                        rule.FailNotified = false;
                        rulesChanged = true;
                    }
                }
                catch
                {
                    LastFailed.Add(text);
                    lastFailedRules.Add(rule);
                    if(!rule.FailNotified) LastNewFailed.Add(text);
                }
            }
            if(rulesChanged) Save();
        }

        /// <summary>已经告诉用户哪些没能关掉，同样的项下次启动不再提示（关闭记录页里一直能看到）</summary>
        public static void MarkFailNotified()
        {
            if(LastNewFailed.Count == 0) return;
            foreach(Rule rule in lastFailedRules) rule.FailNotified = true;
            try { Save(); }
            catch { }
        }

        public enum RuleStates
        {
            /// <summary>已经关掉</summary>
            Closed,
            /// <summary>系统里没有这一项（没安装，或已删除）</summary>
            NotFound,
            /// <summary>还开着</summary>
            Open
        }

        /// <summary>某条记录对应的菜单现在的状态</summary>
        public static RuleStates GetState(Rule rule)
        {
            switch(rule.Kind)
            {
                case Kinds.ShellVerb:
                    using(RegistryKey key = RegistryEx.GetRegistryKey(rule.Path))
                    {
                        if(key == null) return RuleStates.NotFound;
                        return IsShellVerbClosed(key) ? RuleStates.Closed : RuleStates.Open;
                    }
                case Kinds.MoveKey:
                    if(KeyExists(rule.Path)) return RuleStates.Open;
                    return KeyExists(rule.DisabledPath) ? RuleStates.Closed : RuleStates.NotFound;
                case Kinds.RegValue:
                    using(RegistryKey key = RegistryEx.GetRegistryKey(rule.Path))
                    {
                        if(key == null) return RuleStates.NotFound;
                        if(key.GetValue(rule.ValueName) != null) return RuleStates.Closed;
                        return IsEmptyApplication(rule.Path, key) ? RuleStates.NotFound : RuleStates.Open;
                    }
                case Kinds.SendTo:
                    string path = Environment.ExpandEnvironmentVariables(rule.Path);
                    if(!FileOrDirExists(path)) return RuleStates.NotFound;
                    return (File.GetAttributes(path) & FileAttributes.Hidden) != 0 ? RuleStates.Closed : RuleStates.Open;
                default:
                    return IsGuidBlocked(rule.Guid) ? RuleStates.Closed : RuleStates.Open;
            }
        }

        /// <summary>Applications\xxx.exe 里没有任何命令：删除“打开方式”项后留下的空壳（如只剩 FriendlyAppName），不会显示在菜单里</summary>
        private static bool IsEmptyApplication(string path, RegistryKey appKey)
        {
            if(!path.StartsWith(RegistryEx.CLASSES_ROOT + @"\Applications\", StringComparison.OrdinalIgnoreCase)) return false;
            using(RegistryKey shellKey = appKey.OpenSubKey("shell"))
            {
                if(shellKey == null) return true;
                foreach(string name in shellKey.GetSubKeyNames())
                {
                    using(RegistryKey cmdKey = shellKey.OpenSubKey($@"{name}\command"))
                    {
                        if(cmdKey != null) return false;
                    }
                }
            }
            return true;
        }

        private static bool IsGuidBlocked(Guid guid)
            //HKLM、HKCU 任意一处有就是锁定状态
            => GuidBlockedList.BlockedPaths.Any(path => Registry.GetValue(path, guid.ToString("B"), null) != null);

        private static bool IsShellVerbClosed(RegistryKey key)
        {
            if(WinOsVersion.Current >= WinOsVersion.Win10_1703
                && Convert.ToInt32(key.GetValue("HideBasedOnVelocityId", 0)) == 0x639bc8) return true;
            if(key.GetValue("LegacyDisable") != null || key.GetValue("ProgrammaticAccessOnly") != null) return true;
            return WinOsVersion.Current > WinOsVersion.Vista && Convert.ToInt32(key.GetValue("CommandFlags", 0)) % 16 >= 8;
        }

        public static List<Rule> GetAll() => GetRules().ToList();

        /// <summary>提示里每项一行</summary>
        public static string ToLines(IEnumerable<string> names) => string.Join("\n", names.Distinct().Select(name => "  · " + name).ToArray());

        /// <summary>菜单出现在哪里：文件、文件夹、新建、发送到……</summary>
        public static string GetPlace(Rule rule)
        {
            switch(rule.Kind)
            {
                case Kinds.SendTo: return AppString.SideBar.SendTo;
                case Kinds.RegValue: return AppString.SideBar.OpenWith;
                case Kinds.BlockedGuid: return AppString.SideBar.GuidBlocked;
                case Kinds.ShellVerb: return NewMenus.GetPlaceName(RegistryEx.GetParentPath(RegistryEx.GetParentPath(rule.Path)));
            }
            string parent = RegistryEx.GetParentPath(rule.Path), parentName = RegistryEx.GetKeyName(parent);
            bool isDragDrop = parentName.Equals(ShellExItem.DdhParts[0], StringComparison.OrdinalIgnoreCase);
            if(!isDragDrop && !parentName.Equals(ShellExItem.CmhParts[0], StringComparison.OrdinalIgnoreCase)) return AppString.SideBar.New;
            string place = NewMenus.GetPlaceName(RegistryEx.GetParentPath(RegistryEx.GetParentPath(parent)));
            return isDragDrop ? $"{place} ({AppString.SideBar.DragDrop})" : place;
        }

        /// <summary>只删记录，菜单现在的状态不变</summary>
        public static void Remove(Rule rule)
        {
            if(GetRules().RemoveAll(r => r.Id == rule.Id) > 0) Save();
        }

        #region 删除过的项

        /// <summary>
        /// 删除菜单项之前取它的规则（删掉就读不到 CLSID 了）。没有能用的规则时为空：
        /// 子菜单项、Win+X 等不记；UWP 菜单删的是整个 CLSID，锁定它不等于“加回来再关”，也不记
        /// </summary>
        public static List<Rule> GetDeleteRules(object item)
        {
            try
            {
                if(item is IChkVisibleItem chkItem) return CreateRules(chkItem)
                    .Where(rule => rule.Kind != Kinds.BlockedGuid && IsValid(rule)).ToList();
            }
            catch { }
            return new List<Rule>();
        }

        /// <summary>用户删除了菜单项。keepClosed：记下来，软件以后再加回来时自动关掉；否则删掉原有的记录，加回来时按新菜单提醒</summary>
        public static void OnItemDeleted(List<Rule> itemRules, bool keepClosed)
        {
            try
            {
                List<Rule> list = GetRules();
                foreach(Rule rule in itemRules) list.RemoveAll(r => r.Id == rule.Id);
                if(!keepClosed)
                {
                    Save();
                    NewMenus.MarkDeleted(itemRules);
                    return;
                }
                list.AddRange(itemRules);
                //HKCR 是合并视图，删掉 HKCU 那份后 HKLM 里可能还有一份，马上关掉
                Apply(itemRules, true);
            }
            catch { }
        }

        /// <summary>用户在本程序里新建了菜单项：以前删除过同名的项、留着记录的话，不能把新建的关掉</summary>
        public static void OnItemCreated(string regPath)
        {
            try
            {
                List<Rule> list = GetRules();
                bool changed = list.RemoveAll(rule => regPath.Equals(rule.Path, StringComparison.OrdinalIgnoreCase)) > 0;
                string parent = RegistryEx.GetParentPath(regPath), name = RegistryEx.GetKeyName(regPath);
                using(RegistryKey parentKey = RegistryEx.GetRegistryKey(parent))
                {
                    Guid guid = parentKey == null ? Guid.Empty : GetHandlerGuid(parentKey, name);
                    if(guid != Guid.Empty && list.Any(rule => rule.Kind == Kinds.MoveKey && rule.Guid == guid))
                    {
                        KeepOpened(list, new Rule { Kind = Kinds.MoveKey, Path = regPath, Guid = guid });
                        changed = true;
                    }
                }
                if(changed) Save();
            }
            catch { }
        }

        /// <summary>从删除时自动备份的 .reg 文件里找出以前删除过、还没有记录的项</summary>
        public static List<Rule> ReadDeletedBackups()
        {
            List<Rule> list = new List<Rule>();
            HashSet<string> ids = new HashSet<string>(GetRules().Select(rule => rule.Id));
            foreach(string dir in GetConfigDirs().Select(dir => $@"{dir}\Backup").Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
            {
                foreach(string file in Directory.GetFiles(dir, "*.reg", SearchOption.AllDirectories))
                {
                    try
                    {
                        Rule rule = ReadBackup(file);
                        if(rule != null && IsValid(rule) && ids.Add(rule.Id)) list.Add(rule);
                    }
                    catch { }
                }
            }
            return list;
        }

        private static Rule ReadBackup(string file)
        {
            const StringComparison cmp = StringComparison.OrdinalIgnoreCase;
            string path = null, defaultValue = null;
            foreach(string line in File.ReadAllLines(file))
            {
                if(line.StartsWith("["))
                {
                    if(path != null) break;//只看第一个键，后面的是它的子项
                    path = line.Trim().TrimStart('[').TrimEnd(']');
                }
                else if(path != null && line.StartsWith("@=\""))
                    defaultValue = line.Trim().Substring(3).TrimEnd('"').Replace("\\\"", "\"").Replace(@"\\", @"\");
            }
            if(path == null || !path.StartsWith(RegistryEx.CLASSES_ROOT + "\\", cmp)) return null;
            //文件名是“菜单名称 - 时.分.秒.reg”
            string text = System.Text.RegularExpressions.Regex.Replace(System.IO.Path.GetFileNameWithoutExtension(file), @" - \d+\.\d+\.\d+$", "");
            string name = RegistryEx.GetKeyName(path), parent = RegistryEx.GetParentPath(path);

            if(ShellNewItem.SnParts.Any(part => name.Equals(part, cmp)))
                return new Rule { Kind = Kinds.MoveKey, Path = $@"{parent}\{ShellNewItem.SnParts[0]}", DisabledPath = $@"{parent}\{ShellNewItem.SnParts[1]}", Text = text };

            string appsPath = RegistryEx.CLASSES_ROOT + @"\Applications\", commandPath = @"\shell\open\command";
            if(path.StartsWith(appsPath, cmp))
            {
                if(!path.EndsWith(commandPath, cmp)) return null;
                return new Rule { Kind = Kinds.RegValue, Path = path.Substring(0, path.Length - commandPath.Length), ValueName = OpenWithHandlers.NoOpenWith, Text = text };
            }

            if(!parent.Contains('\\')) return null;
            string parentName = RegistryEx.GetKeyName(parent);
            foreach(string[] parts in new[] { ShellExItem.CmhParts, ShellExItem.DdhParts })
            {
                if(!parts.Any(part => parentName.Equals(part, cmp))) continue;
                string shellExPath = RegistryEx.GetParentPath(parent);
                if(!GuidEx.TryParse(defaultValue, out Guid guid)) GuidEx.TryParse(name, out guid);
                return new Rule
                {
                    Kind = Kinds.MoveKey,
                    Path = $@"{shellExPath}\{parts[0]}\{name}",
                    DisabledPath = $@"{shellExPath}\{parts[1]}\{name}",
                    Guid = guid,
                    KeepNames = GetSameGuidNames($@"{shellExPath}\{parts[0]}", guid, name),
                    Text = text
                };
            }
            //多级菜单的子项（...\shell\父项\shell\子项）不记
            if(parentName.Equals("shell", cmp) && path.IndexOf(@"\shell\", cmp) == parent.Length - "shell".Length - 1)
                return new Rule { Kind = Kinds.ShellVerb, Path = path, Text = text };
            return null;
        }

        /// <summary>记下这些项，现在开着的马上关掉</summary>
        public static void AddRules(List<Rule> newRules)
        {
            GetRules().AddRange(newRules);
            Apply(newRules, true);
        }

        #endregion

        #region 批量关闭、导出、导入

        public static int Count => GetRules().Count;

        /// <summary>关掉这些项并记成规则。结果在 LastReapplied、LastFailed、NeedRestartExplorer</summary>
        public static void CloseItems(IEnumerable<Rule> newRules)
        {
            List<Rule> added = new List<Rule>();
            List<Rule> list = GetRules();
            foreach(Rule rule in newRules)
            {
                if(added.Any(r => r.Id == rule.Id)) continue;
                if(rule.Kind == Kinds.MoveKey && rule.Guid != Guid.Empty)
                    rule.KeepNames = GetSameGuidNames(RegistryEx.GetParentPath(rule.Path), rule.Guid, RegistryEx.GetKeyName(rule.Path));
                list.RemoveAll(r => r.Id == rule.Id);
                list.Add(rule);
                added.Add(rule);
            }
            Apply(added, true);
        }

        public static void Export(string path) => Save(GetRules(), path);

        /// <summary>读导出的文件。不是关闭记录、或里面没有能用的记录时抛 FormatException</summary>
        public static List<Rule> ReadExported(string path)
        {
            List<Rule> list;
            try { list = Load(path); }
            catch(XmlException e) { throw new FormatException(e.Message, e); }
            if(list.Count == 0) throw new FormatException();
            foreach(Rule rule in list) rule.FailNotified = false;//那是另一台电脑上提示过的
            return list;
        }

        /// <summary>这台电脑还没有的记录</summary>
        public static List<Rule> GetMissing(List<Rule> imported)
        {
            HashSet<string> ids = new HashSet<string>(GetRules().Select(rule => rule.Id));
            return imported.Where(rule => !ids.Contains(rule.Id)).ToList();
        }

        /// <summary>把别的电脑导出的记录并进来，并马上关掉对应的项。返回这台电脑上没有对应菜单的条数（先记着，以后装了会自动关）</summary>
        public static int Import(List<Rule> newRules)
        {
            int notFound = newRules.Count(rule => GetState(rule) == RuleStates.NotFound);
            AddRules(newRules);
            return notFound;
        }

        #endregion

        /// <summary>用户在界面上切换开关之后调用：关了就记下，开了就删掉</summary>
        public static void OnItemVisibleChanged(IChkVisibleItem item)
        {
            try
            {
                List<Rule> itemRules = CreateRules(item);
                if(itemRules.Count == 0) return;
                bool visible = item.ItemVisible;
                List<Rule> list = GetRules();
                foreach(Rule rule in itemRules)
                {
                    list.RemoveAll(r => r.Id == rule.Id);
                    if(!visible) list.Add(rule);
                    else if(rule.Kind == Kinds.MoveKey && rule.Guid != Guid.Empty) KeepOpened(list, rule);
                }
                Save();
            }
            catch { }
        }

        /// <summary>用户打开了某个键：同一位置下 CLSID 相同的其他规则不能再把它当成“换名加回来的”关掉</summary>
        private static void KeepOpened(List<Rule> list, Rule opened)
        {
            string parent = RegistryEx.GetParentPath(opened.Path);
            string name = RegistryEx.GetKeyName(opened.Path);
            foreach(Rule rule in list)
            {
                if(rule.Kind != Kinds.MoveKey || rule.Guid != opened.Guid) continue;
                if(!RegistryEx.GetParentPath(rule.Path).Equals(parent, StringComparison.OrdinalIgnoreCase)) continue;
                if(rule.KeepNames == null) rule.KeepNames = GetSameGuidNames(parent, rule.Guid, RegistryEx.GetKeyName(rule.Path));
                if(!rule.KeepNames.Contains(name, StringComparer.OrdinalIgnoreCase)) rule.KeepNames.Add(name);
            }
        }

        /// <summary>用户锁定了某个 CLSID，记成规则</summary>
        public static void RememberBlockedGuid(Guid guid)
        {
            try
            {
                List<Rule> list = GetRules();
                if(list.Any(r => r.Kind == Kinds.BlockedGuid && r.Guid == guid)) return;
                list.Add(CreateBlockedGuidRule(guid));
                Save();
            }
            catch { }
        }

        /// <summary>用户解除了某个 CLSID 的锁定，删掉对应规则</summary>
        public static void ForgetBlockedGuid(Guid guid)
        {
            try
            {
                if(GetRules().RemoveAll(r => r.Kind == Kinds.BlockedGuid && r.Guid == guid) > 0) Save();
            }
            catch { }
        }

        private static Rule CreateBlockedGuidRule(Guid guid)
        {
            string text = GuidInfo.GetText(guid);
            //CLSID 没有注册名称时，看看是不是打包应用的新式菜单
            if(string.IsNullOrEmpty(text)) text = PackagedMenus.GetAll().FirstOrDefault(m => m.Clsid == guid)?.DisplayName;
            return new Rule { Kind = Kinds.BlockedGuid, Guid = guid, Text = string.IsNullOrEmpty(text) ? guid.ToString("B") : text };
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
                            KeepNames = GetSameGuidNames($@"{shellExPath}\{parts[0]}", exItem.Guid, keyName),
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
                case SendToItem sendToItem:
                    list.Add(CreateSendToRule(sendToItem.FilePath, text));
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

        public static Rule CreateSendToRule(string filePath)
        {
            string text = DesktopIni.GetLocalizedFileNames(filePath, true);
            return CreateSendToRule(filePath, string.IsNullOrEmpty(text) ? System.IO.Path.GetFileNameWithoutExtension(filePath) : text);
        }

        private static Rule CreateSendToRule(string filePath, string text)
            => new Rule { Kind = Kinds.SendTo, Path = $@"{SendToDir}\{System.IO.Path.GetFileName(filePath)}", Text = text };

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
        private static bool Reapply(Rule rule, List<Rule> list, ref bool rulesChanged)
        {
            switch(rule.Kind)
            {
                case Kinds.ShellVerb:
                    return ReapplyShellVerb(rule.Path);
                case Kinds.MoveKey:
                    return ReapplyMoveKey(rule, list, ref rulesChanged);
                case Kinds.RegValue:
                    {
                        using(RegistryKey key = RegistryEx.GetRegistryKey(rule.Path))
                        {
                            if(key == null || key.GetValue(rule.ValueName) != null || IsEmptyApplication(rule.Path, key)) return false;
                        }
                        Registry.SetValue(rule.Path, rule.ValueName, "");
                        return true;
                    }
                case Kinds.BlockedGuid:
                    {
                        string name = rule.Guid.ToString("B");
                        if(IsGuidBlocked(rule.Guid)) return false;
                        foreach(string path in GuidBlockedList.BlockedPaths) Registry.SetValue(path, name, "");
                        NeedRestartExplorer = true;
                        return true;
                    }
                case Kinds.SendTo:
                    {
                        //软件更新时会删掉重建快捷方式，新建的没有隐藏属性
                        string path = Environment.ExpandEnvironmentVariables(rule.Path);
                        if(!FileOrDirExists(path)) return false;
                        FileAttributes attributes = File.GetAttributes(path);
                        if((attributes & FileAttributes.Hidden) != 0) return false;
                        File.SetAttributes(path, attributes | FileAttributes.Hidden);
                        return true;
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
                if(IsShellVerbClosed(key)) return false;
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
        /// ShellEx / ShellNew：启用位置又出现了同名键就挪回关闭位置；关闭位置已有的旧备份用软件新写的这份替换。
        /// ShellEx 还要看有没有换了键名、但 CLSID 相同的键，有就一起关掉，并给新键名单独记一条规则
        /// （旧键名的备份不动，用户在界面上还能打开）。
        /// </summary>
        private static bool ReapplyMoveKey(Rule rule, List<Rule> list, ref bool rulesChanged)
        {
            bool changed = false;
            if(KeyExists(rule.Path))
            {
                MoveKey(rule.Path, rule.DisabledPath);
                changed = true;
            }
            if(rule.Guid == Guid.Empty) return changed;

            string enabledParent = RegistryEx.GetParentPath(rule.Path);
            string disabledParent = RegistryEx.GetParentPath(rule.DisabledPath);
            List<string> names = GetSameGuidNames(enabledParent, rule.Guid, RegistryEx.GetKeyName(rule.Path));
            if(rule.KeepNames == null)
            {
                //旧版本存的规则没记过这些键名，分不清是用户留着的还是软件换名加的，先当成用户留着的
                rule.KeepNames = names;
                rulesChanged = true;
                return changed;
            }
            foreach(string name in names)
            {
                if(rule.KeepNames.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
                Rule newRule = new Rule
                {
                    Kind = Kinds.MoveKey,
                    Path = $@"{enabledParent}\{name}",
                    DisabledPath = $@"{disabledParent}\{name}",
                    Guid = rule.Guid,
                    KeepNames = rule.KeepNames.ToList(),
                    Text = rule.Text
                };
                if(list.Any(r => r.Id == newRule.Id)) continue;//已经有自己的规则，由那条规则处理
                MoveKey(newRule.Path, newRule.DisabledPath);
                list.Add(newRule);
                rulesChanged = changed = true;
            }
            return changed;
        }

        private static bool FileOrDirExists(string path) => File.Exists(path) || Directory.Exists(path);

        private static bool KeyExists(string path)
        {
            using(RegistryKey key = RegistryEx.GetRegistryKey(path)) return key != null;
        }

        private static void MoveKey(string src, string dst)
        {
            RegistryEx.DeleteKeyTree(dst);
            RegistryEx.MoveTo(src, dst);
            //HKCR 是 HKCU 与 HKLM 的合并视图，两边都有时一次只删掉 HKCU 那份
            if(KeyExists(src)) RegistryEx.DeleteKeyTree(src);
        }

        /// <summary>某个 ContextMenuHandlers / DragDropHandlers 下 CLSID 为 guid 的键名，不含 exceptName</summary>
        private static List<string> GetSameGuidNames(string handlersPath, Guid guid, string exceptName)
        {
            List<string> names = new List<string>();
            if(guid == Guid.Empty) return names;
            using(RegistryKey parentKey = RegistryEx.GetRegistryKey(handlersPath))
            {
                if(parentKey == null) return names;
                foreach(string name in parentKey.GetSubKeyNames())
                {
                    if(name.Equals(exceptName, StringComparison.OrdinalIgnoreCase)) continue;
                    if(GetHandlerGuid(parentKey, name) == guid) names.Add(name);
                }
            }
            return names;
        }

        /// <summary>ShellEx 处理程序的 CLSID：键的默认值，默认值不是 CLSID 时键名本身就是</summary>
        public static Guid GetHandlerGuid(RegistryKey parentKey, string name)
        {
            using(RegistryKey key = parentKey.OpenSubKey(name))
            {
                if(key == null) return Guid.Empty;
                if(!GuidEx.TryParse(key.GetValue("")?.ToString(), out Guid guid)) GuidEx.TryParse(name, out guid);
                return guid;
            }
        }

        #endregion

        #region 第一次运行：把当前已关闭的项记成规则

        private static readonly string[] ScenePaths =
        {
            ShellList.MENUPATH_FILE, ShellList.MENUPATH_FOLDER, ShellList.MENUPATH_DIRECTORY, ShellList.MENUPATH_BACKGROUND,
            ShellList.MENUPATH_DESKTOP, ShellList.MENUPATH_DRIVE, ShellList.MENUPATH_ALLOBJECTS, ShellList.MENUPATH_COMPUTER,
            ShellList.MENUPATH_RECYCLEBIN, ShellList.MENUPATH_LIBRARY, ShellList.MENUPATH_LIBRARY_BACKGROUND,
            ShellList.MENUPATH_LIBRARY_USER, LnkFilePath, ExeFilePath
        };
        public const string LnkFilePath = @"HKEY_CLASSES_ROOT\lnkfile";
        public const string ExeFilePath = @"HKEY_CLASSES_ROOT\exefile";

        /// <summary>所有会检查的场景：主页各页、快捷方式、可执行文件，以及 SystemFileAssociations 下的各扩展名、类型</summary>
        public static List<string> GetAllScenePaths()
        {
            List<string> scenes = ScenePaths.ToList();
            using(RegistryKey sfaKey = RegistryEx.GetRegistryKey(ShellList.SYSFILEASSPATH))
            {
                if(sfaKey != null) scenes.AddRange(sfaKey.GetSubKeyNames().Select(name => $@"{ShellList.SYSFILEASSPATH}\{name}"));
            }
            return scenes;
        }

        /// <summary>带 LegacyDisable / ProgrammaticAccessOnly / HideBasedOnVelocityId，不会显示</summary>
        public static bool IsVerbDisabled(RegistryKey verbKey)
            => verbKey.GetValue("LegacyDisable") != null || verbKey.GetValue("ProgrammaticAccessOnly") != null
                || (verbKey.GetValue("HideBasedOnVelocityId") is int id && id == 0x639bc8);

        private static List<Rule> ImportCurrentlyDisabled()
        {
            List<Rule> list = new List<Rule>();
            foreach(string scene in GetAllScenePaths())
            {
                //shellex：-ContextMenuHandlers / -DragDropHandlers 里的都是关掉的
                foreach(string[] parts in new[] { ShellExItem.CmhParts, ShellExItem.DdhParts })
                {
                    using(RegistryKey key = RegistryEx.GetRegistryKey($@"{scene}\ShellEx\{parts[1]}"))
                    {
                        if(key == null) continue;
                        foreach(string name in key.GetSubKeyNames())
                        {
                            Guid guid = GetHandlerGuid(key, name);
                            string text = guid != Guid.Empty ? GuidInfo.GetText(guid) : null;
                            list.Add(new Rule
                            {
                                Kind = Kinds.MoveKey,
                                Path = $@"{scene}\ShellEx\{parts[0]}\{name}",
                                DisabledPath = $@"{scene}\ShellEx\{parts[1]}\{name}",
                                Guid = guid,
                                KeepNames = GetSameGuidNames($@"{scene}\ShellEx\{parts[0]}", guid, name),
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
                            if(!IsVerbDisabled(verbKey)) continue;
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
                        list.Add(CreateBlockedGuidRule(guid));
                    }
                }
            }
            AddHiddenSendToItems(list);
            return list;
        }

        /// <summary>“发送到”文件夹里已经隐藏的项（desktop.ini 本来就是隐藏的，不算）</summary>
        private static void AddHiddenSendToItems(List<Rule> list)
        {
            try
            {
                foreach(FileSystemInfo info in new DirectoryInfo(Environment.ExpandEnvironmentVariables(SendToDir)).GetFileSystemInfos())
                {
                    if((info.Attributes & FileAttributes.Hidden) == 0) continue;
                    if(info.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    Rule rule = CreateSendToRule(info.FullName);
                    if(!list.Any(r => r.Id == rule.Id)) list.Add(rule);
                }
            }
            catch { }
        }

        /// <summary>命令指向的程序不在 Windows 目录（及 Program Files 下的 Windows 组件目录）里</summary>
        public static bool IsThirdPartyCommand(string command)
        {
            if(string.IsNullOrWhiteSpace(command)) return false;
            string path;
            try { path = ObjectPath.ExtractFilePath(Environment.ExpandEnvironmentVariables(command))?.Trim(); }
            catch { return false; }
            return IsThirdPartyFile(path);
        }

        /// <summary>文件不在 Windows 目录（及 Program Files 下的 Windows 组件目录）里</summary>
        public static bool IsThirdPartyFile(string path)
        {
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

        /// <summary>
        /// 当前配置目录、AppData 配置目录，以及和当前程序放在一起的其他版本的配置目录
        /// （如 ContextMenuManager\v3.3.3.1-xxxxxxx\net48\Config）
        /// </summary>
        private static List<string> GetConfigDirs()
        {
            List<string> dirs = new List<string> { AppConfig.ConfigDir, AppConfig.AppDataConfigDir };
            try
            {
                DirectoryInfo appDir = new DirectoryInfo(System.Windows.Forms.Application.StartupPath);
                if(appDir.Parent != null)
                {
                    dirs.AddRange(appDir.Parent.GetDirectories().Select(dir => $@"{dir.FullName}\Config"));
                    if(appDir.Parent.Parent != null)
                    {
                        foreach(DirectoryInfo dir in appDir.Parent.Parent.GetDirectories())
                            dirs.AddRange(new[] { "net48", "net40" }.Select(name => $@"{dir.FullName}\{name}\Config"));
                    }
                }
            }
            catch { }
            return dirs;
        }

        /// <summary>旧版本把规则存在各自的配置目录里，用最近修改的那份。没有返回 null</summary>
        private static List<Rule> LoadOldRules()
        {
            foreach(string path in GetConfigDirs().Select(dir => $@"{dir}\DisabledRules.xml").Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(File.Exists).OrderByDescending(path => File.GetLastWriteTimeUtc(path)))
            {
                try { return Load(path); }
                catch { }
            }
            return null;
        }

        /// <summary>读规则文件。文件损坏时抛 XmlException，由调用方处理</summary>
        private static List<Rule> Load(string path) => Load(path, out _);

        private static List<Rule> Load(string path, out int version)
        {
            version = 1;
            List<Rule> list = new List<Rule>();
            if(!File.Exists(path)) return list;
            XmlDocument doc = new XmlDocument();
            doc.Load(path);
            if(int.TryParse(doc.DocumentElement.GetAttribute("Version"), out int value)) version = value;
            foreach(XmlElement xe in doc.DocumentElement.ChildNodes.OfType<XmlElement>())
            {
                if(!Enum.IsDefined(typeof(Kinds), xe.GetAttribute("Kind"))) continue;
                Rule rule = new Rule
                {
                    Kind = (Kinds)Enum.Parse(typeof(Kinds), xe.GetAttribute("Kind")),
                    Path = NullIfEmpty(xe.GetAttribute("Path")),
                    DisabledPath = NullIfEmpty(xe.GetAttribute("DisabledPath")),
                    ValueName = NullIfEmpty(xe.GetAttribute("ValueName")),
                    Text = NullIfEmpty(xe.GetAttribute("Text")),
                    FailNotified = xe.GetAttribute("FailNotified") == "1"
                };
                if(GuidEx.TryParse(xe.GetAttribute("Guid"), out Guid guid)) rule.Guid = guid;
                //键名里不会有反斜杠，用它分隔
                if(xe.HasAttribute("KeepNames"))
                    rule.KeepNames = xe.GetAttribute("KeepNames").Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                if(!IsValid(rule) || list.Any(r => r.Id == rule.Id)) continue;
                list.Add(rule);
            }
            return list;
        }

        /// <summary>
        /// 规则文件普通权限就能改，而执行规则用的是管理员权限：只认本程序会写出的那几种形式，
        /// 免得被人拿来移动、改写别的注册表项
        /// </summary>
        private static bool IsValid(Rule rule)
        {
            const StringComparison cmp = StringComparison.OrdinalIgnoreCase;
            switch(rule.Kind)
            {
                case Kinds.BlockedGuid:
                    return rule.Guid != Guid.Empty;
                case Kinds.RegValue:
                    return rule.Path != null && rule.Path.StartsWith(RegistryEx.CLASSES_ROOT + "\\", cmp)
                        && OpenWithHandlers.NoOpenWith.Equals(rule.ValueName, cmp);
                case Kinds.SendTo:
                    //只认“发送到”文件夹里的文件
                    if(rule.Path == null || !rule.Path.StartsWith(SendToDir + "\\", cmp)) return false;
                    string fileName = rule.Path.Substring(SendToDir.Length + 1);
                    return fileName.Trim('.', ' ') != "" && !fileName.Contains("%") && fileName.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) < 0
                        && !fileName.Equals("desktop.ini", cmp);
                case Kinds.ShellVerb:
                    return rule.Path != null && RegistryEx.GetKeyName(RegistryEx.GetParentPath(rule.Path)).Equals("shell", cmp);
                case Kinds.MoveKey:
                    if(rule.Path == null || rule.DisabledPath == null) return false;
                    string name1 = RegistryEx.GetKeyName(rule.Path), name2 = RegistryEx.GetKeyName(rule.DisabledPath);
                    string parent1 = RegistryEx.GetParentPath(rule.Path), parent2 = RegistryEx.GetParentPath(rule.DisabledPath);
                    if(name1.Equals(ShellNewItem.SnParts[0], cmp) && name2.Equals(ShellNewItem.SnParts[1], cmp)) return parent1.Equals(parent2, cmp);
                    if(!name1.Equals(name2, cmp)) return false;
                    if(!RegistryEx.GetParentPath(parent1).Equals(RegistryEx.GetParentPath(parent2), cmp)) return false;
                    return new[] { ShellExItem.CmhParts, ShellExItem.DdhParts }.Any(parts =>
                        RegistryEx.GetKeyName(parent1).Equals(parts[0], cmp) && RegistryEx.GetKeyName(parent2).Equals(parts[1], cmp));
            }
            return false;
        }

        private static void Save()
        {
            Save(rules, RulesPath);
            rulesTime = File.GetLastWriteTimeUtc(RulesPath);
        }

        private static void Save(List<Rule> list, string path)
        {
            XmlDocument doc = new XmlDocument();
            doc.AppendChild(doc.CreateXmlDeclaration("1.0", "utf-8", null));
            doc.AppendChild(doc.CreateComment(" 关掉的右键菜单项。程序启动时会检查，被其他软件重新打开的会自动再关掉。在界面上重新打开某项，对应规则会自动删除。 "));
            XmlElement root = doc.CreateElement("DisabledRules");
            root.SetAttribute("Version", FileVersion.ToString());
            doc.AppendChild(root);
            foreach(Rule rule in list)
            {
                XmlElement xe = doc.CreateElement("Rule");
                xe.SetAttribute("Kind", rule.Kind.ToString());
                if(rule.Text != null) xe.SetAttribute("Text", rule.Text);
                if(rule.Path != null) xe.SetAttribute("Path", rule.Path);
                if(rule.DisabledPath != null) xe.SetAttribute("DisabledPath", rule.DisabledPath);
                if(rule.ValueName != null) xe.SetAttribute("ValueName", rule.ValueName);
                if(rule.Guid != Guid.Empty) xe.SetAttribute("Guid", rule.Guid.ToString("B"));
                if(rule.KeepNames != null) xe.SetAttribute("KeepNames", string.Join("\\", rule.KeepNames.ToArray()));
                if(rule.FailNotified) xe.SetAttribute("FailNotified", "1");
                root.AppendChild(xe);
            }
            SaveXml(doc, path);
        }

        /// <summary>先写临时文件再替换，写到一半断电也不会弄坏原来的文件</summary>
        public static void SaveXml(XmlDocument doc, string path)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            string tempPath = path + ".tmp";
            using(XmlTextWriter writer = new XmlTextWriter(tempPath, new UTF8Encoding(false)) { Formatting = Formatting.Indented })
            {
                doc.Save(writer);
            }
            if(File.Exists(path)) File.Replace(tempPath, path, null);
            else File.Move(tempPath, path);
        }

        private static string NullIfEmpty(string s) => string.IsNullOrEmpty(s) ? null : s;

        #endregion
    }
}
