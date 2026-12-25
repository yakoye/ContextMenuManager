using BluePointLilac.Controls;
using BluePointLilac.Methods;
using System.Drawing;

namespace ContextMenuManager.Methods
{
    static class AppImage
    {
        #region 按钮、工具栏图标

        ///<summary>主页</summary>
        public static readonly Glyph Home = new Glyph("M 4 11.2 L 12 4.2 L 20 11.2 M 6 9.6 V 19.5 H 18 V 9.6 M 10 19.5 V 14 H 14 V 19.5");
        ///<summary>文件类型：带折角和文字行的文件</summary>
        public static readonly Glyph Type = new Glyph("M 14 3.5 H 6 V 20.5 H 18 V 7.5 Z M 14 3.5 V 7.5 H 18 M 9 12 H 15 M 9 15.5 H 15");
        ///<summary>其他规则：一排调节滑杆</summary>
        public static readonly Glyph Rules = new Glyph("M 4 7 H 12.8 O 15 7 2.2 M 17.2 7 H 20 M 4 12 H 6.8 O 9 12 2.2 M 11.2 12 H 20 M 4 17 H 12.8 O 15 17 2.2 M 17.2 17 H 20");
        ///<summary>刷新、重新启动：转一圈的箭头</summary>
        public static readonly Glyph Refresh = new Glyph("A 12 12 7.5 15 317 M 19 4.3 V 8.8 H 14.5");
        ///<summary>关于</summary>
        public static readonly Glyph About = new Glyph("O 12 12 8.5 M 12 11 V 16.5 D 12 7.8 1.1");
        ///<summary>更多操作（点开是菜单）</summary>
        public static readonly Glyph More = new Glyph("D 5.5 12 1.6 D 12 12 1.6 D 18.5 12 1.6");
        ///<summary>编辑子菜单：一项下面带着几个子项</summary>
        public static readonly Glyph SubItems = new Glyph("M 5 5.5 H 19 M 6.5 5.5 V 18.5 H 10 M 6.5 12 H 10 M 12.5 12 H 19 M 12.5 18.5 H 19");
        ///<summary>编辑、修改</summary>
        public static readonly Glyph Edit = new Glyph("M 4.5 19.5 L 5.5 15 L 16 4.5 L 19.5 8 L 9 18.5 Z M 13.5 7 L 17 10.5");
        ///<summary>删除</summary>
        public static readonly Glyph Delete = new Glyph("M 4.5 6.5 H 19.5 M 9 6.5 V 4 H 15 V 6.5 M 6.5 6.5 L 7.3 20 H 16.7 L 17.5 6.5 M 10.2 10.5 V 16 M 13.8 10.5 V 16");
        ///<summary>新建</summary>
        public static readonly Glyph Add = new Glyph("M 12 5 V 19 M 5 12 H 19");
        ///<summary>从已有的项目里挑选添加：列表加上加号</summary>
        public static readonly Glyph AddExisting = new Glyph("M 4 6 H 20 M 4 11 H 13 M 4 16 H 10 M 17 13 V 21 M 13 17 H 21");
        ///<summary>添加分割线：两个菜单项中间一条线</summary>
        public static readonly Glyph AddSeparator = new Glyph("R 6 3.5 12 4.5 1.2 M 3 12 H 21 R 6 16 12 4.5 1.2");
        ///<summary>增强菜单</summary>
        public static readonly Glyph Enhance = new Glyph("M 10.5 5 C 11 10 12.5 11.5 17.5 12 C 12.5 12.5 11 14 10.5 19 C 10 14 8.5 12.5 3.5 12 C 8.5 11.5 10 10 10.5 5 Z M 18.5 3.5 V 8.5 M 16 6 H 21");
        ///<summary>打开所在位置</summary>
        public static readonly Glyph Open = new Glyph("M 4 19 V 5.5 H 9.5 L 11.5 8 H 18.5 V 11 M 4 19 L 6.8 11 H 21 L 18.3 19 Z");
        ///<summary>查看日志：带时钟的记录</summary>
        public static readonly Glyph Log = new Glyph("A 12 12 8 -150 300 M 4.6 4.5 V 8.6 H 8.7 M 12 7.8 V 12.3 L 15 14.2");
        ///<summary>下载</summary>
        public static readonly Glyph DownLoad = new Glyph("M 12 4 V 15.5 M 7 10.5 L 12 15.5 L 17 10.5 M 4.5 20 H 19.5");
        ///<summary>翻译</summary>
        public static readonly Glyph Translate = new Glyph("M 3.5 6.5 H 13.5 M 8.5 4 V 6.5 M 11.5 6.5 C 10.5 10.5 7.5 13.5 4 15 M 5.5 6.5 C 6.5 10 8.5 12.3 11 13.5 M 12 20.5 L 16.25 10.5 L 20.5 20.5 M 13.6 17 H 18.9");
        ///<summary>更新：两个首尾相接的箭头</summary>
        public static readonly Glyph CheckUpdate = new Glyph("A 12 12 7.5 190 138 M 19 4 V 8.3 H 14.7 A 12 12 7.5 10 138 M 5 20 V 15.7 H 9.3");
        ///<summary>收起</summary>
        public static readonly Glyph Fold = new Glyph("M 6 15 L 12 9 L 18 15");
        ///<summary>展开</summary>
        public static readonly Glyph Unfold = new Glyph("M 6 9 L 12 15 L 18 9");
        ///<summary>上移</summary>
        public static readonly Glyph MoveUp = new Glyph("M 12 19.5 V 5 M 6 11 L 12 5 L 18 11");
        ///<summary>下移</summary>
        public static readonly Glyph MoveDown = new Glyph("M 12 4.5 V 19 M 6 13 L 12 19 L 18 13");
        ///<summary>新建文件夹、分组</summary>
        public static readonly Glyph NewFolder = new Glyph("M 3.5 19 V 5.5 H 9 L 11 8 H 20.5 V 19 Z M 12 10.8 V 16.2 M 9.3 13.5 H 14.7");
        ///<summary>按类型筛选</summary>
        public static readonly Glyph Filter = new Glyph("M 4 5 H 20 L 14 12.5 V 19.5 L 10 17 V 12.5 Z");
        ///<summary>取消筛选，回到全部</summary>
        public static readonly Glyph ClearFilter = new Glyph("M 10 18 V 12.5 L 4 5 H 20 L 16 10 M 14 14 L 20 20 M 20 14 L 14 20");
        ///<summary>转到所在页面</summary>
        public static readonly Glyph Jump = new Glyph("M 5 12 H 19 M 13 6 L 19 12 L 13 18");

