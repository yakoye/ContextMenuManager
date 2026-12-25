using BluePointLilac.Methods;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace ContextMenuManager.Methods
{
    /// <summary>某个扩展名“打开方式”菜单里的一个程序，以及让它出现在菜单里的注册表项</summary>
    sealed class OpenWithHandler
    {
        /// <summary>菜单里显示的名称</summary>
        public string Name { get; set; }
        /// <summary>程序完整路径；打包应用（UWP）没有可执行文件路径时为 null</summary>
        public string ExePath { get; set; }
        /// <summary>图标位置：普通程序为文件路径，打包应用为 @{...} 间接字符串</summary>
        public string IconLocation { get; set; }
        /// <summary>当前是否出现在系统的“打开方式”菜单里</summary>
        public bool Shown { get; set; }
        /// <summary>ProgID 或 Applications\xxx.exe 注册表项完整路径（HKEY_CLASSES_ROOT\...）</summary>
        public List<string> KeyPaths { get; } = new List<string>();
    }

    /// <summary>
    /// 列出扩展名的“打开方式”菜单项。显示哪些程序以系统接口 SHAssocEnumHandlers 为准（与资源管理器菜单一致），
    /// 再按程序路径对应回注册表里的 ProgID（OpenWithProgids、RegisteredApplications、UWP 的 AppX 项）
    /// 和 Applications\xxx.exe（OpenWithList、SupportedTypes）。
    /// 隐藏方式是给这些项加 NoOpenWith 值：只删 OpenWithProgids 里的条目不够，
    /// 像夸克这样在 RegisteredApplications 里登记过的程序还是会出现。
    /// </summary>
    static class OpenWithHandlers
    {
        public const string NoOpenWith = "NoOpenWith";
        private const string FileExtsPath = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts";

        public static List<OpenWithHandler> GetHandlers(string extension)
        {
            List<Candidate> candidates = GetCandidates(extension);
            List<OpenWithHandler> result = new List<OpenWithHandler>();
            HashSet<Candidate> matched = new HashSet<Candidate>();

            foreach(ShellHandler sh in EnumRecommendedHandlers(extension))
            {
                //名称为空的是程序文件已不存在的残留项，系统菜单里也不显示
                if(string.IsNullOrEmpty(sh.UIName)) continue;
                OpenWithHandler handler = new OpenWithHandler
                {
                    Name = sh.UIName,
                    ExePath = IsFilePath(sh.Name) ? sh.Name : null,
                    IconLocation = sh.IconLocation,
                    Shown = true
                };
                foreach(Candidate c in candidates)
                {
                    //打包应用没有程序路径，只能按名称对应；改过名的按改后的名称（默认动词上的 FriendlyAppName）对应
                    bool same = (handler.ExePath != null && PathEquals(c.ExePath, handler.ExePath))
                        || (!string.IsNullOrEmpty(c.AppName) && (c.AppName.Equals(sh.Name, StringComparison.OrdinalIgnoreCase)
                            || (c.IsPackaged && c.AppName.Equals(sh.UIName, StringComparison.OrdinalIgnoreCase))))
                        || (c.IsPackaged && !string.IsNullOrEmpty(c.CustomName) && c.CustomName.Equals(sh.UIName, StringComparison.OrdinalIgnoreCase));
                    if(!same) continue;
                    matched.Add(c);
                    //系统还在列出这个程序，说明让它出现的不是已带 NoOpenWith 的这一项
                    //（如 Windows 自带的 Applications\notepad.exe），算进来开关就会显示成关
                    if(c.Hidden) continue;
                    if(!handler.KeyPaths.Contains(c.KeyPath, StringComparer.OrdinalIgnoreCase)) handler.KeyPaths.Add(c.KeyPath);
                }
                result.Add(handler);
            }

            //已经被 NoOpenWith 隐藏的项不会再由系统接口列出，从注册表里找回来，方便重新显示
            foreach(var group in candidates.Where(c => c.Hidden && !matched.Contains(c))
                .GroupBy(c => c.ExePath ?? c.AppName ?? c.KeyPath, StringComparer.OrdinalIgnoreCase))
            {
                Candidate first = group.First();
                string exePath = group.Select(c => c.ExePath).FirstOrDefault(p => p != null);
                OpenWithHandler handler = new OpenWithHandler
                {
                    Name = group.Select(c => c.CustomName).FirstOrDefault(n => !string.IsNullOrEmpty(n))
                        ?? group.Select(c => c.AppName).FirstOrDefault(n => !string.IsNullOrEmpty(n)) ?? GetFileDescription(exePath) ?? RegistryEx.GetKeyName(first.KeyPath),
                    ExePath = exePath,
                    IconLocation = group.Select(c => c.IconLocation).FirstOrDefault(i => !string.IsNullOrEmpty(i)) ?? exePath,
                    Shown = false
                };
                //Windows 自带程序的 Applications 项本来就带 NoOpenWith，重新显示时不要动它，除非只有它
                List<Candidate> keys = group.Where(c => !(IsApplicationsKey(c.KeyPath) && IsWindowsProgram(c.ExePath))).ToList();
                if(keys.Count == 0) keys = group.ToList();
                handler.KeyPaths.AddRange(keys.Select(c => c.KeyPath).Distinct(StringComparer.OrdinalIgnoreCase));
                result.Add(handler);
            }
            return result;
        }

        private static bool IsWindowsProgram(string exePath)
            => !string.IsNullOrEmpty(exePath) && !DisableRules.IsThirdPartyCommand($"\"{exePath}\"");

        /// <summary>这一项是否没被 NoOpenWith 隐藏（所有相关注册表项都没有 NoOpenWith）</summary>
        public static bool IsVisible(IEnumerable<string> keyPaths)
        {
            return keyPaths.All(path => Registry.GetValue(path, NoOpenWith, null) == null);
        }

        public static void SetVisible(IEnumerable<string> keyPaths, bool visible)
        {
            foreach(string path in keyPaths)
            {
                if(visible)
                {
                    //HKCR 是 HKCU 与 HKLM 的合并视图，两边都删干净
                    string subPath = RegistryEx.GetPathWithoutRoot(path);
                    RegistryEx.DeleteValue(path, NoOpenWith);
                    RegistryEx.DeleteValue($@"HKEY_CURRENT_USER\Software\Classes\{subPath}", NoOpenWith);
                    RegistryEx.DeleteValue($@"HKEY_LOCAL_MACHINE\Software\Classes\{subPath}", NoOpenWith);
                }
                else
                {
                    using(RegistryKey key = RegistryEx.GetRegistryKey(path))
                    {
                        if(key == null) continue;//不新建注册表项
                    }
                    Registry.SetValue(path, NoOpenWith, "");
                }
            }
        }

        #region 重命名

        //菜单里的名称按下面的优先级取（在 180 上用 SHAssocEnumHandlers 实测）：
        //  ProgID\shell\<默认动词> 的 FriendlyAppName  —— 只影响这个 ProgID
        //  Applications\xxx.exe 的 FriendlyAppName      —— 影响所有用 xxx.exe 的项（不管装在哪个目录）
        //  MuiCache 里 “<exe 完整路径>.FriendlyAppName”  —— 按完整路径，是系统从 exe 版本信息读出的缓存
        //改名时把原来的值存到“值名.ContextMenuManagerOriginal”（原来没有就存空串），还原时放回去
        private const string FriendlyAppName = "FriendlyAppName";
        private const string OriginalNameSuffix = ".ContextMenuManagerOriginal";
        //改 Applications\xxx.exe 的名称时，同名的其他程序要把自己的名称固定住，免得跟着变；固定的名称另存一份，
        //用来区分是用户改的还是程序固定的
        private const string PinnedNameSuffix = ".ContextMenuManagerPinned";
        private const string MuiCachePath = @"HKEY_CURRENT_USER\Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache";

        private sealed class NameTarget
        {
            public string KeyPath;
            public string ValueName;
            public string BackupName => ValueName + OriginalNameSuffix;
            public string PinnedName => ValueName + PinnedNameSuffix;
        }

        private static bool IsApplicationsKey(string keyPath)
            => keyPath.IndexOf(@"\Applications\", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>改这一项的名称要写到哪里（由几个 ProgID 带进来的每个都要改）；为空表示不支持</summary>
        private static List<NameTarget> GetNameTargets(OpenWithHandler handler)
        {
            List<NameTarget> targets = handler.KeyPaths.Where(path => !IsApplicationsKey(path))
                .Select(GetProgIdTarget).Where(target => target != null).ToList();
            if(targets.Count > 0) return targets;
            string appKey = handler.KeyPaths.Find(IsApplicationsKey);
            if(appKey != null) targets.Add(new NameTarget { KeyPath = appKey, ValueName = FriendlyAppName });
            else if(handler.ExePath != null) targets.Add(new NameTarget { KeyPath = MuiCachePath, ValueName = handler.ExePath + "." + FriendlyAppName });
            return targets;
        }

        private static NameTarget GetProgIdTarget(string progIdPath)
        {
            string verbPath = GetDefaultVerbPath(progIdPath);
            return verbPath == null ? null : new NameTarget { KeyPath = verbPath, ValueName = FriendlyAppName };
        }

        /// <summary>ProgID 默认动词（shell 的默认值，没有就用 open 或第一个）的完整路径</summary>
        private static string GetDefaultVerbPath(string progIdPath)
        {
            using(RegistryKey shellKey = RegistryEx.GetRegistryKey($@"{progIdPath}\shell"))
            {
                if(shellKey == null) return null;
                List<string> verbs = shellKey.GetSubKeyNames().ToList();
                if(verbs.Count == 0) return null;
                string verb = shellKey.GetValue("")?.ToString();
                if(string.IsNullOrEmpty(verb) || !verbs.Contains(verb, StringComparer.OrdinalIgnoreCase))
                    verb = verbs.Find(v => v.Equals("open", StringComparison.OrdinalIgnoreCase)) ?? verbs[0];
                return $@"{progIdPath}\shell\{verb}";
            }
        }

        public static bool CanRename(OpenWithHandler handler) => GetNameTargets(handler).Count > 0;

        /// <summary>是否被用户改过名</summary>
        public static bool IsRenamed(OpenWithHandler handler) => GetNameTargets(handler).Any(IsRenamed);

        private static bool IsRenamed(NameTarget target)
        {
            if(GetValue(target, target.BackupName) == null) return false;
            string pinned = GetValue(target, target.PinnedName);
            return pinned == null || pinned != GetValue(target, target.ValueName);
        }

        /// <summary>改名：只改这一个程序，装在别处的同名程序（如两份 Typora.exe）保持原来的名称</summary>
        public static void Rename(OpenWithHandler handler, string newName)
        {
            foreach(NameTarget target in GetNameTargets(handler))
            {
                if(IsApplicationsKey(target.KeyPath)) RenameApplication(target, handler.ExePath, newName);
                else SetName(target, newName);
            }
            NotifyAssocChanged();
        }

        /// <summary>改 Applications\xxx.exe 的名称</summary>
        public static void RenameApplication(string appKeyPath, string exePath, string newName)
        {
            RenameApplication(new NameTarget { KeyPath = appKeyPath, ValueName = FriendlyAppName }, exePath, newName);
            NotifyAssocChanged();
        }

        private static void RenameApplication(NameTarget target, string exePath, string newName)
        {
            string appName = ResourceString.GetDirectString(GetValue(target, target.ValueName));
            foreach(InstalledProgram program in GetProgramsWithSameName(RegistryEx.GetKeyName(target.KeyPath)))
            {
                bool isSelf = PathEquals(program.ExePath, exePath);
                foreach(NameTarget progId in program.ProgIdPaths.Select(GetProgIdTarget).Where(t => t != null))
                {
                    if(isSelf)
                    {
                        //以前按扩展名单独改过名的，一起改成新的，不然那些扩展名还显示旧名称
                        if(IsRenamed(progId)) SetName(progId, newName);
                    }
                    else if(GetValue(progId, progId.ValueName) == null)
                    {
                        //没有自己的名称，会跟着 Applications\xxx.exe 变：把现在显示的名称固定下来
                        string name = !string.IsNullOrEmpty(appName) ? appName : GetFileDescription(program.ExePath);
                        if(name == null) continue;
                        SetName(progId, name);
                        Registry.SetValue(progId.KeyPath, progId.PinnedName, name);
                    }
                }
            }
            SetName(target, newName);
        }

        /// <summary>还原成改名前的名称</summary>
        public static void ResetName(OpenWithHandler handler)
        {
            foreach(NameTarget target in GetNameTargets(handler))
            {
                if(IsApplicationsKey(target.KeyPath)) ResetApplicationName(target, handler.ExePath);
                else ResetProgIdName(target, handler.ExePath);
            }
            NotifyAssocChanged();
        }

        public static bool IsApplicationRenamed(string appKeyPath)
            => IsRenamed(new NameTarget { KeyPath = appKeyPath, ValueName = FriendlyAppName });

        public static void ResetApplicationName(string appKeyPath, string exePath)
        {
            ResetApplicationName(new NameTarget { KeyPath = appKeyPath, ValueName = FriendlyAppName }, exePath);
            NotifyAssocChanged();
        }

        private static void ResetApplicationName(NameTarget target, string exePath)
        {
            RestoreName(target);
            foreach(InstalledProgram program in GetProgramsWithSameName(RegistryEx.GetKeyName(target.KeyPath)))
            {
                bool isSelf = PathEquals(program.ExePath, exePath);
                foreach(NameTarget progId in program.ProgIdPaths.Select(GetProgIdTarget).Where(t => t != null))
                {
                    //自己的一起还原；别的程序被固定的名称不用再固定，用户自己改过的留着
                    if(isSelf ? IsRenamed(progId) : GetValue(progId, progId.PinnedName) != null && !IsRenamed(progId)) RestoreName(progId);
                }
            }
        }

        private static void ResetProgIdName(NameTarget target, string exePath)
        {
            if(GetValue(target, target.BackupName) == null) return;
            //同名程序的 Applications\xxx.exe 还改着名时不能直接去掉自己的名称，否则会变成那个程序的名称
            if(exePath != null && GetValue(target, target.BackupName).Length == 0)
            {
                string appKeyPath = $@"{RegistryEx.CLASSES_ROOT}\Applications\{Path.GetFileName(exePath)}";
                string appExePath = GetKeyExePath(appKeyPath);
                if(appExePath != null && !PathEquals(appExePath, exePath) && IsApplicationRenamed(appKeyPath))
                {
                    string name = GetValue(target, target.PinnedName) ?? GetFileDescription(exePath);
                    if(name != null)
                    {
                        Registry.SetValue(target.KeyPath, target.ValueName, name);
                        Registry.SetValue(target.KeyPath, target.PinnedName, name);
                        return;
                    }
                }
            }
            RestoreName(target);
        }

        private static string GetValue(NameTarget target, string valueName)
            => Registry.GetValue(target.KeyPath, valueName, null)?.ToString();

        private static void SetName(NameTarget target, string name)
        {
            if(GetValue(target, target.BackupName) == null)
                Registry.SetValue(target.KeyPath, target.BackupName, GetValue(target, target.ValueName) ?? "");
            Registry.SetValue(target.KeyPath, target.ValueName, name);
        }

        private static void RestoreName(NameTarget target)
        {
            string original = GetValue(target, target.BackupName);
            if(original == null) return;
            //备份为空串表示原来没有这个值
            if(original.Length == 0) RegistryEx.DeleteValue(target.KeyPath, target.ValueName);
            else Registry.SetValue(target.KeyPath, target.ValueName, original);
            RegistryEx.DeleteValue(target.KeyPath, target.BackupName);
            if(GetValue(target, target.PinnedName) != null) RegistryEx.DeleteValue(target.KeyPath, target.PinnedName);
        }

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int wEventId, int uFlags, IntPtr dwItem1, IntPtr dwItem2);

        /// <summary>通知资源管理器文件关联变了，重新读取菜单名称</summary>
        private static void NotifyAssocChanged()
        {
            const int SHCNE_ASSOCCHANGED = 0x08000000;
            try { SHChangeNotify(SHCNE_ASSOCCHANGED, 0, IntPtr.Zero, IntPtr.Zero); } catch { }
        }

        #endregion

        #region 装在不同位置的同名程序

        //HKCR\Applications 按程序文件名登记，同一个文件名只有一项。电脑上装了两份 Typora.exe 时，
        //另一份只能从各扩展名登记的 ProgID 里找到

        private sealed class InstalledProgram
        {
            public string ExePath;
            public readonly List<string> ProgIdPaths = new List<string>();
        }

        /// <summary>各扩展名登记的 ProgID 对应的程序，按文件名分组。读过的留着，点刷新时清空</summary>
        private static Dictionary<string, List<InstalledProgram>> installedPrograms;
        private static readonly object installedProgramsLock = new object();

        public static void Prefetch() => GetProgramsWithSameName("");

        public static void ClearInstalledPrograms()
        {
            lock(installedProgramsLock) installedPrograms = null;
        }

        private static List<InstalledProgram> GetProgramsWithSameName(string exeName)
        {
            lock(installedProgramsLock)
            {
                if(installedPrograms == null) installedPrograms = ReadInstalledPrograms();
                return installedPrograms.TryGetValue(exeName, out List<InstalledProgram> programs) ? programs : new List<InstalledProgram>();
            }
        }

        /// <summary>和 Applications\xxx.exe 登记的程序同名、装在别处的其他程序</summary>
        public static List<OpenWithHandler> GetOtherPrograms(string appKeyPath, string exePath)
        {
            List<OpenWithHandler> handlers = new List<OpenWithHandler>();
            string exeName = RegistryEx.GetKeyName(appKeyPath);
            if(!exeName.Equals(Path.GetFileName(exePath), StringComparison.OrdinalIgnoreCase)) return handlers;
            string appName = ResourceString.GetDirectString(Registry.GetValue(appKeyPath, FriendlyAppName, null)?.ToString());
            foreach(InstalledProgram program in GetProgramsWithSameName(exeName))
            {
                if(PathEquals(program.ExePath, exePath) || !File.Exists(program.ExePath)) continue;
                List<NameTarget> targets = program.ProgIdPaths.Select(GetProgIdTarget).Where(t => t != null).ToList();
                OpenWithHandler handler = new OpenWithHandler
                {
                    Name = targets.Select(t => ResourceString.GetDirectString(GetValue(t, t.ValueName))).FirstOrDefault(n => !string.IsNullOrEmpty(n))
                        ?? (!string.IsNullOrEmpty(appName) ? appName : GetFileDescription(program.ExePath)),
                    ExePath = program.ExePath,
                    IconLocation = program.ExePath
                };
                handler.KeyPaths.AddRange(program.ProgIdPaths);
                handler.Shown = IsVisible(handler.KeyPaths);
                handlers.Add(handler);
            }
            return handlers;
        }

        private static Dictionary<string, List<InstalledProgram>> ReadInstalledPrograms()
        {
            HashSet<string> progIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using(RegistryKey fileExtsKey = RegistryEx.GetRegistryKey(FileExtsPath)) AddProgIds(progIds, fileExtsKey, false);
            //HKCR 合并视图读起来慢得多，分别读两边
            foreach(RegistryKey root in new[] { Registry.CurrentUser, Registry.LocalMachine })
                using(RegistryKey classesKey = root.OpenSubKey(@"Software\Classes")) AddProgIds(progIds, classesKey, true);
            foreach(RegistryKey root in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                using(RegistryKey raKey = root.OpenSubKey(@"Software\RegisteredApplications"))
                {
                    if(raKey == null) continue;
                    foreach(string name in raKey.GetValueNames())
                    {
                        string capPath = raKey.GetValue(name)?.ToString();
                        if(string.IsNullOrEmpty(capPath)) continue;
                        using(RegistryKey key = root.OpenSubKey($@"{capPath}\FileAssociations") ?? Registry.LocalMachine.OpenSubKey($@"{capPath}\FileAssociations"))
                        {
                            if(key == null) continue;
                            foreach(string ext in key.GetValueNames())
                                if(key.GetValue(ext) is string progId && progId.Length > 0) progIds.Add(progId);
                        }
                    }
                }
            }

            Dictionary<string, List<InstalledProgram>> dic = new Dictionary<string, List<InstalledProgram>>(StringComparer.OrdinalIgnoreCase);
            //只需要 Applications 里有同名项的
            HashSet<string> appNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddSubKeyNames(appNames, $@"{RegistryEx.CLASSES_ROOT}\Applications");
            //有的软件在 ProgID 的位置写了 Applications\xxx.exe，不算。有一千多项，几个线程一起读
            var keys = progIds.Where(id => id.IndexOf('\\') < 0).OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
                .AsParallel().AsOrdered().WithDegreeOfParallelism(4)
                .Select(id => $@"{RegistryEx.CLASSES_ROOT}\{id}")
                .Select(path => new { KeyPath = path, ExePath = GetKeyExePath(path, appNames) })
                .Where(key => IsFilePath(key.ExePath)).ToList();
            foreach(var key in keys)
            {
                string keyPath = key.KeyPath, exePath = key.ExePath;
                exePath = Environment.ExpandEnvironmentVariables(exePath.Trim('"'));
                string exeName;
                try { exeName = Path.GetFileName(exePath); }
                catch { continue; }
                if(!dic.TryGetValue(exeName, out List<InstalledProgram> programs)) dic.Add(exeName, programs = new List<InstalledProgram>());
                InstalledProgram program = programs.Find(p => PathEquals(p.ExePath, exePath));
                if(program == null) programs.Add(program = new InstalledProgram { ExePath = exePath });
                program.ProgIdPaths.Add(keyPath);
            }
            return dic;
        }

        /// <summary>收集 parentKey 下各扩展名登记的 ProgID</summary>
        private static void AddProgIds(HashSet<string> progIds, RegistryKey parentKey, bool withDefault)
        {
            if(parentKey == null) return;
            foreach(string ext in parentKey.GetSubKeyNames())
            {
                if(!ext.StartsWith(".")) continue;
                try
                {
                    using(RegistryKey extKey = parentKey.OpenSubKey(ext))
                    using(RegistryKey progIdsKey = extKey?.OpenSubKey("OpenWithProgids"))
                    {
                        if(withDefault && extKey?.GetValue("") is string defProgId && defProgId.Length > 0) progIds.Add(defProgId);
                        if(progIdsKey == null) continue;
                        foreach(string name in progIdsKey.GetValueNames()) if(name.Length > 0) progIds.Add(name);
                    }
                }
                catch(System.Security.SecurityException) { }
            }
        }

        private static string GetKeyExePath(string keyPath, HashSet<string> exeNames = null)
        {
            try
            {
                using(RegistryKey key = RegistryEx.GetRegistryKey(keyPath)) return key == null ? null : GetCommandFilePath(key, exeNames);
            }
            catch { return null; }
        }

        #endregion

        #region 注册表候选项

        private sealed class Candidate
        {
            public string KeyPath;
            public string ExePath;
            /// <summary>ProgID 默认动词上的 FriendlyAppName（重命名后的名称）</summary>
            public string CustomName;
            public string AppName;
            public string IconLocation;
            public bool IsPackaged;
            public bool Hidden;
        }

        private static List<Candidate> GetCandidates(string extension)
        {
            List<Candidate> list = new List<Candidate>();
            HashSet<string> progIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> appNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string root = RegistryEx.CLASSES_ROOT;

            string defProgId = Registry.GetValue($@"{root}\{extension}", "", null)?.ToString();
            if(!string.IsNullOrEmpty(defProgId)) progIds.Add(defProgId);
            AddValueNames(progIds, $@"{root}\{extension}\OpenWithProgids");
            AddValueNames(progIds, $@"{FileExtsPath}\{extension}\OpenWithProgids");
            AddValueNames(progIds, $@"{root}\SystemFileAssociations\{extension}\OpenWithProgids");
            foreach(string rootName in new[] { "HKEY_CURRENT_USER", "HKEY_LOCAL_MACHINE" })
            {
                using(RegistryKey raKey = RegistryEx.GetRegistryKey($@"{rootName}\Software\RegisteredApplications"))
                {
                    if(raKey == null) continue;
                    foreach(string name in raKey.GetValueNames())
                    {
                        string capPath = raKey.GetValue(name)?.ToString();
                        if(string.IsNullOrEmpty(capPath)) continue;
                        string progId = Registry.GetValue($@"{rootName}\{capPath}\FileAssociations", extension, null)?.ToString();
                        if(string.IsNullOrEmpty(progId) && rootName == "HKEY_CURRENT_USER")
                            progId = Registry.GetValue($@"HKEY_LOCAL_MACHINE\{capPath}\FileAssociations", extension, null)?.ToString();
                        if(!string.IsNullOrEmpty(progId)) progIds.Add(progId);
                    }
                }
            }

            AddSubKeyNames(appNames, $@"{root}\{extension}\OpenWithList");
            AddSubKeyNames(appNames, $@"{root}\SystemFileAssociations\{extension}\OpenWithList");
            string perceivedType = Registry.GetValue($@"{root}\{extension}", "PerceivedType", null)?.ToString();
            if(!string.IsNullOrEmpty(perceivedType)) AddSubKeyNames(appNames, $@"{root}\SystemFileAssociations\{perceivedType}\OpenWithList");
            using(RegistryKey key = RegistryEx.GetRegistryKey($@"{FileExtsPath}\{extension}\OpenWithList"))
            {
                if(key != null)
                {
                    foreach(string name in key.GetValueNames())
                    {
                        if(name.Equals("MRUList", StringComparison.OrdinalIgnoreCase)) continue;
                        string value = key.GetValue(name)?.ToString();
                        if(!string.IsNullOrEmpty(value) && value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) appNames.Add(value);
                    }
                }
            }
            using(RegistryKey appsKey = RegistryEx.GetRegistryKey($@"{root}\Applications"))
            {
                if(appsKey != null)
                {
                    foreach(string name in appsKey.GetSubKeyNames())
                    {
                        if(appNames.Contains(name)) continue;
                        using(RegistryKey stKey = appsKey.OpenSubKey($@"{name}\SupportedTypes"))
                        {
                            if(stKey != null && stKey.GetValueNames().Contains(extension, StringComparer.OrdinalIgnoreCase)) appNames.Add(name);
                        }
                    }
                }
            }

            foreach(string progId in progIds)
            {
                Candidate c = ReadCandidate($@"{root}\{progId}", false);
                if(c != null) list.Add(c);
            }
            foreach(string appName in appNames)
            {
                Candidate c = ReadCandidate($@"{root}\Applications\{appName}", true);
                if(c != null) list.Add(c);
            }
            return list;
        }

        private static Candidate ReadCandidate(string keyPath, bool isApplication)
        {
            try
            {
                using(RegistryKey key = RegistryEx.GetRegistryKey(keyPath))
                {
                    if(key == null) return null;
                    Candidate c = new Candidate
                    {
                        KeyPath = keyPath,
                        Hidden = key.GetValue(NoOpenWith) != null,
                        ExePath = GetCommandFilePath(key)
                    };
                    if(isApplication)
                    {
                        c.AppName = ResourceString.GetDirectString(key.GetValue("FriendlyAppName")?.ToString());
                    }
                    else
                    {
                        string verbPath = GetDefaultVerbPath(keyPath);
                        if(verbPath != null) c.CustomName = Registry.GetValue(verbPath, FriendlyAppName, null)?.ToString();
                        using(RegistryKey appKey = key.OpenSubKey("Application"))
                        {
                            if(appKey != null)
                            {
                                c.AppName = ResourceString.GetDirectString(appKey.GetValue("ApplicationName")?.ToString());
                                c.IconLocation = appKey.GetValue("ApplicationIcon")?.ToString();
                                c.IsPackaged = appKey.GetValue("AppUserModelID") != null;
                            }
                        }
                    }
                    if(string.IsNullOrEmpty(c.IconLocation))
                    {
                        using(RegistryKey iconKey = key.OpenSubKey("DefaultIcon"))
                            c.IconLocation = iconKey?.GetValue("")?.ToString();
                    }
                    if(c.ExePath == null && string.IsNullOrEmpty(c.AppName)) return null;
                    return c;
                }
            }
            catch { return null; }
        }

        /// <summary>取 shell 下默认动词（没有就用 open 或第一个）的命令里的程序路径</summary>
        /// <param name="exeNames">只要这些文件名的程序，其他的不去解析路径（解析要查找文件，慢）；为 null 时不限</param>
        private static string GetCommandFilePath(RegistryKey key, HashSet<string> exeNames = null)
        {
            using(RegistryKey shellKey = key.OpenSubKey("shell"))
            {
                if(shellKey == null) return null;
                List<string> verbs = shellKey.GetSubKeyNames().ToList();
                if(verbs.Count == 0) return null;
                string verb = shellKey.GetValue("")?.ToString();
                if(string.IsNullOrEmpty(verb) || !verbs.Contains(verb, StringComparer.OrdinalIgnoreCase))
                    verb = verbs.Find(v => v.Equals("open", StringComparison.OrdinalIgnoreCase)) ?? verbs[0];
                string command = Registry.GetValue($@"{shellKey.Name}\{verb}\command", "", null)?.ToString();
                if(string.IsNullOrEmpty(command)) return null;
                //绝大多数命令是 "程序路径" "%1"，直接取引号里的，不用逐段试
                if(command[0] == '"')
                {
                    int end = command.IndexOf('"', 1);
                    string path = end > 1 ? Environment.ExpandEnvironmentVariables(command.Substring(1, end - 1)) : null;
                    if(path != null && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && IsFilePath(path))
                    {
                        if(exeNames != null && !exeNames.Contains(Path.GetFileName(path))) return null;
                        string name = Path.GetFileName(path);
                        //rundll32 这类代为启动的，要看后面的参数
                        if(!name.Equals("rundll32.exe", StringComparison.OrdinalIgnoreCase) && !name.Equals("cmd.exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path)) return path;
                    }
                }
                if(exeNames != null && !System.Text.RegularExpressions.Regex.Matches(command, @"[^\\/:""]+?\.exe", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                    .Cast<System.Text.RegularExpressions.Match>().Any(match => exeNames.Contains(match.Value.Trim()))) return null;
                //不带引号的命令（如 C:\x\tizumark.exe "%1"）提取出的路径末尾会带空格
                try { return ObjectPath.ExtractFilePath(command)?.Trim(); }
                catch { return null; }
            }
        }

        private static void AddValueNames(HashSet<string> set, string regPath)
        {
            using(RegistryKey key = RegistryEx.GetRegistryKey(regPath))
            {
                if(key == null) return;
                foreach(string name in key.GetValueNames())
                    if(!string.IsNullOrEmpty(name)) set.Add(name);
            }
        }

        private static void AddSubKeyNames(HashSet<string> set, string regPath)
        {
            using(RegistryKey key = RegistryEx.GetRegistryKey(regPath))
            {
                if(key == null) return;
                foreach(string name in key.GetSubKeyNames()) set.Add(name);
            }
        }

        private static bool IsFilePath(string path)
        {
            try { return !string.IsNullOrEmpty(path) && Path.IsPathRooted(path); }
            catch { return false; }
        }

        private static bool PathEquals(string a, string b)
        {
            if(string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            a = Environment.ExpandEnvironmentVariables(a.Trim().Trim('"'));
            b = Environment.ExpandEnvironmentVariables(b.Trim().Trim('"'));
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private static string GetFileDescription(string exePath)
        {
            if(exePath == null || !File.Exists(exePath)) return null;
            string desc = FileVersionInfo.GetVersionInfo(exePath).FileDescription;
            return string.IsNullOrEmpty(desc) ? Path.GetFileName(exePath) : desc;
        }

        #endregion

        #region SHAssocEnumHandlers

        private sealed class ShellHandler
        {
            public string Name;
            public string UIName;
            public string IconLocation;
        }

        private const int ASSOC_FILTER_RECOMMENDED = 0x2;

        [ComImport, Guid("F04061AC-1659-4a3f-A954-775AA57FC083"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAssocHandler
        {
            [PreserveSig] int GetName([MarshalAs(UnmanagedType.LPWStr)] out string ppsz);
            [PreserveSig] int GetUIName([MarshalAs(UnmanagedType.LPWStr)] out string ppsz);
            [PreserveSig] int GetIconLocation([MarshalAs(UnmanagedType.LPWStr)] out string ppszPath, out int pIndex);
            [PreserveSig] int IsRecommended();
            [PreserveSig] int MakeDefault([MarshalAs(UnmanagedType.LPWStr)] string pszDescription);
            [PreserveSig] int Invoke(IntPtr pdo);
            [PreserveSig] int CreateInvoker(IntPtr pdo, out IntPtr ppInvoker);
        }

        [ComImport, Guid("973810ae-9599-4b88-9e4d-6ee98c9552da"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IEnumAssocHandlers
        {
            [PreserveSig] int Next(int celt, [MarshalAs(UnmanagedType.Interface)] out IAssocHandler rgelt, out int pceltFetched);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHAssocEnumHandlers(string pszExtra, int afFilter, out IEnumAssocHandlers ppEnumHandler);

        private static List<ShellHandler> EnumRecommendedHandlers(string extension)
        {
            List<ShellHandler> list = new List<ShellHandler>();
            //Vista 之前没有这个接口
            if(Environment.OSVersion.Version.Major < 6) return list;
            IEnumAssocHandlers enumHandlers = null;
            try
            {
                if(SHAssocEnumHandlers(extension, ASSOC_FILTER_RECOMMENDED, out enumHandlers) != 0 || enumHandlers == null) return list;
                while(enumHandlers.Next(1, out IAssocHandler handler, out int fetched) == 0 && fetched == 1)
                {
                    try
                    {
                        //ASSOC_FILTER_RECOMMENDED 并不会过滤掉“其他程序”，要逐个看 IsRecommended（S_OK 才在菜单里）
                        if(handler.IsRecommended() != 0) continue;
                        handler.GetName(out string name);
                        handler.GetUIName(out string uiName);
                        handler.GetIconLocation(out string iconPath, out int iconIndex);
                        string iconLocation = string.IsNullOrEmpty(iconPath) ? null
                            : (iconPath.StartsWith("@") ? iconPath : $"{iconPath},{iconIndex}");
                        list.Add(new ShellHandler { Name = name, UIName = uiName, IconLocation = iconLocation });
                    }
                    finally { Marshal.ReleaseComObject(handler); }
                }
            }
            catch { }
            finally { if(enumHandlers != null) Marshal.ReleaseComObject(enumHandlers); }
            return list;
        }

        #endregion
    }
}
