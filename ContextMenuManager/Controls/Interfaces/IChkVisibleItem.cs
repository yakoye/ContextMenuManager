using BluePointLilac.Controls;
using ContextMenuManager.Methods;
using System;

namespace ContextMenuManager.Controls.Interfaces
{
    interface IChkVisibleItem
    {
        bool ItemVisible { get; set; }
        VisibleCheckBox ChkVisible { get; set; }
    }

    sealed class VisibleCheckBox : MyCheckBox
    {
        /// <summary>用户切换了某一项的开关</summary>
        public static event Action<IChkVisibleItem> ItemVisibleChanged;

        public VisibleCheckBox(IChkVisibleItem item)
        {
            MyListItem listItem = (MyListItem)item;
            listItem.AddCtr(this);
            this.CheckChanged += () =>
            {
                //受保护的项在后台取所有权，可能还没轮到这一项，写入前先确保拿到
                ShellList.EnsureOwnerShip(item);
                item.ItemVisible = this.Checked;
                //记下用户关掉的项，下次启动时被其他软件重新打开的会自动再关掉
                DisableRules.OnItemVisibleChanged(item);
                ItemVisibleChanged?.Invoke(item);
            };
            listItem.ParentChanged += (sender, e) =>
            {
                if(listItem.IsDisposed) return;
                if(listItem.Parent == null) return;
                this.Checked = item.ItemVisible;
                if(listItem is FoldSubItem subItem && subItem.FoldGroupItem != null) return;
                if(listItem.FindForm() is ShellStoreDialog.ShellStoreForm) return;
                if(AppConfig.HideDisabledItems) listItem.Visible = this.Checked;
            };
        }
    }
}