        #endregion

        #region 列表项图标

        ///<summary>新建项目</summary>
        public static readonly Image NewItem = GetItemImage(new Glyph("R 4 4 16 16 3.5 M 12 8.3 V 15.7 M 8.3 12 H 15.7"));
        ///<summary>选择要查看的类型或对象</summary>
        public static readonly Image SelectItem = GetItemImage(new Glyph("O 10.5 10.5 6 M 15 15 L 20 20 M 7.8 9.3 H 13.2 M 7.8 11.9 H 11.5"));
        ///<summary>关闭记录：盾牌打勾</summary>
        public static readonly Image Records = GetItemImage(new Glyph("M 12 3.5 L 19 6 V 11.5 C 19 16 16 19 12 20.5 C 8 19 5 16 5 11.5 V 6 Z M 8.7 12 L 11.2 14.4 L 15.4 9.8"));
        ///<summary>删除过的菜单</summary>
        public static readonly Image Deleted = GetItemImage(Delete);
        ///<summary>Microsoft Store</summary>
        public static readonly Image MicrosoftStore = GetItemImage(new Glyph("M 4.5 8 H 19.5 L 18.5 20 H 5.5 Z M 8.8 8 V 7.2 C 8.8 2.8 15.2 2.8 15.2 7.2 V 8 M 12 11 V 17 M 9 14 H 15"));
        ///<summary>用户</summary>
        public static readonly Image User = GetItemImage(new Glyph("O 12 8 3.8 M 4.5 20 C 5 15.5 8 14.2 12 14.2 C 16 14.2 19 15.5 19.5 20"));
        ///<summary>网络</summary>
        public static readonly Image Web = GetItemImage(new Glyph("O 12 12 8.5 M 3.5 12 H 20.5 M 12 3.5 C 7 8.5 7 15.5 12 20.5 C 17 15.5 17 8.5 12 3.5"));

        ///<summary>和系统图标一样占 32×32</summary>
        private static Image GetItemImage(Glyph glyph) => glyph.GetImage(22.DpiZoom(), 32.DpiZoom(), Theme.Accent, Theme.AccentBack);

        #endregion

        ///<summary>系统文件</summary>
        public static readonly Image SystemFile = GetIconImage("imageres.dll", -67);
        ///<summary>资源不存在</summary>
        public static readonly Image NotFound = GetIconImage("imageres.dll", -2);
        ///<summary>管理员小盾牌</summary>
        public static readonly Image Shield = GetIconImage("imageres.dll", -78);
        ///<summary>资源管理器</summary>
        public static readonly Image Explorer = GetIconImage("explorer.exe", 0);
        ///<summary>网络驱动器</summary>
        public static readonly Image NetworkDrive = GetIconImage("imageres.dll", -33);
        ///<summary>发送到</summary>
        public static readonly Image SendTo = GetIconImage("imageres.dll", -185);
        ///<summary>回收站</summary>
        public static readonly Image RecycleBin = GetIconImage("imageres.dll", -55);
        ///<summary>磁盘</summary>
        public static readonly Image Drive = GetIconImage("imageres.dll", -30);
        ///<summary>文件</summary>
        public static readonly Image File = GetIconImage("imageres.dll", -19);
        ///<summary>文件夹</summary>
        public static readonly Image Folder = GetIconImage("imageres.dll", -3);
        ///<summary>目录</summary>
        public static readonly Image Directory = GetIconImage("imageres.dll", -162);
        ///<summary>所有对象</summary>
        public static readonly Image AllObjects = GetIconImage("imageres.dll", -117);
        ///<summary>锁定</summary>
        public static readonly Image Lock = GetIconImage("imageres.dll", -59);
        ///<summary>快捷方式图标</summary>
        public static readonly Image LnkFile = GetIconImage("shell32.dll", -16769);

        private static Image GetIconImage(string dllName, int iconIndex)
        {
            using(Icon icon = ResourceIcon.GetIcon(dllName, iconIndex)) return icon?.ToBitmap();
        }
    }
}