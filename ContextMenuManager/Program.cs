using BluePointLilac.Methods;
using ContextMenuManager.Methods;
using System;
using System.Windows.Forms;

namespace ContextMenuManager
{
    //兼容.Net3.5和.Net4.0，兼容Vista - Win11
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            //计划任务的自动检查：没有界面，检查完就退出，要放在单实例判断之前
            if(args.Length > 0 && args[0].Equals(AutoCheck.Argument, StringComparison.OrdinalIgnoreCase))
            {
                AppString.LoadStrings();
                return AutoCheck.Run();
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if(SingleInstance.IsRunning()) return 0;
            AppString.LoadStrings();
            Updater.PeriodicUpdate();
            XmlDicHelper.ReloadDics();
            //百度网盘、夸克、WPS 等更新后会把关掉的右键菜单重新打开，启动时按保存的规则再关一遍
            DisableRules.ApplyOnStartup();
            new Action(AutoCheck.UpdateProgram).BeginInvoke(null, null);
            Application.Run(new MainForm());
            return 0;
        }
    }
}