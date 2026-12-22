using BluePointLilac.Controls;
using BluePointLilac.Methods;
using ContextMenuManager.Controls;
using ContextMenuManager.Controls.Interfaces;
using ContextMenuManager.Methods;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ContextMenuManager
{
    sealed class MainForm : MyMainForm
    {
        public MainForm()
        {
            this.TopMost = AppConfig.TopMost;
            this.Size = AppConfig.MainFormSize;
            this.Text = AppString.General.AppName;
            this.Controls.Add(explorerRestarter);
            ToolBar.AddButtons(ToolBarButtons);
            searchBox.AddToToolBar(ToolBar);
            MainBody.Controls.AddRange(MainControls);
            ToolBarButtons[3].CanBeSelected = false;
            ToolBarButtons[3].MouseDown += (sender, e) => RefreshApp();
            ToolBar.SelectedButtonChanged += (sender, e) => SwitchTab();
            SideBar.HoverIndexChanged += (sender, e) => ShowItemInfo();
            SideBar.SelectIndexChanged += (sender, e) => SwitchItem();
            this.Shown += (sender, e) => FirstRunDownloadLanguage();
            Application.AddMessageFilter(new BodyInputFilter(this));
            this.Shown += (sender, e) => ShowReappliedRules();
            this.Shown += (sender, e) => StartPreload();
            VisibleCheckBox.ItemVisibleChanged += SyncBlockedItems;
            preloadTimer.Tick += (sender, e) => PreloadNextScene();
            searchBox.Search += (sender, e) => Search();
            searchList.Jump += entry => this.BeginInvoke(new Action(() => JumpToEntry(entry)));
            this.FormClosing += (sender, e) => CloseMainForm();
            AddCachedPages();
            HoveredToShowItemPath();
            DragDropToAnalysis();
            AddContextMenus();
            ResizeSideBar();
            JumpItem(0, 0);
        }

        readonly MyToolBarButton[] ToolBarButtons =
        {
            new MyToolBarButton(AppImage.Home, AppString.ToolBar.Home),
            new MyToolBarButton(AppImage.Type, AppString.ToolBar.Type),
            new MyToolBarButton(AppImage.Star, AppString.ToolBar.Rule),
            new MyToolBarButton(AppImage.Refresh, AppString.ToolBar.Refresh),
            new MyToolBarButton(AppImage.About, AppString.ToolBar.About)
        };

        private Control[] MainControls => new Control[]
        {
            shellList, shellNewList, sendToList, openWithList, winXList,
            enhanceMenusList, detailedEditList, guidBlockedList, iEList, disabledRulesList,
            appSettingBox, languagesBox, dictionariesBox, aboutMeBox, donateBox, searchList
        }.Concat(sceneLists.Values.Cast<Control>()).Concat(searchOnlyLists.Cast<Control>()).ToArray();

        readonly ShellList shellList = new ShellList();

        /// <summary>主页“文件”到“库”这几页各用一个列表，加载后保留，切换时直接显示，不再每次重建</summary>
        readonly Dictionary<ShellList.Scenes, ShellList> sceneLists
            = GeneralShellScenes.ToDictionary(scene => scene, scene => new ShellList { Scene = scene });
        /// <summary>已加载好、内容有效的场景列表</summary>
        readonly HashSet<ShellList> loadedSceneLists = new HashSet<ShellList>();
        /// <summary>在可能改动主页场景注册表项的页面操作过，回到主页时要作废缓存</summary>
        bool sceneListsMaybeStale = false;
        /// <summary>空闲时逐页预加载场景列表</summary>
        readonly System.Windows.Forms.Timer preloadTimer = new System.Windows.Forms.Timer { Interval = 50 };

        /// <summary>加载较慢的其他页面，加载后同样保留，切换时直接显示</summary>
        sealed class CachedPage
        {
            public int ToolBarIndex;
            public int SideBarIndex;
            public MyList List;
            public Action Load;
            /// <summary>内容来源的特征（如文件夹内容），和加载时的不同就重新加载；null 表示没有</summary>
            public Func<string> GetState;
            public string LoadedState;
            public bool IsLoaded;
            /// <summary>加载后在别的页面操作过，内容可能变了，下次显示时重新加载</summary>
            public bool IsStale;
            /// <summary>空闲时预加载过（不管成没成功），不再重复</summary>
            public bool IsPreloaded;
        }
        readonly List<CachedPage> cachedPages = new List<CachedPage>();
        /// <summary>慢的读取（扫描扩展名、取程序图标）在后台线程做完之后才预加载对应的页面</summary>
        volatile bool prefetchDone = false;
        /// <summary>刚预加载完、正在分批建窗口的列表</summary>
        MyList creatingHandlesList = null;

        readonly ShellNewList shellNewList = new ShellNewList();
        readonly SendToList sendToList = new SendToList();
        readonly OpenWithList openWithList = new OpenWithList();
        readonly WinXList winXList = new WinXList();

        readonly EnhanceMenusList enhanceMenusList = new EnhanceMenusList();
        readonly DetailedEditList detailedEditList = new DetailedEditList();
        readonly GuidBlockedList guidBlockedList = new GuidBlockedList();
        readonly IEList iEList = new IEList();
        readonly DisabledRulesList disabledRulesList = new DisabledRulesList();

        readonly AppSettingBox appSettingBox = new AppSettingBox();
        readonly LanguagesBox languagesBox = new LanguagesBox();
        readonly DictionariesBox dictionariesBox = new DictionariesBox();
        readonly ReadOnlyRichTextBox aboutMeBox = new ReadOnlyRichTextBox();
        readonly DonateBox donateBox = new DonateBox();
        readonly ExplorerRestarter explorerRestarter = new ExplorerRestarter();

        readonly SearchBox searchBox = new SearchBox(AppString.Other.SearchHint);
        readonly SearchList searchList = new SearchList();
        /// <summary>这几页平时共用 shellList，搜索时各用一个列表加载，不显示，离开搜索就清空</summary>
        readonly ShellList[] searchOnlyLists = new[]
        {
            ShellList.Scenes.LnkFile, ShellList.Scenes.UwpLnk, ShellList.Scenes.ExeFile,
            ShellList.Scenes.UnknownType, ShellList.Scenes.DragDrop
        }.Select(scene => new ShellList { Scene = scene }).ToArray();
        /// <summary>正在显示搜索结果，此时侧边栏没有选中项</summary>
        bool isSearching = false;
        /// <summary>从结果跳到所在页面时保留关键字，点搜索框可以回来</summary>
        bool keepKeyword = false;
        /// <summary>搜索范围内的所有项，开始搜索或页面重新加载后重建</summary>
        List<SearchEntry> searchEntries = null;

        static readonly string[] GeneralItems =
        {
            AppString.SideBar.File,
            AppString.SideBar.Folder,
            AppString.SideBar.Directory,
            AppString.SideBar.Background,
            AppString.SideBar.Desktop,
            AppString.SideBar.Drive,
            AppString.SideBar.AllObjects,
            AppString.SideBar.Computer,
            AppString.SideBar.RecycleBin,
            AppString.SideBar.Library,
            null,
            AppString.SideBar.New,
            AppString.SideBar.SendTo,
            AppString.SideBar.OpenWith,
            null,
            AppString.SideBar.WinX
        };
        static readonly string[] GeneralItemInfos =
        {
            AppString.StatusBar.File,
            AppString.StatusBar.Folder,
            AppString.StatusBar.Directory,
            AppString.StatusBar.Background,
            AppString.StatusBar.Desktop,
            AppString.StatusBar.Drive,
            AppString.StatusBar.AllObjects,
            AppString.StatusBar.Computer,
            AppString.StatusBar.RecycleBin,
            AppString.StatusBar.Library,
            null,
            AppString.StatusBar.New,
            AppString.StatusBar.SendTo,
            AppString.StatusBar.OpenWith,
            null,
            AppString.StatusBar.WinX
        };

        static readonly string[] TypeItems =
        {
            AppString.SideBar.LnkFile,
            AppString.SideBar.UwpLnk,
            AppString.SideBar.ExeFile,
            null,
            AppString.SideBar.CustomExtension,
            AppString.SideBar.PerceivedType,
            AppString.SideBar.DirectoryType,
            null,
            AppString.SideBar.UnknownType,
            AppString.SideBar.MenuAnalysis
        };
        static readonly string[] TypeItemInfos =
        {
            AppString.StatusBar.LnkFile,
            AppString.StatusBar.UwpLnk,
            AppString.StatusBar.ExeFile,
            null,
            AppString.StatusBar.CustomExtension,
            AppString.StatusBar.PerceivedType,
            AppString.StatusBar.DirectoryType,
            null,
            AppString.StatusBar.UnknownType,
            AppString.StatusBar.MenuAnalysis
        };

        static readonly string[] OtherRuleItems =
        {
            AppString.SideBar.EnhanceMenu,
            AppString.SideBar.DetailedEdit,
            null,
            AppString.SideBar.DragDrop,
            AppString.SideBar.PublicReferences,
            AppString.SideBar.CustomRegPath,
            null,
            AppString.SideBar.GuidBlocked,
            AppString.SideBar.IEMenu,
            null,
            AppString.SideBar.DisabledRules
        };
        static readonly string[] OtherRuleItemInfos =
        {
            AppString.StatusBar.EnhanceMenu,
            AppString.StatusBar.DetailedEdit,
            null,
            AppString.StatusBar.DragDrop,
            AppString.StatusBar.PublicReferences,
            AppString.StatusBar.CustomRegPath,
            null,
            AppString.StatusBar.GuidBlocked,
            AppString.StatusBar.IEMenu,
            null,
            AppString.StatusBar.DisabledRules
        };

        static readonly string[] AboutItems =
        {
            AppString.SideBar.AppSetting,
            AppString.SideBar.AppLanguage,
            AppString.SideBar.Dictionaries,
            AppString.SideBar.AboutApp,
            AppString.SideBar.Donate
        };

        static readonly string[] SettingItems =
        {
            AppString.Other.TopMost,
            null,
            AppString.Other.ShowFilePath,
            AppString.Other.HideDisabledItems,
            null,
            AppString.Other.OpenMoreRegedit,
            AppString.Other.OpenMoreExplorer,
        };

        static readonly ShellList.Scenes[] GeneralShellScenes =
        {
            ShellList.Scenes.File,
            ShellList.Scenes.Folder,
            ShellList.Scenes.Directory,
            ShellList.Scenes.Background,
            ShellList.Scenes.Desktop,
            ShellList.Scenes.Drive,
            ShellList.Scenes.AllObjects,
            ShellList.Scenes.Computer,
            ShellList.Scenes.RecycleBin,
            ShellList.Scenes.Library
        };

        static readonly ShellList.Scenes?[] TypeShellScenes =
        {
            ShellList.Scenes.LnkFile,
            ShellList.Scenes.UwpLnk,
            ShellList.Scenes.ExeFile,
            null,
            ShellList.Scenes.CustomExtension,
            ShellList.Scenes.PerceivedType,
            ShellList.Scenes.DirectoryType,
            null,
            ShellList.Scenes.UnknownType,
            ShellList.Scenes.MenuAnalysis
        };

        readonly int[] lastItemIndex = new int[5];

        public void JumpItem(int toolBarIndex, int sideBarIndex)
        {
            bool flag1 = ToolBar.SelectedIndex == toolBarIndex;
            bool flag2 = SideBar.SelectedIndex == sideBarIndex;
            lastItemIndex[toolBarIndex] = sideBarIndex;
            ToolBar.SelectedIndex = toolBarIndex;
            if(flag1 || flag2)
            {
                SideBar.SelectedIndex = sideBarIndex;
                SwitchItem();
            }
        }

        public void JumpToRulesPage() => JumpItem(2, 10);

        private void AddCachedPages()
        {
            cachedPages.AddRange(new[]
            {
                new CachedPage { ToolBarIndex = 0, SideBarIndex = 11, List = shellNewList, Load = shellNewList.LoadItems },
                new CachedPage { ToolBarIndex = 0, SideBarIndex = 12, List = sendToList, Load = sendToList.LoadItems, GetState = SendToList.GetFolderState },
                new CachedPage { ToolBarIndex = 0, SideBarIndex = 13, List = openWithList, Load = openWithList.LoadItems },
                new CachedPage { ToolBarIndex = 0, SideBarIndex = 15, List = winXList, Load = winXList.LoadItems, GetState = WinXList.GetFolderState },
                new CachedPage { ToolBarIndex = 2, SideBarIndex = 0, List = enhanceMenusList, Load = enhanceMenusList.LoadItems },
                new CachedPage { ToolBarIndex = 2, SideBarIndex = 1, List = detailedEditList, Load = detailedEditList.LoadItems }
            });
        }

        private void ShowCachedPage(MyList list)
        {
            CachedPage page = cachedPages.Find(p => p.List == list);
            if(!page.IsLoaded || IsOutdated(page)) LoadCachedPage(page);
            list.Visible = true;
        }

        private static bool IsOutdated(CachedPage page) => page.IsStale || page.GetState?.Invoke() != page.LoadedState;

        private static void LoadCachedPage(CachedPage page)
        {
            page.IsLoaded = false;
            page.List.ClearItems();
            page.List.LoadInBatch(page.Load);
            page.LoadedState = page.GetState?.Invoke();
            page.IsLoaded = page.IsPreloaded = true;
            page.IsStale = false;
        }

        /// <summary>
        /// 用户在当前页面点击或按键：可能改了什么，其他页面里受影响的下次显示时重新加载。
        /// 只是切换页面看看、没有操作的，不用重新加载
        /// </summary>
        private void OnBodyInput()
        {
            int tab = ToolBar.SelectedIndex, index = SideBar.SelectedIndex;
            //搜索结果里能直接开关的都是菜单项，影响范围和在主页上操作一样
            if(isSearching) tab = 0;
            //“其他规则”页（增强菜单、详细编辑、公共引用、自定义注册表路径等）和“菜单分析”能改动主页各场景的注册表项，
            //“关于”里的程序设置（隐藏已禁用项目等）影响列表显示
            if(tab == 2 || tab == 4 || (tab == 1
                && TypeShellScenes.ElementAtOrDefault(index) == ShellList.Scenes.MenuAnalysis)) sceneListsMaybeStale = true;
            foreach(CachedPage page in cachedPages)
            {
                if(page.ToolBarIndex == tab && page.SideBarIndex == index) continue;
                //主页里这几页（新建、发送到、打开方式、Win+X）和主页其他页互不影响；增强菜单、详细编辑会受所有页影响
                if(page.ToolBarIndex != 0 || tab != 0) page.IsStale = true;
            }
        }

        /// <summary>留意主体区域里的点击和按键，所有改动都从这些操作开始（右键菜单、对话框也是点出来的）</summary>
        sealed class BodyInputFilter : IMessageFilter
        {
            public BodyInputFilter(MainForm form) { this.form = form; }
            readonly MainForm form;

            public bool PreFilterMessage(ref Message m)
            {
                const int WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104, WM_LBUTTONDOWN = 0x201, WM_LBUTTONDBLCLK = 0x203,
                    WM_RBUTTONDOWN = 0x204, WM_MBUTTONDOWN = 0x207, WM_MOUSEWHEEL = 0x20A;
                switch(m.Msg)
                {
                    case WM_KEYDOWN: case WM_SYSKEYDOWN: case WM_LBUTTONDOWN: case WM_LBUTTONDBLCLK:
                    case WM_RBUTTONDOWN: case WM_MBUTTONDOWN: case WM_MOUSEWHEEL:
                        Control ctr = FromChildHandle(m.HWnd);
                        //滚轮只有在下拉框上才会改动内容
                        if(m.Msg == WM_MOUSEWHEEL && !(ctr is ComboBox)) break;
                        if(ctr != null && form.MainBody.Contains(ctr)) form.OnBodyInput();
                        break;
                }
                return false;
            }
        }

        private void RefreshApp()
        {
            this.Cursor = Cursors.WaitCursor;
            ObjectPath.FilePathDic.Clear();
            AppConfig.ReloadConfig();
            GuidInfo.ReloadDics();
            XmlDicHelper.ReloadDics();
            PackagedMenus.Reset();
            OpenWithItem.ClearFileImages();
            ReloadPages();
            this.Cursor = Cursors.Default;
        }

        private void SwitchTab()
        {
            switch(ToolBar.SelectedIndex)
            {
                case 0:
                    SideBar.ItemNames = GeneralItems; break;
                case 1:
                    SideBar.ItemNames = TypeItems; break;
                case 2:
                    SideBar.ItemNames = OtherRuleItems; break;
                case 4:
                    SideBar.ItemNames = AboutItems; break;
            }
            SideBar.SelectedIndex = lastItemIndex[ToolBar.SelectedIndex];
        }

        private void SwitchItem()
        {
            if(ToolBar.SelectedIndex == 0 && sceneListsMaybeStale)
            {
                sceneListsMaybeStale = false;
                InvalidateSceneLists();
            }
            foreach(Control ctr in MainControls)
            {
                ctr.Visible = false;
                if(ctr is MyList list && !(ctr is ShellList sl && sceneLists.ContainsValue(sl))
                    && !cachedPages.Any(page => page.List == list)) list.ClearItems();
            }
            if(ToolBar.SelectedIndex == 0 && (loadedSceneLists.Count < sceneLists.Count
                || cachedPages.Any(page => !page.IsPreloaded))) preloadTimer.Start();
            searchEntries = null;
            if(SideBar.SelectedIndex == -1)
            {
                if(isSearching) ShowSearchResults();
                return;
            }
            isSearching = false;
            if(!keepKeyword) searchBox.ClearSilently();
            switch(ToolBar.SelectedIndex)
            {
                case 0:
                    SwitchGeneralItem(); break;
                case 1:
                    SwitchTypeItem(); break;
                case 2:
                    SwitchOtherRuleItem(); break;
                case 4:
                    SwitchAboutItem(); break;
            }
            lastItemIndex[ToolBar.SelectedIndex] = SideBar.SelectedIndex;
            this.SuspendMainBodyWhenMove = MainControls.ToList().Any(ctr => ctr.Visible && ctr.Controls.Count > 50);
        }

        private void ShowItemInfo()
        {
            if(SideBar.HoveredIndex >= 0)
            {
                int i = SideBar.HoveredIndex;
                switch(ToolBar.SelectedIndex)
                {
                    case 0:
                        StatusBar.Text = GeneralItemInfos[i]; return;
                    case 1:
                        StatusBar.Text = TypeItemInfos[i]; return;
                    case 2:
                        StatusBar.Text = OtherRuleItemInfos[i]; return;
                }
            }
            StatusBar.Text = MyStatusBar.DefaultText;
        }

        private void HoveredToShowItemPath()
        {
            foreach(Control ctr in MainBody.Controls)
            {
                if(ctr is MyList list && list != appSettingBox)
                {
                    list.HoveredItemChanged += (sender, e) =>
                    {
                        if(!AppConfig.ShowFilePath) return;
                        MyListItem item = list.HoveredItem;
                        foreach(string prop in new[] { "ItemFilePath", "RegPath", "GroupPath", "SelectedPath" })
                        {
                            string path = item.GetType().GetProperty(prop)?.GetValue(item, null)?.ToString();
                            if(!path.IsNullOrWhiteSpace()) { StatusBar.Text = path; return; }
                        }
                        StatusBar.Text = item.Text;
                    };
                }
            }
        }

        private void DragDropToAnalysis()
        {
            var droper = new ElevatedFileDroper(this);
            droper.DragDrop += (sender, e) =>
            {
                ShellList.CurrentFileObjectPath = droper.DropFilePaths[0];
                JumpItem(1, 9);
            };
        }

        private void SwitchGeneralItem()
        {
            switch(SideBar.SelectedIndex)
            {
                case 11:
                    ShowCachedPage(shellNewList); break;
                case 12:
                    ShowCachedPage(sendToList); break;
                case 13:
                    ShowCachedPage(openWithList); break;
                case 15:
                    ShowCachedPage(winXList); break;
                default:
                    ShellList list = EnsureSceneLoaded(GeneralShellScenes[SideBar.SelectedIndex]);
                    list.TakePendingOwnerShips();
                    list.Visible = true; break;
            }
        }

        /// <summary>同一个新式菜单会同时出现在几页（如“背景”和“桌面”），在一页切换后，其他已加载的页跟着更新</summary>
        private void SyncBlockedItems(IChkVisibleItem changedItem)
        {
            if(!(changedItem is PackagedMenuItem || changedItem is UwpModeItem)) return;
            foreach(ShellList list in loadedSceneLists)
            {
                foreach(MyListItem listItem in list.Controls.OfType<MyListItem>().ToList())
                {
                    if(listItem == changedItem || !(listItem is PackagedMenuItem || listItem is UwpModeItem)) continue;
                    IChkVisibleItem item = (IChkVisibleItem)listItem;
                    bool visible = item.ItemVisible;
                    if(item.ChkVisible.Checked != visible) item.ChkVisible.SetCheckedSilently(visible);
                }
            }
        }

        /// <summary>“关于程序”页顶部：版本、编译时间、提交号、作者（提交号和编译时间编译时写入 BuildInfo）</summary>
        private static string GetBuildInfoText()
        {
            System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
            object[] attrs = asm.GetCustomAttributes(typeof(System.Runtime.Versioning.TargetFrameworkAttribute), false);
            string framework = attrs.Length > 0 ? ((System.Runtime.Versioning.TargetFrameworkAttribute)attrs[0]).FrameworkDisplayName : "";
            return AppString.Other.AboutBuildInfo
                .Replace("%version", asm.GetName().Version.ToString())
                .Replace("%framework", framework)
                .Replace("%time", BuildInfo.BuildTime)
                .Replace("%commit", BuildInfo.Commit)
                .Replace("%author", "yakoye");
        }

        /// <summary>启动时按规则重新关掉了被其他软件打开的菜单项，告诉用户关了哪些、哪些没能关掉（同样的项只提示一次）</summary>
        private void ShowReappliedRules()
        {
            string text = "";
            if(DisableRules.LastReapplied.Count > 0)
            {
                if(DisableRules.NeedRestartExplorer) ExplorerRestarter.Show();
                text = AppString.Message.ReappliedDisabledItems.Replace("%s", DisableRules.ToLines(DisableRules.LastReapplied));
            }
            bool hasFailed = DisableRules.LastNewFailed.Count > 0;
            if(hasFailed)
            {
                if(text != "") text += "\n\n";
                text += AppString.Message.CloseFailed.Replace("%s", DisableRules.ToLines(DisableRules.LastNewFailed))
                    + "\n\n" + AppString.Message.RetryOnRulesPage;
                DisableRules.MarkFailNotified();
            }
            if(text != "") AppMessageBox.Show(text, MessageBoxButtons.OK, hasFailed ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }

        private ShellList EnsureSceneLoaded(ShellList.Scenes scene)
        {
            ShellList list = sceneLists[scene];
            if(!loadedSceneLists.Contains(list))
            {
                list.ClearItems();
                list.LoadInBatch(list.LoadItems);
                loadedSceneLists.Add(list);
            }
            return list;
        }

        /// <summary>作废主页各场景的缓存列表（之后切换到哪页就重新加载哪页，其余由空闲预加载补上）</summary>
        private void InvalidateSceneLists()
        {
            foreach(ShellList list in loadedSceneLists) list.ClearItems();
            loadedSceneLists.Clear();
        }

        /// <summary>空闲时每次只预加载一页，避免长时间卡住界面；只在主页预加载，用户按着鼠标时跳过这一轮</summary>
        private void PreloadNextScene()
        {
            if(ToolBar.SelectedIndex != 0) { preloadTimer.Stop(); return; }
            if(MouseButtons != MouseButtons.None) return;
            if(creatingHandlesList != null)
            {
                //每个进程最多一万个窗口句柄，菜单项特别多时不再提前建，显示到哪页再建
                bool isTooMany = GetGuiResources(System.Diagnostics.Process.GetCurrentProcess().Handle, 1) > 6000;
                if(isTooMany || creatingHandlesList.CreateHandles(30)) creatingHandlesList = null;
                return;
            }
            foreach(ShellList.Scenes scene in GeneralShellScenes)
            {
                if(loadedSceneLists.Contains(sceneLists[scene])) continue;
                ShellList list = sceneLists[scene];
                list.IsPreloading = true;
                try { creatingHandlesList = EnsureSceneLoaded(scene); }
                finally { list.IsPreloading = false; }
                return;
            }
            //其他页面：等后台读取完成，并且用户停下操作时再加载，免得正在点的时候卡一下
            CachedPage page = cachedPages.Find(p => !p.IsPreloaded);
            if(page == null) { preloadTimer.Stop(); return; }
            if(!prefetchDone || GetIdleMilliseconds() < 500) return;
            page.IsPreloaded = true;
            //开启了排序时，加载 Win+X 会整理文件名并提示用户，不能在后台做
            if(page.List == winXList && AppConfig.WinXSortable) return;
            try { LoadCachedPage(page); creatingHandlesList = page.List; }
            catch { page.List.ClearItems(); }//留到用户打开这一页时再加载、报错
        }

        private void StartPreload()
        {
            preloadTimer.Start();
            System.Threading.ThreadPool.QueueUserWorkItem(state =>
            {
                foreach(Action prefetch in new Action[] { ShellNewList.Prefetch, OpenWithList.Prefetch })
                {
                    try { prefetch(); }
                    catch { }
                }
                prefetchDone = true;
                try
                {
                    List<NewMenus.Item> items = NewMenus.FindNew();
                    if(items.Count > 0) this.BeginInvoke(new Action(() => ShowNewMenus(items)));
                }
                catch { }
            });
        }

        /// <summary>有软件新加了右键菜单：列出来，用户勾选要关掉的</summary>
        private void ShowNewMenus(List<NewMenus.Item> items)
        {
            //正开着别的对话框或按着鼠标时先不打断，过一会儿再提示
            if(!this.CanFocus || MouseButtons != MouseButtons.None || this.WindowState == FormWindowState.Minimized)
            {
                System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 1000 };
                timer.Tick += (sender, e) => { timer.Dispose(); ShowNewMenus(items); };
                timer.Start();
                return;
            }
            NewMenus.Resolve(items);
            List<NewMenus.Item> selectedItems;
            using(NewMenusForm form = new NewMenusForm(items))
            {
                DialogResult result = form.ShowDialog(this);
                if(result != DialogResult.OK && result != DialogResult.No) return;
                selectedItems = result == DialogResult.OK ? form.SelectedItems : new List<NewMenus.Item>();
            }
            NewMenus.MarkKnown(items);
            if(selectedItems.Count == 0) return;
            DisableRules.CloseItems(selectedItems.Select(item => item.Rule));
            if(DisableRules.NeedRestartExplorer) ExplorerRestarter.Show();
            ReloadPages();
            if(DisableRules.LastFailed.Count > 0) AppMessageBox.Show(AppString.Message.CloseFailed
                .Replace("%s", DisableRules.ToLines(DisableRules.LastFailed)));
        }

        /// <summary>菜单项在当前页面以外的地方改过，已加载的页面都重新加载</summary>
        public void ReloadPages()
        {
            InvalidateSceneLists();
            foreach(CachedPage page in cachedPages) page.IsStale = true;
            SwitchItem();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public int cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

        [DllImport("user32.dll")]
        private static extern int GetGuiResources(IntPtr hProcess, int uiFlags);

        /// <summary>离用户上次动鼠标、键盘过了多少毫秒</summary>
        private static uint GetIdleMilliseconds()
        {
            LASTINPUTINFO info = new LASTINPUTINFO { cbSize = Marshal.SizeOf(typeof(LASTINPUTINFO)) };
            return GetLastInputInfo(ref info) ? unchecked((uint)Environment.TickCount - info.dwTime) : uint.MaxValue;
        }

        #region 搜索

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if(keyData == (Keys.Control | Keys.F) && searchBox.Visible)
            {
                searchBox.FocusAndSelectAll();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void Search()
        {
            if(searchBox.Keyword == "")
            {
                //清空了关键字，回到搜索之前的页面
                if(isSearching) SideBar.SelectedIndex = lastItemIndex[ToolBar.SelectedIndex];
            }
            else if(isSearching) ShowSearchResults();
            else
            {
                isSearching = true;
                SideBar.SelectedIndex = -1;//由 SwitchItem 显示结果
            }
        }

        private void ShowSearchResults()
        {
            this.Cursor = Cursors.WaitCursor;
            if(searchEntries == null) searchEntries = GetSearchEntries();
            searchList.LoadInBatch(() => searchList.ShowResults(searchEntries, searchBox.Keyword));
            searchList.Visible = true;
            MainBody.AutoScrollPosition = System.Drawing.Point.Empty;
            this.SuspendMainBodyWhenMove = searchList.Controls.Count > 50;
            this.Cursor = Cursors.Default;
        }

        /// <summary>主页各页、文件类型里固定的几页、右键拖拽，以及增强菜单和详细编辑（只能跳过去改）</summary>
        private List<SearchEntry> GetSearchEntries()
        {
            List<SearchEntry> entries = new List<SearchEntry>();
            void Add(MyList list, int toolBarIndex, int sideBarIndex, string toolBarText, string sideBarText)
            {
                string place = $"{toolBarText}  ▶  {sideBarText}";
                bool isMenuPage = toolBarIndex != 2 || list is ShellList;
                foreach(MyListItem item in list.Controls.OfType<MyListItem>())
                {
                    if(isMenuPage ? item is IChkVisibleItem : item is FoldSubItem)
                        entries.Add(new SearchEntry(item, toolBarIndex, sideBarIndex, place, isMenuPage));
                }
            }
            //某一页加载失败时跳过，不影响搜其他页
            void TryDo(Action action)
            {
                try { action(); }
                catch { }
            }
            //只读取列表，不改注册表项的所有者，切换开关时才取权限
            void LoadShellList(ShellList list, Action load)
            {
                list.IsPreloading = true;
                try { load(); }
                finally { list.IsPreloading = false; }
            }

            if(sceneListsMaybeStale)
            {
                sceneListsMaybeStale = false;
                InvalidateSceneLists();
            }
            for(int i = 0; i < GeneralShellScenes.Length; i++)
            {
                int index = i;
                ShellList list = sceneLists[GeneralShellScenes[index]];
                TryDo(() =>
                {
                    LoadShellList(list, () => EnsureSceneLoaded(list.Scene));
                    Add(list, 0, index, AppString.ToolBar.Home, GeneralItems[index]);
                });
            }
            foreach(CachedPage page in cachedPages)
            {
                TryDo(() =>
                {
                    //增强菜单、详细编辑只取名称，内容变没变没关系
                    bool isLoaded = page.IsLoaded && (page.ToolBarIndex == 2 || !IsOutdated(page));
                    //开启了排序时，加载 Win+X 会整理文件名并提示用户，只在用户打开那一页时做
                    if(!isLoaded && page.List == winXList && AppConfig.WinXSortable) return;
                    if(!isLoaded) LoadCachedPage(page);
                    if(page.ToolBarIndex == 0) Add(page.List, 0, page.SideBarIndex, AppString.ToolBar.Home, GeneralItems[page.SideBarIndex]);
                    else Add(page.List, 2, page.SideBarIndex, AppString.ToolBar.Rule, OtherRuleItems[page.SideBarIndex]);
                });
            }
            foreach(ShellList list in searchOnlyLists)
            {
                TryDo(() =>
                {
                    list.ClearItems();
                    LoadShellList(list, () => list.LoadInBatch(list.LoadItems));
                    if(list.Scene == ShellList.Scenes.DragDrop) Add(list, 2, 3, AppString.ToolBar.Rule, AppString.SideBar.DragDrop);
                    else
                    {
                        int index = Array.IndexOf(TypeShellScenes, list.Scene);
                        Add(list, 1, index, AppString.ToolBar.Type, TypeItems[index]);
                    }
                });
            }
            return entries;
        }

        /// <summary>跳到搜索结果所在的页面，滚动到那一项并高亮一下</summary>
        private void JumpToEntry(SearchEntry entry)
        {
            if(!isSearching || entry.Source.IsDisposed) return;
            string key = SearchEntry.GetKey(entry.Source);
            keepKeyword = true;
            try { JumpItem(entry.ToolBarIndex, entry.SideBarIndex); }
            finally { keepKeyword = false; }
            MyList list = MainControls.OfType<MyList>().FirstOrDefault(ctr => ctr.Visible);
            if(list == null) return;
            MyListItem item = list.Controls.Contains(entry.Source) ? entry.Source
                : list.Controls.OfType<MyListItem>().FirstOrDefault(i => SearchEntry.GetKey(i) == key);
            if(item == null) return;
            if(item is FoldSubItem subItem && subItem.FoldGroupItem != null) subItem.FoldGroupItem.IsFold = false;
            MainBody.ScrollControlIntoView(item);
            list.HoveredItem = item;
            System.Drawing.Color backColor = item.BackColor;
            item.BackColor = System.Drawing.Color.FromArgb(200, 230, 250);
            System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 1500 };
            timer.Tick += (sender, e) =>
            {
                timer.Dispose();
                if(!item.IsDisposed) item.BackColor = backColor;
            };
            timer.Start();
        }

        #endregion

        private void SwitchTypeItem()
        {
            shellList.Scene = (ShellList.Scenes)TypeShellScenes[SideBar.SelectedIndex];
            shellList.LoadInBatch(shellList.LoadItems);
            shellList.Visible = true;
        }

        private void SwitchOtherRuleItem()
        {
            switch(SideBar.SelectedIndex)
            {
                case 0:
                    ShowCachedPage(enhanceMenusList); break;
                case 1:
                    ShowCachedPage(detailedEditList); break;
                case 3:
                    shellList.Scene = ShellList.Scenes.DragDrop; shellList.LoadItems(); shellList.Visible = true; break;
                case 4:
                    shellList.Scene = ShellList.Scenes.CommandStore; shellList.LoadItems(); shellList.Visible = true; break;
                case 5:
                    shellList.Scene = ShellList.Scenes.CustomRegPath; shellList.LoadItems(); shellList.Visible = true; break;
                case 7:
                    guidBlockedList.LoadItems(); guidBlockedList.Visible = true; break;
                case 8:
                    iEList.LoadItems(); iEList.Visible = true; break;
                case 10:
                    disabledRulesList.LoadInBatch(disabledRulesList.LoadItems); disabledRulesList.Visible = true; break;
            }
        }

        private void SwitchAboutItem()
        {
            switch(SideBar.SelectedIndex)
            {
                case 0:
                    appSettingBox.LoadItems(); appSettingBox.Visible = true;
                    break;
                case 1:
                    languagesBox.LoadLanguages(); languagesBox.Visible = true;
                    break;
                case 2:
                    dictionariesBox.LoadText(); dictionariesBox.Visible = true;
                    break;
                case 3:
                    if(aboutMeBox.TextLength == 0) aboutMeBox.LoadIni(GetBuildInfoText() + "\r\n\r\n" + AppString.Other.AboutApp);
                    aboutMeBox.Visible = true; break;
                case 4:
                    donateBox.Visible = true; break;
            }
        }

        private void ResizeSideBar()
        {
            SideBar.Width = 0;
            string[] strs = GeneralItems.Concat(TypeItems).Concat(OtherRuleItems).Concat(AboutItems).ToArray();
            Array.ForEach(strs, str => SideBar.Width = Math.Max(SideBar.Width, SideBar.GetItemWidth(str)));
        }

        private void AddContextMenus()
        {
            var dic = new Dictionary<MyToolBarButton, string[]>
            {
                { ToolBarButtons[0], GeneralItems },
                { ToolBarButtons[1], TypeItems },
                { ToolBarButtons[2], OtherRuleItems },
                { ToolBarButtons[4], SettingItems }
            };

            foreach(var item in dic)
            {
                ContextMenuStrip cms = new ContextMenuStrip();
                cms.MouseEnter += (sender, e) =>
                {
                    if(item.Key != ToolBar.SelectedButton) item.Key.Opacity = 0.2F;
                };
                cms.Closed += (sender, e) =>
                {
                    if(item.Key != ToolBar.SelectedButton) item.Key.Opacity = 0;
                };
                item.Key.MouseDown += (sender, e) =>
                {
                    if(e.Button != MouseButtons.Right) return;
                    if(sender == ToolBar.SelectedButton) return;
                    cms.Show(item.Key, e.Location);
                };
                for(int i = 0; i < item.Value.Length; i++)
                {
                    if(item.Value[i] == null) cms.Items.Add(new ToolStripSeparator());
                    else
                    {
                        ToolStripMenuItem tsi = new ToolStripMenuItem(item.Value[i]);
                        cms.Items.Add(tsi);
                        int toolBarIndex = ToolBar.Controls.GetChildIndex(item.Key);
                        int index = i;
                        if(toolBarIndex != 4)
                        {
                            tsi.Click += (sender, e) => JumpItem(toolBarIndex, index);
                            cms.Opening += (sender, e) => tsi.Checked = lastItemIndex[toolBarIndex] == index;
                        }
                        else
                        {
                            tsi.Click += (sender, e) =>
                            {
                                switch(index)
                                {
                                    case 0:
                                        AppConfig.TopMost = this.TopMost = !tsi.Checked; break;
                                    case 2:
                                        AppConfig.ShowFilePath = !tsi.Checked; break;
                                    case 3:
                                        AppConfig.HideDisabledItems = !tsi.Checked;
                                        ReloadPages(); break;
                                    case 5:
                                        AppConfig.OpenMoreRegedit = !tsi.Checked; break;
                                    case 6:
                                        AppConfig.OpenMoreExplorer = !tsi.Checked; break;
                                }
                            };
                            cms.Opening += (sender, e) =>
                            {
                                switch(index)
                                {
                                    case 0:
                                        tsi.Checked = this.TopMost; break;
                                    case 2:
                                        tsi.Checked = AppConfig.ShowFilePath; break;
                                    case 3:
                                        tsi.Checked = AppConfig.HideDisabledItems; break;
                                    case 5:
                                        tsi.Checked = AppConfig.OpenMoreRegedit; break;
                                    case 6:
                                        tsi.Checked = AppConfig.OpenMoreExplorer; break;
                                }
                            };
                        }
                    }
                }
            }
        }

        private void FirstRunDownloadLanguage()
        {
            if(AppConfig.IsFirstRun && CultureInfo.CurrentUICulture.Name != "zh-CN")
            {
                if(AppMessageBox.Show("It is detected that you may be running this program for the first time,\n" +
                    "and your system display language is not simplified Chinese (zh-CN),\n" +
                    "do you need to download another language?",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    JumpItem(4, 1);
                    languagesBox.ShowLanguageDialog();
                }
            }
        }

        private void CloseMainForm()
        {
            if(explorerRestarter.Visible && AppMessageBox.Show(explorerRestarter.Text,
                MessageBoxButtons.OKCancel) == DialogResult.OK) ExternalProgram.RestartExplorer();
            this.Opacity = 0;
            this.WindowState = FormWindowState.Normal;
            explorerRestarter.Visible = false;
            AppConfig.MainFormSize = this.Size;
        }
    }
}