using BluePointLilac.Controls;
using ContextMenuManager.Methods;

namespace ContextMenuManager.Controls.Interfaces
{
    interface IBtnMoveUpDownItem
    {
        MoveButton BtnMoveUp { get; set; }
        MoveButton BtnMoveDown { get; set; }
    }

    sealed class MoveButton : PictureButton
    {
        public MoveButton(IBtnMoveUpDownItem item, bool isUp) : base(isUp ? AppImage.MoveUp : AppImage.MoveDown)
        {
            ((MyListItem)item).AddCtr(this);
        }
    }
}