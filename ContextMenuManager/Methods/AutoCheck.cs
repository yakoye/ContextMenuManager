using BluePointLilac.Methods;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace ContextMenuManager.Methods
{
    /// <summary>
    /// 不用打开程序的自动检查：计划任务在登录后和每天各跑一次“ContextMenuManager.exe /autocheck”，
    /// 按 DisableRules 的规则把被其他软件重新打开的菜单项关掉，结果写进日志，没有界面。
    /// 任务用管理员权限运行，所以跑的是复制到 Program Files 里的程序：那里普通权限改不了，
    /// 直接跑“下载”目录里的程序等于让任何软件都能替换它来拿管理员权限；换新版本、删旧版本目录也不影响任务。
    /// </summary>
    static class AutoCheck
    {
        public const string Argument = "/autocheck";
        private const string TaskName = "ContextMenuManager AutoCheck";
        private const int MaxLogLines = 500;

        private static readonly string InstallDir = $@"{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)}\ContextMenuManager";
        private static readonly string InstalledExe = $@"{InstallDir}\ContextMenuManager.exe";
        private static string CurrentExe => System.Windows.Forms.Application.ExecutablePath;
        public static string LogPath => $@"{AppConfig.AppDataDir}\AutoCheck.log";

        /// <summary>计划任务执行的入口，返回进程退出代码</summary>
        public static int Run()
        {
            try
            {
                if(!DisableRules.ApplySilently()) WriteLog(AppString.Message.AutoCheckNoRules);
                else if(DisableRules.LastReapplied.Count == 0) WriteLog(AppString.Message.AutoCheckNothing);
                else
                {
                    string text = AppString.Message.AutoCheckClosed.Replace("%s", string.Join("; ", DisableRules.LastReapplied.Distinct().ToArray()));
                    if(DisableRules.NeedRestartExplorer) text += AppString.Message.AutoCheckNeedRestart;
                    WriteLog(text);
                }
                return 0;
            }
            catch(Exception e)
            {
                WriteLog(e.GetType().Name + ": " + e.Message);
                return 1;
            }
        }

        private static void WriteLog(string text)
        {
            try
            {
                Directory.CreateDirectory(AppConfig.AppDataDir);
                List<string> lines = File.Exists(LogPath) ? File.ReadAllLines(LogPath).ToList() : new List<string>();
                lines.Add($"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text}");
                File.WriteAllLines(LogPath, lines.Skip(Math.Max(0, lines.Count - MaxLogLines)).ToArray(), new UTF8Encoding(true));
            }
            catch { }
        }

        public static bool IsEnabled => RunSchtasks($"/query /tn \"{TaskName}\"", out _) == 0;

        /// <summary>复制程序并建立计划任务，失败抛异常</summary>
        public static void Enable()
        {
            CopyProgram();
            string xmlPath = Path.GetTempFileName();
            try
            {
                File.WriteAllText(xmlPath, GetTaskXml(), Encoding.Unicode);
                if(RunSchtasks($"/create /f /tn \"{TaskName}\" /xml \"{xmlPath}\"", out string output) != 0)
                    throw new InvalidOperationException(output.Trim());
            }
            finally { File.Delete(xmlPath); }
        }

        /// <summary>删除计划任务和复制过去的程序，失败抛异常。规则和日志留着</summary>
        public static void Disable()
        {
            if(IsEnabled && RunSchtasks($"/delete /f /tn \"{TaskName}\"", out string output) != 0)
                throw new InvalidOperationException(output.Trim());
            if(IsRunningInstalledExe) return;
            try
            {
                foreach(string path in new[] { InstalledExe, InstalledExe + ".config" }) File.Delete(path);
                if(Directory.Exists(InstallDir) && Directory.GetFileSystemEntries(InstallDir).Length == 0) Directory.Delete(InstallDir);
            }
            catch { }//正好在运行时删不掉，留着也不会再执行
        }

        /// <summary>打开了新版本：已开启自动检查时，把 Program Files 里那份也换成新的</summary>
        public static void UpdateProgram()
        {
            try
            {
                if(!File.Exists(InstalledExe) || IsRunningInstalledExe) return;
                if(File.GetLastWriteTimeUtc(CurrentExe) <= File.GetLastWriteTimeUtc(InstalledExe)) return;
                if(IsEnabled) CopyProgram();
            }
            catch { }
        }

        private static bool IsRunningInstalledExe => CurrentExe.Equals(InstalledExe, StringComparison.OrdinalIgnoreCase);

        private static void CopyProgram()
        {
            if(IsRunningInstalledExe) return;
            Directory.CreateDirectory(InstallDir);
            File.Copy(CurrentExe, InstalledExe, true);
            if(File.Exists(CurrentExe + ".config")) File.Copy(CurrentExe + ".config", InstalledExe + ".config", true);
        }

        private static string GetTaskXml()
        {
            string sid;
            using(WindowsIdentity id = WindowsIdentity.GetCurrent()) sid = id.User.Value;
            //登录后等一分钟，让开机自启的软件先跑完；每天中午一次，错过了（关机、睡眠）就在开机后补上
            return $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo>
    <Description>{SecurityElement.Escape(AppString.Tip.AutoCheck.Replace("\r\n", " "))}</Description>
  </RegistrationInfo>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>{sid}</UserId>
      <Delay>PT1M</Delay>
    </LogonTrigger>
    <CalendarTrigger>
      <StartBoundary>{DateTime.Today:yyyy-MM-dd}T12:00:00</StartBoundary>
      <Enabled>true</Enabled>
      <ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay>
    </CalendarTrigger>
  </Triggers>
  <Principals>
    <Principal id=""Author"">
      <UserId>{sid}</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <StartWhenAvailable>true</StartWhenAvailable>
    <ExecutionTimeLimit>PT5M</ExecutionTimeLimit>
    <Enabled>true</Enabled>
  </Settings>
  <Actions Context=""Author"">
    <Exec>
      <Command>{SecurityElement.Escape(InstalledExe)}</Command>
      <Arguments>{Argument}</Arguments>
    </Exec>
  </Actions>
</Task>";
        }

        private static int RunSchtasks(string arguments, out string output)
        {
            using(Process process = new Process())
            {
                process.StartInfo = new ProcessStartInfo($@"{Environment.SystemDirectory}\schtasks.exe", arguments)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                StringBuilder sb = new StringBuilder();
                process.OutputDataReceived += (sender, e) => { lock(sb) sb.AppendLine(e.Data); };
                process.ErrorDataReceived += (sender, e) => { lock(sb) sb.AppendLine(e.Data); };
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                process.WaitForExit();
                output = sb.ToString();
                return process.ExitCode;
            }
        }
    }
}
