using BluePointLilac.Methods;
using Microsoft.Win32;
using System;
using System.Linq;

namespace ContextMenuManager.Methods
{
    /// <summary>
    /// Win11 右键直接显示经典（完整）菜单：在 HKCU 里用空的 InprocServer32 盖住新式菜单的 COM 类，系统就退回经典菜单。
    /// 2026 年 11 月的更新（KB5132061，24H2 / 25H2 / 26H2）换了新的菜单类，只盖原来那个不再有效，要两个一起盖。
    /// 微软没有正式的设置，以后的更新还可能让它失效。
    /// </summary>
    static class ClassicMenu
    {
        private const string MenuClsid = "{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";
        private const string NewMenuClsid = "{51668040-5e31-4023-bbe3-149163bd80f1}";
        private const string ClsidPath = @"Software\Classes\CLSID";

        public static bool IsSupported => WinOsVersion.Current >= WinOsVersion.Win11;

        /// <summary>系统里有新的菜单类时两个都要盖住，更早的系统只有原来那个</summary>
        private static string[] Clsids
        {
            get
            {
                if(WinOsVersion.Current < WinOsVersion.Win11_24H2) return new[] { MenuClsid };
                using(RegistryKey key = Registry.LocalMachine.OpenSubKey($@"{ClsidPath}\{NewMenuClsid}\InprocServer32"))
                    return key == null ? new[] { MenuClsid } : new[] { MenuClsid, NewMenuClsid };
            }
        }

        public static bool IsEnabled
        {
            get => IsSupported && Clsids.All(IsOverridden);
            set
            {
                if(value)
                {
                    foreach(string clsid in Clsids)
                    {
                        using(RegistryKey key = Registry.CurrentUser.CreateSubKey($@"{ClsidPath}\{clsid}\InprocServer32")) key.SetValue("", "");
                    }
                }
                else
                {
                    foreach(string clsid in new[] { MenuClsid, NewMenuClsid }) if(IsOverridden(clsid)) Remove(clsid);
                }
            }
        }

        private static bool IsOverridden(string clsid)
        {
            using(RegistryKey key = Registry.CurrentUser.OpenSubKey($@"{ClsidPath}\{clsid}\InprocServer32"))
                return key?.GetValue("") is string value && value == "";
        }

        /// <summary>只删 InprocServer32；上一级没有别的内容时才一起删</summary>
        private static void Remove(string clsid)
        {
            using(RegistryKey parent = Registry.CurrentUser.OpenSubKey(ClsidPath, true))
            {
                using(RegistryKey key = parent.OpenSubKey(clsid, true))
                {
                    key.DeleteSubKeyTree("InprocServer32", false);
                    if(key.SubKeyCount > 0 || key.ValueCount > 0) return;
                }
                parent.DeleteSubKey(clsid, false);
            }
        }
    }
}
