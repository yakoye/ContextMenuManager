using BluePointLilac.Controls;
using BluePointLilac.Methods;
using ContextMenuManager.Methods;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ContextMenuManager.Controls
{
    sealed class AppSettingBox : MyList
    {
        public AppSettingBox()
        {
            this.SuspendLayout();
            this.Font = SystemFonts.MenuFont;
            this.Font = new Font(this.Font.FontFamily, this.Font.Size + 1F);
            mliConfigDir.AddCtrs(new Control[] { cmbConfigDir, btnConfigDir });
            mliBackup.AddCtrs(new Control[] { chkBackup, btnBackupDir });
            mliUpdate.AddCtrs(new Control[] { cmbUpdate, btnUpdate });
            mliAutoCheck.AddCtrs(new Control[] { chkAutoCheck, cmbAutoCheck, btnAutoCheckLog });
            mliNewMenus.AddCtr(chkNewMenus);
            mliClassicMenu.AddCtr(chkClassicMenu);
            mliRules.AddCtrs(new Control[] { btnImportRules, btnExportRules, btnViewRules });
            mliTopMost.AddCtr(chkTopMost);
            mliProtect.AddCtr(chkProtect);
            mliEngine.AddCtr(cmbEngine);
            mliWinXSortable.AddCtr(chkWinXSortable);
            mliShowFilePath.AddCtr(chkShowFilePath);
            mliOpenMoreRegedit.AddCtr(chkOpenMoreRegedit);
            mliOpenMoreExplorer.AddCtr(chkOpenMoreExplorer);
            mliHideDisabledItems.AddCtr(chkHideDisabledItems);
            mliHideSysStoreItems.AddCtr(chkHideSysStoreItems);

            ToolTipBox.SetToolTip(chkAutoCheck, AppString.Tip.AutoCheck);
            ToolTipBox.SetToolTip(cmbAutoCheck, AppString.Tip.AutoCheckInterval);
            ToolTipBox.SetToolTip(btnAutoCheckLog, AppString.Tip.AutoCheckLog);
            ToolTipBox.SetToolTip(chkNewMenus, AppString.Tip.NewMenus);
            ToolTipBox.SetToolTip(chkClassicMenu, AppString.Tip.ClassicMenu);
            ToolTipBox.SetToolTip(btnExportRules, AppString.Tip.ExportRules);
            ToolTipBox.SetToolTip(btnImportRules, AppString.Tip.ImportRules);
            ToolTipBox.SetToolTip(btnViewRules, AppString.Tip.ViewRules);
            ToolTipBox.SetToolTip(btnUpdate, AppString.Tip.ImmediatelyCheck);
            ToolTipBox.SetToolTip(cmbConfigDir, AppString.Tip.ConfigPath);
            ToolTipBox.SetToolTip(btnConfigDir, AppString.Menu.FileLocation);
            ToolTipBox.SetToolTip(btnBackupDir, AppString.Menu.FileLocation);

            cmbConfigDir.Items.AddRange(new[] { AppString.Other.AppDataDir, AppString.Other.AppDir });
            cmbEngine.Items.AddRange(AppConfig.EngineUrlsDic.Keys.ToArray());
            cmbEngine.Items.Add(AppString.Other.CustomEngine);
            cmbUpdate.Items.AddRange(new[] { AppString.Other.OnceAWeek, AppString.Other.OnceAMonth,
                AppString.Other.OnceASeason, AppString.Other.NeverCheck });

            cmbAutoCheck.Items.AddRange(AutoCheck.Intervals.Select(hours => hours < 24
                ? AppString.Other.EveryNHours.Replace("%n", hours.ToString()) : AppString.Other.OnceADay).ToArray());

            cmbConfigDir.Width = cmbEngine.Width = cmbUpdate.Width = cmbAutoCheck.Width = 120.DpiZoom();
            cmbConfigDir.DropDownStyle = cmbEngine.DropDownStyle = cmbUpdate.DropDownStyle = cmbAutoCheck.DropDownStyle
                = ComboBoxStyle.DropDownList;
            cmbConfigDir.AutosizeDropDownWidth();
            cmbEngine.AutosizeDropDownWidth();
            cmbUpdate.AutosizeDropDownWidth();
            cmbAutoCheck.AutosizeDropDownWidth();

            btnUpdate.MouseDown += (sender, e) =>
            {
                this.Cursor = Cursors.WaitCursor;
                Updater.Update(true);
                this.Cursor = Cursors.Default;
            };
            btnConfigDir.MouseDown += (sender, e) => ExternalProgram.OpenDirectory(AppConfig.ConfigDir);
            btnBackupDir.MouseDown += (sender, e) => ExternalProgram.OpenDirectory(AppConfig.BackupDir);
            chkBackup.CheckChanged += () => AppConfig.AutoBackup = chkBackup.Checked;
            chkProtect.CheckChanged += () => AppConfig.ProtectOpenItem = chkProtect.Checked;
            chkWinXSortable.CheckChanged += () => AppConfig.WinXSortable = chkWinXSortable.Checked;
            chkOpenMoreRegedit.CheckChanged += () => AppConfig.OpenMoreRegedit = chkOpenMoreRegedit.Checked;
            chkTopMost.CheckChanged += () => AppConfig.TopMost = this.FindForm().TopMost = chkTopMost.Checked;
            chkOpenMoreExplorer.CheckChanged += () => AppConfig.OpenMoreExplorer = chkOpenMoreExplorer.Checked;
            chkHideDisabledItems.CheckChanged += () => AppConfig.HideDisabledItems = chkHideDisabledItems.Checked;
            chkHideSysStoreItems.CheckChanged += () => AppConfig.HideSysStoreItems = chkHideSysStoreItems.Checked;
            chkAutoCheck.CheckChanged += () => ChangeAutoCheck();
            chkNewMenus.CheckChanged += () => NewMenus.IsNotifyEnabled = chkNewMenus.Checked;
            chkClassicMenu.CheckChanged += () => ChangeClassicMenu();
            btnExportRules.Click += (sender, e) => ExportRules();
            btnImportRules.Click += (sender, e) => ImportRules();
            btnViewRules.Click += (sender, e) => (this.FindForm() as MainForm)?.JumpToRulesPage();
            btnAutoCheckLog.MouseDown += (sender, e) => OpenAutoCheckLog();
            chkShowFilePath.CheckChanged += () => AppConfig.ShowFilePath = chkShowFilePath.Checked;
            cmbAutoCheck.SelectionChangeCommitted += (sender, e) => { if(chkAutoCheck.Checked) ChangeAutoCheck(); };
            cmbUpdate.SelectionChangeCommitted += (sender, e) => ChangeUpdateFrequency();
            cmbConfigDir.SelectionChangeCommitted += (sender, e) => ChangeConfigDir();
            cmbEngine.SelectionChangeCommitted += (sender, e) => ChangeEngineUrl();
            this.ResumeLayout();
        }

        readonly MyListItem mliConfigDir = new MyListItem
        {
            Text = AppString.Other.ConfigPath
        };
        readonly ComboBox cmbConfigDir = new ComboBox();
        readonly PictureButton btnConfigDir = new PictureButton(AppImage.Open);

        readonly MyListItem mliAutoCheck = new MyListItem
        {
            Text = AppString.Other.AutoCheck,
            //计划任务的 XML 格式从 Vista 开始支持
            Visible = WinOsVersion.Current >= WinOsVersion.Vista
        };
        readonly MyCheckBox chkAutoCheck = new MyCheckBox();
        readonly ComboBox cmbAutoCheck = new ComboBox();
        readonly PictureButton btnAutoCheckLog = new PictureButton(AppImage.Open);

        readonly MyListItem mliNewMenus = new MyListItem
        {
            Text = AppString.Other.NewMenus
        };
        readonly MyCheckBox chkNewMenus = new MyCheckBox();

        readonly MyListItem mliClassicMenu = new MyListItem
        {
            Text = AppString.Other.ClassicMenu,
            Visible = ClassicMenu.IsSupported
        };
        readonly MyCheckBox chkClassicMenu = new MyCheckBox();

        readonly MyListItem mliRules = new MyListItem
        {
            Text = AppString.Other.DisabledRules
        };
        readonly Button btnExportRules = new Button { Text = AppString.Other.Export, AutoSize = true, Cursor = Cursors.Hand };
        readonly Button btnViewRules = new Button { Text = AppString.Other.ViewRules, AutoSize = true, Cursor = Cursors.Hand };
        readonly Button btnImportRules = new Button { Text = AppString.Other.Import, AutoSize = true, Cursor = Cursors.Hand };

        readonly MyListItem mliBackup = new MyListItem
        {
            Text = AppString.Other.AutoBackup
        };
        readonly MyCheckBox chkBackup = new MyCheckBox();
        readonly PictureButton btnBackupDir = new PictureButton(AppImage.Open);

        readonly MyListItem mliUpdate = new MyListItem
        {
            Text = AppString.Other.SetUpdateFrequency
        };
        readonly ComboBox cmbUpdate = new ComboBox();
        readonly PictureButton btnUpdate = new PictureButton(AppImage.CheckUpdate);

        readonly MyListItem mliTopMost = new MyListItem
        {
            Text = AppString.Other.TopMost
        };
        readonly MyCheckBox chkTopMost = new MyCheckBox();

        readonly MyListItem mliProtect = new MyListItem
        {
            Text = AppString.Other.ProtectOpenItem
        };
        readonly MyCheckBox chkProtect = new MyCheckBox();

        readonly MyListItem mliEngine = new MyListItem
        {
            Text = AppString.Other.WebSearchEngine
        };
        readonly ComboBox cmbEngine = new ComboBox();

        readonly MyListItem mliShowFilePath = new MyListItem
        {
            Text = AppString.Other.ShowFilePath
        };
        readonly MyCheckBox chkShowFilePath = new MyCheckBox();

        readonly MyListItem mliOpenMoreRegedit = new MyListItem
        {
            Text = AppString.Other.OpenMoreRegedit
        };
        readonly MyCheckBox chkOpenMoreRegedit = new MyCheckBox();

        readonly MyListItem mliOpenMoreExplorer = new MyListItem
        {
            Text = AppString.Other.OpenMoreExplorer
        };
        readonly MyCheckBox chkOpenMoreExplorer = new MyCheckBox();

        readonly MyListItem mliHideDisabledItems = new MyListItem
        {
            Text = AppString.Other.HideDisabledItems
        };
        readonly MyCheckBox chkHideDisabledItems = new MyCheckBox();

        readonly MyListItem mliWinXSortable = new MyListItem
        {
            Text = AppString.Other.WinXSortable,
            Visible = WinOsVersion.Current >= WinOsVersion.Win8
        };
        readonly MyCheckBox chkWinXSortable = new MyCheckBox();

        readonly MyListItem mliHideSysStoreItems = new MyListItem
        {
            Text = AppString.Other.HideSysStoreItems,
            Visible = WinOsVersion.Current >= WinOsVersion.Win7
        };
        readonly MyCheckBox chkHideSysStoreItems = new MyCheckBox();

        public override void ClearItems()
        {
            this.Controls.Clear();
        }

        public void LoadItems()
        {
            this.AddItems(new[] { mliConfigDir, mliAutoCheck, mliNewMenus, mliRules, mliClassicMenu, mliUpdate, mliEngine, mliBackup, mliTopMost, mliProtect, mliShowFilePath,
                mliHideDisabledItems, mliHideSysStoreItems, mliOpenMoreRegedit, mliOpenMoreExplorer, mliWinXSortable });
            foreach(MyListItem item in this.Controls) item.HasImage = false;
            cmbConfigDir.SelectedIndex = AppConfig.SaveToAppDir ? 1 : 0;
            chkAutoCheck.SetCheckedSilently(AutoCheck.IsEnabled);
            SelectAutoCheckInterval();
            chkNewMenus.SetCheckedSilently(NewMenus.IsNotifyEnabled);
            chkClassicMenu.SetCheckedSilently(ClassicMenu.IsEnabled);
            cmbUpdate.SelectedIndex = GetUpdateSelectIndex();
            cmbEngine.SelectedIndex = GetEngineSelectIndex();
            chkBackup.Checked = AppConfig.AutoBackup;
            chkTopMost.Checked = this.FindForm().TopMost;
            chkProtect.Checked = AppConfig.ProtectOpenItem;
            chkWinXSortable.Checked = AppConfig.WinXSortable;
            chkShowFilePath.Checked = AppConfig.ShowFilePath;
            chkOpenMoreRegedit.Checked = AppConfig.OpenMoreRegedit;
            chkOpenMoreExplorer.Checked = AppConfig.OpenMoreExplorer;
            chkHideDisabledItems.Checked = AppConfig.HideDisabledItems;
            chkHideSysStoreItems.Checked = AppConfig.HideSysStoreItems;
        }

        private void ChangeAutoCheck()
        {
            this.Cursor = Cursors.WaitCursor;
            try
            {
                if(chkAutoCheck.Checked) AutoCheck.Enable(AutoCheck.Intervals[cmbAutoCheck.SelectedIndex]);
                else AutoCheck.Disable();
            }
            catch(System.Exception e)
            {
                AppMessageBox.Show(AppString.Message.AutoCheckFailed + "\r\n" + e.Message);
            }
            chkAutoCheck.SetCheckedSilently(AutoCheck.IsEnabled);
            //没改成功时选回原来的间隔；关闭时保留选的，再打开时用
            if(chkAutoCheck.Checked) SelectAutoCheckInterval();
            this.Cursor = Cursors.Default;
        }

        private void SelectAutoCheckInterval()
            => cmbAutoCheck.SelectedIndex = System.Math.Max(0, System.Array.IndexOf(AutoCheck.Intervals, AutoCheck.Interval));

        private void ChangeClassicMenu()
        {
            try
            {
                ClassicMenu.IsEnabled = chkClassicMenu.Checked;
                ExplorerRestarter.Show();
            }
            catch(System.Exception e) { AppMessageBox.Show(e.Message); }
            chkClassicMenu.SetCheckedSilently(ClassicMenu.IsEnabled);
        }

        private void ExportRules()
        {
            if(DisableRules.Count == 0)
            {
                AppMessageBox.Show(AppString.Message.ExportNoRules, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using(SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "XML|*.xml";
                dlg.FileName = $"{AppString.Other.RulesFileName}-{System.Environment.MachineName}-{System.DateTime.Now:yyyyMMdd}.xml";
                if(dlg.ShowDialog(this.FindForm()) != DialogResult.OK) return;
                try
                {
                    DisableRules.Export(dlg.FileName);
                    AppMessageBox.Show(AppString.Message.ExportSucceeded.Replace("%n", DisableRules.Count.ToString()) + "\r\n" + dlg.FileName,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch(System.Exception e) { AppMessageBox.Show(e.Message); }
            }
        }

        private void ImportRules()
        {
            string filePath;
            using(OpenFileDialog dlg = new OpenFileDialog { Filter = "XML|*.xml" })
            {
                if(dlg.ShowDialog(this.FindForm()) != DialogResult.OK) return;
                filePath = dlg.FileName;
            }
            try
            {
                var imported = DisableRules.ReadExported(filePath);
                var newRules = DisableRules.GetMissing(imported);
                if(newRules.Count == 0)
                {
                    AppMessageBox.Show(AppString.Message.ImportNothingNew.Replace("%n", imported.Count.ToString()), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                string names = string.Join("\n", newRules.Select(rule => rule.Text ?? rule.Path).Distinct().Take(15).Select(text => "  · " + text).ToArray());
                if(newRules.Select(rule => rule.Text ?? rule.Path).Distinct().Count() > 15) names += "\n  …";
                if(AppMessageBox.Show(AppString.Message.ImportConfirm.Replace("%n", newRules.Count.ToString()).Replace("%s", names),
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                this.Cursor = Cursors.WaitCursor;
                int notFound = DisableRules.Import(newRules);
                this.Cursor = Cursors.Default;
                if(DisableRules.NeedRestartExplorer) ExplorerRestarter.Show();
                string result = AppString.Message.ImportSucceeded.Replace("%n", newRules.Count.ToString())
                    .Replace("%c", DisableRules.LastReapplied.Count.ToString()).Replace("%m", notFound.ToString());
                if(DisableRules.LastFailed.Count > 0) result += "\n\n" + AppString.Message.CloseFailed
                    .Replace("%s", string.Join("\n", DisableRules.LastFailed.Distinct().Select(text => "  · " + text).ToArray()));
                AppMessageBox.Show(result, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch(System.FormatException) { AppMessageBox.Show(AppString.Message.ImportInvalidFile); }
            catch(System.Exception e) { AppMessageBox.Show(e.Message); }
            finally { this.Cursor = Cursors.Default; }
        }

        private static void OpenAutoCheckLog()
        {
            if(!File.Exists(AutoCheck.LogPath))
            {
                AppMessageBox.Show(AppString.Message.AutoCheckNoLog, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using(System.Diagnostics.Process.Start("notepad.exe", $"\"{AutoCheck.LogPath}\"")) { }
        }

        private void ChangeConfigDir()
        {
            string newPath = (cmbConfigDir.SelectedIndex == 0) ? AppConfig.AppDataConfigDir : AppConfig.AppConfigDir;
            if(newPath == AppConfig.ConfigDir) return;
            if(AppMessageBox.Show(AppString.Message.RestartApp, MessageBoxButtons.OKCancel) != DialogResult.OK)
            {
                cmbConfigDir.SelectedIndex = AppConfig.SaveToAppDir ? 1 : 0;
            }
            else
            {
                DirectoryEx.CopyTo(AppConfig.ConfigDir, newPath);
                Directory.Delete(AppConfig.ConfigDir, true);
                SingleInstance.Restart();
            }
        }

        private void ChangeEngineUrl()
        {
            if(cmbEngine.SelectedIndex < cmbEngine.Items.Count - 1)
            {
                AppConfig.EngineUrl = AppConfig.EngineUrlsDic[cmbEngine.Text];
            }
            else
            {
                using(InputDialog dlg = new InputDialog())
                {
                    dlg.Text = AppConfig.EngineUrl;
                    dlg.Title = AppString.Other.SetCustomEngine;
                    if(dlg.ShowDialog() == DialogResult.OK) AppConfig.EngineUrl = dlg.Text;
                    cmbEngine.SelectedIndex = GetEngineSelectIndex();
                }
            }
        }

        private void ChangeUpdateFrequency()
        {
            int day = 30;
            switch(cmbUpdate.SelectedIndex)
            {
                case 0:
                    day = 7; break;
                case 2:
                    day = 90; break;
                case 3:
                    day = -1; break;
            }
            AppConfig.UpdateFrequency = day;
        }

        private int GetUpdateSelectIndex()
        {
            int index = 1;
            switch(AppConfig.UpdateFrequency)
            {
                case 7:
                    index = 0; break;
                case 90:
                    index = 2; break;
                case -1:
                    index = 3; break;
            }
            return index;
        }

        private int GetEngineSelectIndex()
        {
            string[] urls = AppConfig.EngineUrlsDic.Values.ToArray();
            for(int i = 0; i < urls.Length; i++)
            {
                if(AppConfig.EngineUrl.Equals(urls[i])) return i;
            }
            return cmbEngine.Items.Count - 1;
        }
    }
}