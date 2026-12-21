using BluePointLilac.Methods;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;

namespace ContextMenuManager.Methods
{
    /// <summary>打包应用（含百度网盘这类“稀疏包”）在 Win11 新式右键菜单里注册的一个菜单项</summary>
    sealed class PackagedMenu
    {
        public string PackageFullName { get; set; }
        public string DisplayName { get; set; }
        /// <summary>@{包全名?ms-resource://...} 形式的图标，解析后是图片路径</summary>
        public string LogoIndirect { get; set; }
        public Guid Clsid { get; set; }
        /// <summary>菜单出现的对象类型：*、Directory、Directory\Background、Drive 等</summary>
        public List<string> ItemTypes { get; } = new List<string>();
        public string DllPath { get; set; }
    }

    /// <summary>
    /// 从打包应用的 AppxManifest.xml 里找 windows.fileExplorerContextMenus 扩展。
    /// 这类菜单不在 shell/shellex 注册表项里，原来只能靠词典（UwpModeItemsDic.xml）收录的少数几个，
    /// 百度网盘的“上传到百度网盘”就不在其中。禁用方式与词典项相同：CLSID 加入 Shell Extensions\Blocked。
    /// </summary>
    static class PackagedMenus
    {
        private const string PackagedComPath = @"HKEY_CLASSES_ROOT\PackagedCom\Package";
        private const string RepositoryPath = @"HKEY_CLASSES_ROOT\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

        private static List<PackagedMenu> cache;
        private static readonly object cacheLock = new object();

        /// <summary>刷新时清掉缓存，下次重新扫描</summary>
        public static void Reset()
        {
            lock(cacheLock) cache = null;
        }

        public static List<PackagedMenu> GetAll()
        {
            lock(cacheLock)
            {
                if(cache == null) cache = Scan();
                return cache;
            }
        }

        private static List<PackagedMenu> Scan()
        {
            List<PackagedMenu> list = new List<PackagedMenu>();
            //Win11 之前没有新式右键菜单
            if(Environment.OSVersion.Version.Major < 10) return list;
            try
            {
                using(RegistryKey comKey = RegistryEx.GetRegistryKey(PackagedComPath))
                {
                    if(comKey == null) return list;
                    foreach(string fullName in comKey.GetSubKeyNames())
                    {
                        try { list.AddRange(ReadPackage(fullName)); }
                        catch { }
                    }
                }
            }
            catch { }
            return list;
        }

        private static IEnumerable<PackagedMenu> ReadPackage(string fullName)
        {
            using(RegistryKey repoKey = RegistryEx.GetRegistryKey($@"{RepositoryPath}\{fullName}"))
            {
                //PackagedCom 里会留着旧版本的包名，仓库里没有的就是没装
                if(repoKey == null) yield break;
                string rootFolder = repoKey.GetValue("PackageRootFolder")?.ToString();
                string manifestPath = null;
                foreach(string dir in new[] { rootFolder,
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), $@"WindowsApps\{fullName}") })
                {
                    if(string.IsNullOrEmpty(dir)) continue;
                    string path = Path.Combine(dir, "AppxManifest.xml");
                    if(File.Exists(path)) { manifestPath = path; break; }
                }
                if(manifestPath == null) yield break;
                string text = File.ReadAllText(manifestPath);
                if(text.IndexOf("fileExplorerContextMenus", StringComparison.OrdinalIgnoreCase) < 0) yield break;

                XmlDocument doc = new XmlDocument();
                doc.LoadXml(text);
                string identityName = fullName.Split('_')[0];
                string displayName = ResolveText(fullName, repoKey.GetValue("DisplayName")?.ToString());
                if(string.IsNullOrEmpty(displayName))
                    displayName = ResolveText(fullName, doc.SelectSingleNode("//*[local-name()='Properties']/*[local-name()='DisplayName']")?.InnerText);
                if(string.IsNullOrEmpty(displayName)) displayName = identityName;
                string logo = doc.SelectSingleNode("//*[local-name()='Properties']/*[local-name()='Logo']")?.InnerText;
                string logoIndirect = string.IsNullOrEmpty(logo) ? null
                    : $"@{{{fullName}?ms-resource://{identityName}/Files/{logo.Replace('\\', '/')}}}";

                Dictionary<Guid, PackagedMenu> menus = new Dictionary<Guid, PackagedMenu>();
                foreach(XmlElement itemType in doc.SelectNodes("//*[local-name()='FileExplorerContextMenus']//*[local-name()='ItemType']"))
                {
                    string type = itemType.GetAttribute("Type");
                    foreach(XmlNode node in itemType.ChildNodes)
                    {
                        if(!(node is XmlElement verb)) continue;
                        if(!GuidEx.TryParse(verb.GetAttribute("Clsid"), out Guid clsid)) continue;
                        if(!menus.TryGetValue(clsid, out PackagedMenu menu))
                        {
                            menu = new PackagedMenu
                            {
                                PackageFullName = fullName,
                                DisplayName = displayName,
                                LogoIndirect = logoIndirect,
                                Clsid = clsid,
                                DllPath = GetDllPath(doc, clsid, rootFolder)
                            };
                            menus.Add(clsid, menu);
                        }
                        if(!menu.ItemTypes.Contains(type, StringComparer.OrdinalIgnoreCase)) menu.ItemTypes.Add(type);
                    }
                }
                foreach(PackagedMenu menu in menus.Values) yield return menu;
            }
        }

        private static string ResolveText(string fullName, string value)
        {
            if(string.IsNullOrEmpty(value)) return null;
            if(value.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
                value = ResourceString.GetDirectString($"@{{{fullName}?{value}}}");
            else if(value.StartsWith("@")) value = ResourceString.GetDirectString(value);
            return string.IsNullOrEmpty(value) ? null : value;
        }

        private static string GetDllPath(XmlDocument doc, Guid clsid, string rootFolder)
        {
            foreach(XmlElement cls in doc.SelectNodes("//*[local-name()='ComServer']//*[local-name()='Class']"))
            {
                if(!GuidEx.TryParse(cls.GetAttribute("Id"), out Guid id) || id != clsid) continue;
                string path = cls.GetAttribute("Path");
                if(string.IsNullOrEmpty(path) || string.IsNullOrEmpty(rootFolder)) return null;
                return Path.Combine(rootFolder, path);
            }
            return null;
        }
    }
}
