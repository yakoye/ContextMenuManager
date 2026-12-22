using BluePointLilac.Controls;
using BluePointLilac.Methods;
using ContextMenuManager.Controls.Interfaces;
using ContextMenuManager.Methods;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace ContextMenuManager.Controls
{
    /// <summary>可搜索到的一项：某一页里的一个列表项</summary>
    sealed class SearchEntry
    {
        public SearchEntry(MyListItem source, int toolBarIndex, int sideBarIndex, string place, bool canToggle)
        {
            Source = source;
            ToolBarIndex = toolBarIndex;
            SideBarIndex = sideBarIndex;
            Place = place;
            string groupText = (source as FoldSubItem)?.FoldGroupItem?.Text;
            if(!string.IsNullOrEmpty(groupText)) Place += "  ▶  " + groupText;
            CheckItem = canToggle ? source as IChkVisibleItem : null;
            FilePath = GetPath(source, "ItemFilePath", "SelectedPath");
            searchText = string.Join("\n", new[] { source.Text, Place, FilePath, GetPath(source, "RegPath") }).ToLower();
        }

        public MyListItem Source { get; }
        /// <summary>能直接在搜索结果里开关的项，其余为 null（只能跳过去改）</summary>
        public IChkVisibleItem CheckItem { get; }
        public int ToolBarIndex { get; }
        public int SideBarIndex { get; }
        public string Place { get; }
        public string FilePath { get; }
        private readonly string searchText;

        /// <summary>每个词都要出现在名称、所在页面、程序路径或注册表路径里</summary>
        public bool IsMatch(string[] lowerWords) => lowerWords.All(word => searchText.Contains(word));

        /// <summary>设置了“隐藏已禁用的项”，这一项在原来的页面上也不显示</summary>
        public bool IsHidden => AppConfig.HideDisabledItems && CheckItem != null
            && (Source as FoldSubItem)?.FoldGroupItem == null && !CheckItem.ItemVisible;

        /// <summary>页面重新加载后用来找回同一项</summary>
        public static string GetKey(MyListItem item)
            => string.Join("|", new[] { item.GetType().Name, item.Text, GetPath(item, "RegPath", "FilePath", "GroupPath") });

        private static string GetPath(MyListItem item, params string[] propertyNames)
        {
            foreach(string name in propertyNames)
            {
                try
                {
                    string path = item.GetType().GetProperty(name)?.GetValue(item, null)?.ToString();
                    if(!string.IsNullOrEmpty(path)) return path;
                }
                catch { }
            }
            return null;
        }
    }

    sealed class SearchList : MyList
    {
        /// <summary>最多显示这么多项，再多加载会变慢，看也看不过来</summary>
        private const int MaxCount = 60;
        /// <summary>先显示一屏，其余的分批补上，免得打字时卡住</summary>
        private const int FirstCount = 14, BatchCount = 4;
        private readonly Queue<SearchEntry> pendingEntries = new Queue<SearchEntry>();
        private readonly Timer timer = new Timer { Interval = 15 };

        public SearchList()
        {
            //鼠标经过结果时不能抢走搜索框的焦点，不然没法接着输入
            this.FocusHoveredItem = false;
            VisibleCheckBox.ItemVisibleChanged += item => RefreshChecks();
            timer.Tick += (sender, e) => this.LoadInBatch(() => AddPendingItems(BatchCount));
        }

        /// <summary>用户要跳到某一项所在的页面</summary>
        public event Action<SearchEntry> Jump;

        public void ShowResults(IEnumerable<SearchEntry> entries, string keyword)
        {
            string[] words = keyword.ToLower().Split(new[] { ' ', '\u3000' }, StringSplitOptions.RemoveEmptyEntries);
            List<SearchEntry> found = entries.Where(entry => entry.IsMatch(words) && !entry.IsHidden).ToList();
            string info = AppString.Other.SearchResult;
            if(found.Count == 0) info = AppString.Other.SearchNoResult;
            else if(found.Count > MaxCount) info = AppString.Other.SearchTooMany;
            this.ClearItems();
            this.AddItem(new MyListItem
            {
                HasImage = false,
                Text = info.Replace("%n", found.Count.ToString()).Replace("%m", MaxCount.ToString()).Replace("%s", keyword)
            });
            foreach(SearchEntry entry in found.Take(MaxCount)) pendingEntries.Enqueue(entry);
            AddPendingItems(FirstCount);
        }

        private void AddPendingItems(int count)
        {
            for(int i = 0; i < count && pendingEntries.Count > 0; i++)
            {
                SearchEntry entry = pendingEntries.Dequeue();
                this.AddItem(new SearchResultItem(entry, () => Jump?.Invoke(entry)));
            }
            timer.Enabled = pendingEntries.Count > 0;
        }

        public override void ClearItems()
        {
            timer.Stop();
            pendingEntries.Clear();
            base.ClearItems();
        }

        /// <summary>同一个新式菜单会出现在几页，关了一处，其他几处也跟着更新</summary>
        private void RefreshChecks()
        {
            foreach(SearchResultItem item in this.Controls.OfType<SearchResultItem>()) item.RefreshCheck();
        }
    }

    sealed class SearchResultItem : MyListItem
    {
        public SearchResultItem(SearchEntry entry, Action jump)
        {
            this.entry = entry;
            this.Image = entry.Source.Image;
            string text = entry.Source.Text;
            int index = text.IndexOf('\n');
            if(index >= 0) text = text.Substring(0, index).TrimEnd('\r');
            title = text;
            if(entry.CheckItem != null)
            {
                chkVisible = new MyCheckBox();
                RefreshCheck();
                chkVisible.CheckChanged += Toggle;
                this.AddCtr(chkVisible);
            }
            PictureButton btnJump = new PictureButton(AppImage.Jump);
            ToolTipBox.SetToolTip(btnJump, AppString.Tip.JumpToPage);
            btnJump.MouseDown += (sender, e) => { if(e.Button == MouseButtons.Left) jump(); };
            this.DoubleClick += (sender, e) => jump();
            this.MouseDown += (sender, e) => this.Focus();
            this.AddCtr(btnJump);
            isReady = true;
            UpdateText();
        }

        private readonly SearchEntry entry;
        private readonly string title;
        private readonly bool isReady;

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if(isReady) UpdateText();
        }

        /// <summary>第一行名称，第二行所在页面和程序路径；路径太长时省略中间，不盖住右边的开关</summary>
        private void UpdateText()
        {
            string line = entry.Place;
            if(entry.FilePath != null)
            {
                line += "      ";
                int width = this.Width - this.Controls["Text"].Left - this.Controls["Controls"].Width - MeasureWidth(line);
                line += ShortenPath(entry.FilePath, width);
            }
            string text = title + "\n" + line;
            if(this.Text != text) this.Text = text;
        }

        private int MeasureWidth(string text) => TextRenderer.MeasureText(text, this.Font).Width;

        private string ShortenPath(string path, int width)
        {
            if(MeasureWidth(path) <= width) return path;
            string end = "…" + path.Substring(path.LastIndexOf('\\') + 1);
            if(end.Length > path.Length) return "";
            int min = 0, max = path.Length - end.Length;
            while(min < max)
            {
                int middle = (min + max + 1) / 2;
                if(MeasureWidth(path.Substring(0, middle) + end) <= width) min = middle;
                else max = middle - 1;
            }
            return min > 0 || MeasureWidth(end) <= width ? path.Substring(0, min) + end : "";
        }

        private readonly MyCheckBox chkVisible;

        /// <summary>状态栏显示路径用</summary>
        public string ItemFilePath => entry.FilePath;

        /// <summary>切换原来那一项的开关，写注册表、记规则、保护“打开”等都由它处理</summary>
        private void Toggle()
        {
            VisibleCheckBox source = entry.CheckItem.ChkVisible;
            source.SetCheckedSilently(entry.CheckItem.ItemVisible);
            source.Checked = chkVisible.Checked;
            RefreshCheck();
        }

        public void RefreshCheck()
        {
            if(entry.Source.IsDisposed) return;
            try { chkVisible?.SetCheckedSilently(entry.CheckItem.ItemVisible); }
            catch { }//文件已经被删掉了
        }
    }
}
