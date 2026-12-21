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
                    bool same = (handler.ExePath != null && PathEquals(c.ExePath, handler.ExePath))
                        || (!string.IsNullOrEmpty(c.AppName) && (c.AppName.Equals(sh.Name, StringComparison.OrdinalIgnoreCase)
                            || (c.IsPackaged && c.AppName.Equals(sh.UIName, StringComparison.OrdinalIgnoreCase))));
                    if(same && !handler.KeyPaths.Contains(c.KeyPath, StringComparer.OrdinalIgnoreCase))
                    {
                        handler.KeyPaths.Add(c.KeyPath);
                        matched.Add(c);
                    }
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
                    Name = group.Select(c => c.AppName).FirstOrDefault(n => !string.IsNullOrEmpty(n)) ?? GetFileDescription(exePath) ?? RegistryEx.GetKeyName(first.KeyPath),
                    ExePath = exePath,
                    IconLocation = group.Select(c => c.IconLocation).FirstOrDefault(i => !string.IsNullOrEmpty(i)) ?? exePath,
                    Shown = false
                };
                handler.KeyPaths.AddRange(group.Select(c => c.KeyPath).Distinct(StringComparer.OrdinalIgnoreCase));
                result.Add(handler);
            }
            return result;
        }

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

        #region 注册表候选项

        private sealed class Candidate
        {
            public string KeyPath;
            public string ExePath;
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
        private static string GetCommandFilePath(RegistryKey key)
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
