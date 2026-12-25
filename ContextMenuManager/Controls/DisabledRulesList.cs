using BluePointLilac.Controls;
using BluePointLilac.Methods;
using ContextMenuManager.Methods;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ContextMenuManager.Controls
{
    /// <summary>“关闭记录”页：列出每条记录和现在的状态，可以删掉不要的、重新检查、把以前删除过的补进来</summary>
    sealed class DisabledRulesList : MyList
    {
        private MyListItem summaryItem;

        public void LoadItems()
        {
            this.AddSummaryItem();
            this.AddBackupsItem();
            foreach(var pair in DisableRules.GetAll().Select(rule => new { Rule = rule, State = GetState(rule) })
                //没关掉的排最前面，系统里没有的排最后
                .OrderBy(p => p.State == DisableRules.RuleStates.Open ? 0 : p.State == DisableRules.RuleStates.Closed ? 1 : 2)
                .ThenBy(p => p.Rule.Text, StringComparer.CurrentCultureIgnoreCase))
            {
                DisabledRuleItem item = new DisabledRuleItem(pair.Rule, pair.State);
                item.Remove += () => RemoveItem(item);
                this.AddItem(item);
            }
            UpdateSummary();
        }

        private static DisableRules.RuleStates GetState(DisableRules.Rule rule)
        {
            try { return DisableRules.GetState(rule); }
            catch { return DisableRules.RuleStates.Open; }//没有读取权限，自动检查时也关不掉
        }

        private void Reload()
        {
            this.LoadInBatch(() =>
            {
                this.ClearItems();
                this.LoadItems();
            });
        }

        private void AddSummaryItem()
        {
            summaryItem = new MyListItem { Image = AppImage.Records };
            Button btnRecheck = new Button { Text = AppString.Other.RecheckRules, AutoSize = true, Cursor = Cursors.Hand };
            ToolTipBox.SetToolTip(btnRecheck, AppString.Tip.RecheckRules);
            btnRecheck.Click += (sender, e) => Recheck();
            summaryItem.AddCtr(btnRecheck);
            this.AddItem(summaryItem);
        }

        private void UpdateSummary()
        {
            List<DisabledRuleItem> items = this.Controls.OfType<DisabledRuleItem>().ToList();
            string Count(DisableRules.RuleStates state) => items.Count(item => item.State == state).ToString();
            summaryItem.Text = items.Count == 0 ? AppString.Other.NoRules : AppString.Other.RulesSummary
                .Replace("%n", items.Count.ToString())
                .Replace("%c", Count(DisableRules.RuleStates.Closed))
                .Replace("%o", Count(DisableRules.RuleStates.Open))
                .Replace("%m", Count(DisableRules.RuleStates.NotFound));
        }

        private void AddBackupsItem()
        {
            List<DisableRules.Rule> rules = DisableRules.ReadDeletedBackups();
            if(rules.Count == 0) return;
            MyListItem item = new MyListItem
            {
                Text = AppString.Other.DeletedBackups.Replace("%n", rules.Count.ToString()),
                Image = AppImage.Deleted
            };
            Button btnAdd = new Button { Text = AppString.Other.AddDeletedBackups, AutoSize = true, Cursor = Cursors.Hand };
            ToolTipBox.SetToolTip(btnAdd, AppString.Tip.AddDeletedBackups);
            btnAdd.Click += (sender, e) => AddBackups(rules);
            item.AddCtr(btnAdd);
            this.AddItem(item);
        }

        private void AddBackups(List<DisableRules.Rule> rules)
        {
            List<NewMenus.Item> items = rules.Select(rule =>
            {
                bool isOpen = GetState(rule) == DisableRules.RuleStates.Open;
                return new NewMenus.Item
                {
                    Text = rule.Text,
                    Place = DisableRules.GetPlace(rule),
                    Program = isOpen ? AppString.Other.RuleOpen : AppString.Other.RuleNotFound,
                    Rule = rule,
                    //现在开着的，可能是用户还原了备份、又要用的，由用户决定
                    Checked = !isOpen
                };
            }).ToList();
            using(NewMenusForm form = new NewMenusForm(items, AppString.Dialog.DeletedMenusTitle, AppString.Dialog.DeletedMenusInfo,
                AppString.Dialog.DeletedMenusState, AppString.Dialog.DeletedMenusAdd, ResourceString.Cancel))
            {
                if(form.ShowDialog(this.FindForm()) != DialogResult.OK) return;
                rules = form.SelectedItems.Select(item => item.Rule).ToList();
            }
            Run(() => DisableRules.AddRules(rules));
            if(DisableRules.LastFailed.Count > 0) ShowFailed();
        }

        private void Recheck()
        {
            if(!Run(DisableRules.ApplyAll)) return;
            if(DisableRules.LastFailed.Count > 0) ShowFailed();
            else AppMessageBox.Show(DisableRules.LastReapplied.Count == 0 ? AppString.Message.AutoCheckNothing
                : AppString.Message.AutoCheckClosed.Replace("%s", "\n\n" + DisableRules.ToLines(DisableRules.LastReapplied)),
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private bool Run(Action action)
        {
            this.Cursor = Cursors.WaitCursor;
            try
            {
                action();
                if(DisableRules.NeedRestartExplorer) ExplorerRestarter.Show();
                return true;
            }
            catch(Exception e)
            {
                AppMessageBox.Show(e.Message);
                return false;
            }
            finally
            {
                Reload();
                this.Cursor = Cursors.Default;
            }
        }

        private static void ShowFailed()
        {
            DisableRules.MarkFailNotified();
            AppMessageBox.Show(AppString.Message.CloseFailed.Replace("%s", DisableRules.ToLines(DisableRules.LastFailed)));
        }

        private void RemoveItem(DisabledRuleItem item)
        {
            if(AppMessageBox.Show(AppString.Message.ConfirmRemoveRule.Replace("%s", item.Rule.Text ?? item.RegPath),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try { DisableRules.Remove(item.Rule); }
            catch(Exception e)
            {
                AppMessageBox.Show(e.Message);
                return;
            }
            this.Controls.Remove(item);
            item.Dispose();
            UpdateSummary();
        }
    }

    /// <summary>一条关闭记录</summary>
    sealed class DisabledRuleItem : MyListItem
    {
        public DisabledRuleItem(DisableRules.Rule rule, DisableRules.RuleStates state)
        {
            this.Rule = rule;
            this.State = state;
            this.Text = $"{rule.Text ?? RegistryEx.GetKeyName(RegPath)}\n{DisableRules.GetPlace(rule)}";
            this.Image = GetImage(rule);
            btnRemove.MouseDown += (sender, e) => { if(e.Button == MouseButtons.Left) this.BeginInvoke(new Action(() => Remove?.Invoke())); };
            ToolTipBox.SetToolTip(btnRemove, AppString.Tip.RemoveRule);
            switch(state)
            {
                case DisableRules.RuleStates.Closed:
                    lblState.Text = AppString.Other.RuleClosed;
                    lblState.ForeColor = Color.FromArgb(15, 123, 15);
                    break;
                case DisableRules.RuleStates.NotFound:
                    lblState.Text = AppString.Other.RuleNotFound;
                    lblState.ForeColor = Theme.SubText;
                    break;
                default:
                    lblState.Text = AppString.Other.RuleOpen;
                    lblState.ForeColor = Theme.Danger;
                    break;
            }
            this.AddCtrs(new Control[] { btnRemove, lblState });
        }

        public DisableRules.Rule Rule { get; }
        public DisableRules.RuleStates State { get; }
        public Action Remove;

        /// <summary>现在所在的位置，鼠标经过时显示在状态栏</summary>
        public string RegPath
        {
            get
            {
                if(Rule.Kind == DisableRules.Kinds.BlockedGuid) return Rule.Guid.ToString("B");
                if(Rule.Kind == DisableRules.Kinds.SendTo) return Environment.ExpandEnvironmentVariables(Rule.Path);
                return State == DisableRules.RuleStates.Closed && Rule.DisabledPath != null ? Rule.DisabledPath : Rule.Path;
            }
        }

        private static Image GetImage(DisableRules.Rule rule)
        {
            switch(rule.Kind)
            {
                case DisableRules.Kinds.SendTo: return AppImage.SendTo;
                case DisableRules.Kinds.MoveKey when rule.Guid == Guid.Empty: return AppImage.NewItem;
                case DisableRules.Kinds.MoveKey:
                case DisableRules.Kinds.BlockedGuid:
                    try { return GuidInfo.GetImage(rule.Guid); }
                    catch { return AppImage.SystemFile; }
            }
            return AppImage.SystemFile;
        }

        readonly Label lblState = new Label { AutoSize = true, Enabled = true };
        readonly PictureButton btnRemove = new PictureButton(AppImage.Delete) { HoverColor = Theme.Danger };
    }
}
