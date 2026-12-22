using BluePointLilac.Controls;
using BluePointLilac.Methods;
using System;
using System.IO;
using System.Net;
using System.Windows.Forms;

namespace ContextMenuManager.Methods
{
    sealed class Updater
    {
        /// <summary>定期检查更新</summary>
        public static void PeriodicUpdate()
        {
            int day = AppConfig.UpdateFrequency;
            if(day == -1) return;//自动检测更新频率为-1则从不自动检查更新
            //如果上次检测更新时间加上时间间隔早于或等于今天以前就进行更新操作
            DateTime time = AppConfig.LastCheckUpdateTime.AddDays(day);
            //time = DateTime.Today;//测试用
            if(time <= DateTime.Today) new Action<bool>(Update).BeginInvoke(false, null, null);
        }

        /// <summary>
        /// 更新字典和语言文件。不更新程序本身：自己的仓库没有发布 Release，
        /// 原作者仓库的 Release 会把这个版本的功能覆盖掉
        /// </summary>
        /// <param name="isManual">是否为手动点击更新</param>
        public static void Update(bool isManual)
        {
            AppConfig.LastCheckUpdateTime = DateTime.Today;
            switch(CheckRepo())
            {
                case RepoStates.Usable:
                    UpdateText(isManual); break;
                case RepoStates.LocalIsNewer:
                    if(isManual) AppMessageBox.Show(AppString.Message.DicIsLatest, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    break;
                case RepoStates.Unreachable:
                    if(isManual) AppMessageBox.Show(AppString.Message.WebDataReadFailed);
                    break;
            }
        }

        private enum RepoStates { Usable, LocalIsNewer, Unreachable }

        /// <summary>
        /// 仓库里有没有这个程序编译时的提交：没有说明这个版本还没推送，仓库里的文件比程序自带的旧，不能拿来覆盖
        /// </summary>
        private static RepoStates CheckRepo()
        {
            if(!System.Text.RegularExpressions.Regex.IsMatch(BuildInfo.Commit, "^[0-9a-f]{40}$")) return RepoStates.LocalIsNewer;
            using(UAWebClient client = new UAWebClient())
            {
                try
                {
                    client.DownloadString($"{AppConfig.GithubCommitApi}/{BuildInfo.Commit}");
                    return RepoStates.Usable;
                }
                catch(WebException e)
                {
                    int code = e.Response is HttpWebResponse response ? (int)response.StatusCode : 0;
                    return code == 404 || code == 422 ? RepoStates.LocalIsNewer : RepoStates.Unreachable;
                }
            }
        }

        /// <summary>更新程序字典</summary>
        /// <param name="isManual">是否为手动点击更新</param>
        private static void UpdateText(bool isManual)
        {
            string dirUrl;
            string[] filePaths;
            void WriteFiles(string dirName, out string succeeded, out string failed)
            {
                succeeded = failed = "";
                foreach(string filePath in filePaths)
                {
                    using(UAWebClient client = new UAWebClient())
                    {
                        string fileUrl = $"{dirUrl}/{Path.GetFileName(filePath)}";
                        var func = new Func<string, string, bool>(client.WebStringToFile);
                        bool flag = func.EndInvoke(func.BeginInvoke(filePath, fileUrl, null, null));
                        string item = "\r\n ● " + Path.GetFileName(filePath);
                        if(flag) succeeded += item;
                        else failed += item;
                    }
                }
                dirName = "\r\n\r\n" + dirName + ":";
                if(succeeded != "") succeeded = dirName + succeeded;
                if(failed != "") failed = dirName + failed;
            }

            dirUrl = AppConfig.GithubTexts;
            filePaths = new[]
            {
                AppConfig.WebGuidInfosDic, AppConfig.WebEnhanceMenusDic,
                AppConfig.WebDetailedEditDic, AppConfig.WebUwpModeItemsDic
            };
            WriteFiles("Dictionaries", out string succeeded1, out string failed1);

            dirUrl = AppConfig.GithubLangsRawDir;
            filePaths = Directory.GetFiles(AppConfig.LangsDir, "*.ini");
            WriteFiles("Languages", out string succeeded2, out string failed2);

            if(isManual)
            {
                string failed = failed1 + failed2;
                string succeeded = succeeded1 + succeeded2;
                if(failed != "") AppMessageBox.Show(AppString.Message.WebDataReadFailed + failed);
                if(succeeded != "") AppMessageBox.Show(AppString.Message.DicUpdateSucceeded + succeeded,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }
}