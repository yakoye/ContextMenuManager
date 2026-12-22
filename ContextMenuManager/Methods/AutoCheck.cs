using BluePointLilac.Methods;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ContextMenuManager.Methods
{
    /// <summary>
    /// 不用打开程序的自动检查：计划任务在登录后、之后每隔几小时跑一次“ContextMenuManager.exe /autocheck”，
    /// 按 DisableRules 的规则把被其他软件重新打开的菜单项关掉，结果写进日志，没有界面。
    /// 任务用管理员权限运行，所以跑的是复制到 Program Files 里的程序：那里普通权限改不了，
    /// 直接跑“下载”目录里的程序等于让任何软件都能替换它来拿管理员权限；换新版本、删旧版本目录也不影响任务。
    /// </summary>
    static class AutoCheck
    {
        public const string Argument = "/autocheck";
        private const string TaskName = "ContextMenuManager AutoCheck";
        private const int MaxLogLines = 500;
        /// <summary>写在计划任务里的格式版本：没有的是只在每天中午检查的旧任务</summary>
        private const string TaskVersion = "2";

        /// <summary>可选的检查间隔（小时）</summary>
        public static readonly int[] Intervals = { 1, 3, 6, 24 };
        private const int DefaultInterval = 3;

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
                else if(DisableRules.LastReapplied.Count == 0 && DisableRules.LastFailed.Count == 0) WriteLog(AppString.Message.AutoCheckNothing);
                if(DisableRules.LastFailed.Count > 0)
                    WriteLog(AppString.Message.AutoCheckNotClosed.Replace("%s", string.Join("; ", DisableRules.LastFailed.Distinct().ToArray())));
                if(DisableRules.LastReapplied.Count > 0)
                {
                    string text = AppString.Message.AutoCheckClosed.Replace("%s", string.Join("; ", DisableRules.LastReapplied.Distinct().ToArray()));
                    if(DisableRules.NeedRestartExplorer) text += AppString.Message.AutoCheckNeedRestart;
                    WriteLog(text);
                }
                NotifyNewMenus();
                return 0;
            }
            catch(Exception e)
            {
                WriteLog(e.GetType().Name + ": " + e.Message);
                return 1;
            }
        }

        /// <summary>有软件新加了右键菜单时弹一次系统通知，在程序里处理之前不重复弹。只通知，不替用户关</summary>
        private static void NotifyNewMenus()
        {
            List<NewMenus.Item> items = NewMenus.FindNew(true);
            if(items.Count == 0) return;
            NewMenus.Resolve(items);
            NewMenus.MarkNotified(items);
            string[] names = items.Select(item => item.Text).Distinct().ToArray();
            WriteLog(AppString.Message.AutoCheckNewMenus.Replace("%s", string.Join("; ", names)));
            //通知正文最多 255 个字
            string text = string.Join("\n", names.Take(3).Select(name => name.Length > 40 ? name.Substring(0, 40) : name).ToArray());
            if(names.Length > 3) text += "\n…";
            ShowBalloon(AppString.Message.NewMenusFound.Replace("%n", names.Length.ToString()), $"{text}\n{AppString.Message.NewMenusOpenApp}");
        }

        private static void ShowBalloon(string title, string text)
        {
            using(NotifyIcon icon = new NotifyIcon())
            using(Timer timer = new Timer { Interval = 15000 })
            {
                icon.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                icon.Text = AppString.General.AppName;
                icon.Visible = true;
                icon.BalloonTipClosed += (sender, e) => Application.ExitThread();
                icon.BalloonTipClicked += (sender, e) => Application.ExitThread();
                timer.Tick += (sender, e) => Application.ExitThread();
                timer.Start();
                icon.ShowBalloonTip(10000, title, text, ToolTipIcon.Info);
                Application.Run();
                icon.Visible = false;
            }
        }

        private static void WriteLog(string text)
        {
            try
            {
                Directory.CreateDirectory(AppConfig.AppDataDir);
                List<string> lines = File.Exists(LogPath) ? File.ReadAllLines(LogPath).ToList() : new List<string>();
                //一天检查好几次，连续的“没有被重新打开的菜单项”只留最后一条，免得把有用的记录挤掉
                if(text == AppString.Message.AutoCheckNothing && lines.Count > 0 && lines[lines.Count - 1].EndsWith("  " + text))
                    lines.RemoveAt(lines.Count - 1);
                lines.Add($"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text}");
                File.WriteAllLines(LogPath, lines.Skip(Math.Max(0, lines.Count - MaxLogLines)).ToArray(), new UTF8Encoding(true));
            }
            catch { }
        }

        public static bool IsEnabled => RunSchtasks($"/query /tn \"{TaskName}\"", out _) == 0;

        /// <summary>现在设置的检查间隔（小时），没有开启时为默认值</summary>
        public static int Interval
        {
            get
            {
                string xml = GetCurrentTaskXml();
                if(!IsCurrentVersion(xml)) return DefaultInterval;
                Match match = Regex.Match(xml, @"<Interval>PT(\d+)H</Interval>");
                return match.Success ? int.Parse(match.Groups[1].Value) : 24;
            }
        }

        /// <summary>计划任务现在的内容，没有开启时为 null</summary>
        private static string GetCurrentTaskXml()
            => RunSchtasks($"/query /tn \"{TaskName}\" /xml", out string output) == 0 ? output : null;

        private static bool IsCurrentVersion(string xml) => xml != null && xml.Contains($"<Version>{TaskVersion}</Version>");

        /// <summary>复制程序并建立计划任务，失败抛异常</summary>
        public static void Enable(int interval)
        {
            CopyProgram();
            CreateTask(interval);
        }

        /// <summary>建立计划任务，已有的会替换掉</summary>
        public static void CreateTask(int interval)
        {
            string xmlPath = Path.GetTempFileName();
            try
            {
                File.WriteAllText(xmlPath, GetTaskXml(interval), Encoding.Unicode);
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
                //旧版本建的任务每天只检查一次，换成按间隔检查的
                string xml = GetCurrentTaskXml();
                if(xml != null && !IsCurrentVersion(xml)) CreateTask(DefaultInterval);
                if(File.GetLastWriteTimeUtc(CurrentExe) <= File.GetLastWriteTimeUtc(InstalledExe)) return;
                if(xml != null) CopyProgram();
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

        private static string GetTaskXml(int interval)
        {
            string sid;
            using(WindowsIdentity id = WindowsIdentity.GetCurrent()) sid = id.User.Value;
            //登录后等一分钟，让开机自启的软件先跑完；之后从零点起每隔几小时一次（每天一次的在中午），错过了（关机、睡眠）就在开机后补上
            string start = interval < 24 ? "00:00:00" : "12:00:00";
            string repetition = interval < 24 ? $@"<Repetition><Interval>PT{interval}H</Interval><Duration>P1D</Duration></Repetition>
      " : "";
            return $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo>
    <Version>{TaskVersion}</Version>
    <Description>{SecurityElement.Escape(AppString.Tip.AutoCheck.Replace("\r\n", " "))}</Description>
  </RegistrationInfo>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>{sid}</UserId>
      <Delay>PT1M</Delay>
    </LogonTrigger>
    <CalendarTrigger>
      {repetition}<StartBoundary>{DateTime.Today:yyyy-MM-dd}T{start}</StartBoundary>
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
