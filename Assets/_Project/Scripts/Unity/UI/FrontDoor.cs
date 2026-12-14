using System.IO;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    public static class SessionLaunch
    {
        public static bool Resident;
        public static string Difficulty = DifficultyPreset.Standard;
        public static string RestoreSlot;
        public static bool AutoSave = true;
        /// <summary>沙盒开局设置；普通开局为 null。</summary>
        public static SandboxSettings Sandbox;
        public static string ChapterId;
    }

    public sealed class FrontDoor : MonoBehaviour
    {
        readonly Label _difficultyHint = Desk.Text("标准    常规行情波动，保留失败后的职业玩法。", "hint");
        bool _resident;
        string _difficulty = DifficultyPreset.Standard;
        VisualElement _root;
        VisualElement _identityPage;
        VisualElement _menuPage;
        VisualElement _about;
        VisualElement _loads;
        SandboxSetup _sandbox;
        PanelSettings _panel;

        void OnDestroy()
        {
            if (_panel != null)
                Destroy(_panel);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Object.FindAnyObjectByType<FrontDoor>() != null)
                return;
            if (Object.FindAnyObjectByType<MarketSession>() != null)
                return;
            var menu = new GameObject("FrontDoor").AddComponent<FrontDoor>();
            if (!Application.isEditor && Application.isBatchMode &&
                System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-stockSimCheck") >= 0)
                menu.StartCoroutine(menu.CheckPlayer());
        }

        System.Collections.IEnumerator CheckPlayer()
        {
            SessionLaunch.AutoSave = false;
            ProfileStore.Enabled = false;
            TerminalPrefs.PersistenceEnabled = false;
            yield return null;
            try
            {
                if (_menuPage == null || Resources.Load<Font>("NotoSansSC-Regular") == null)
                    throw new System.InvalidOperationException("主菜单或中文字体加载失败");
                var session = new GameObject("ReleaseCheck").AddComponent<MarketSession>();
                if (session.Books.Count == 0 || !session.ShowStockBoard("LJ001").Ok)
                    throw new System.InvalidOperationException("行情页面加载失败");
                session.RunToReview();
                if (!session.ReviewVisible || !session.GoToNextOpen())
                    throw new System.InvalidOperationException("复盘或换日失败");
                Debug.Log("STOCKSIM_PLAYER_OK " + session.Books.Count);
                Application.Quit(0);
            }
            catch (System.Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
            }
        }

        void Awake()
        {
            var panel = Instantiate(Resources.Load<PanelSettings>("StockSimPanel"));
            _panel = panel;
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.referenceResolution = new Vector2Int(1920, 1080);
            panel.match = 0.5f;
            panel.clearColor = true;
            panel.colorClearValue = Desk.Background;
            panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UnityDefaultRuntimeTheme");

            var document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = panel;
            _root = document.rootVisualElement;
            _root.styleSheets.Add(Resources.Load<StyleSheet>("Market"));
            _root.AddToClassList("screen");
            _root.AddToClassList("home");
            _root.style.flexGrow = 1;
            _root.style.backgroundColor = Desk.Background;
            Font face = Resources.Load<Font>("NotoSansSC-Regular");
            if (face != null)
                _root.style.unityFontDefinition = FontDefinition.FromFont(face);

            _identityPage = BuildIdentity();
            _loads = BuildLoads();
            _menuPage = BuildMenu();
            _about = BuildAbout();
            _identityPage.style.display = DisplayStyle.None;
            _about.style.display = DisplayStyle.None;
            _loads.style.display = DisplayStyle.None;
            _root.Add(BuildSpark());
            _root.Add(_identityPage);
            _root.Add(_menuPage);
            _root.Add(_about);
            _root.Add(_loads);
            _sandbox = new SandboxSetup(BeginSandbox, () =>
            {
                _sandbox.Root.style.display = DisplayStyle.None;
                _menuPage.style.display = DisplayStyle.Flex;
            });
            _sandbox.Root.style.display = DisplayStyle.None;
            _root.Add(_sandbox.Root);
            _root.Insert(1, Disclaimer());
        }

        VisualElement BuildIdentity()
        {
            var page = Desk.Box("home-page");
            page.Add(Desk.Text("STOCK  SIM     /     市场与生涯", "eyebrow"));
            page.Add(Title("新游戏"));
            page.Add(Sub("01    选择难度"));
            page.Add(DifficultyRow());
            page.Add(_difficultyHint);
            page.Add(Sub("02    选择身份，开始本局"));
            page.Add(MenuButton("本国居民", () => Choose(true)));
            page.Add(Hint("只能做东方交易所。资产到白金以后才能办境外通道。"));
            page.Add(MenuButton("不设身份", () => Choose(false)));
            page.Add(Hint("五个交易所从第一天都能进。"));
            page.Add(Sub("或选择独立章节    /    不设身份"));
            page.Add(MenuButton("剧情模式    ·    5 个年代", () => Chapters(false)));
            page.Add(MenuButton("题材专题    ·    20 个市场", () => Chapters(true)));
            page.Add(MenuButton("返回主菜单", () =>
            {
                _identityPage.style.display = DisplayStyle.None;
                _menuPage.style.display = DisplayStyle.Flex;
            }));
            return page;
        }

        void Chapters(bool themes)
        {
            string dir = Application.isEditor ? Path.Combine(Application.dataPath, "_Project", "Data")
                : Path.Combine(Application.streamingAssetsPath, "StockSim");
            Desk.Modal(_root, close =>
            {
                var panel = Desk.Box("dialog");
                panel.style.width = 1150;
                panel.Add(Desk.Text(themes ? "题材专题   /   六日观察" : "剧情模式   /   十二日旅程", "headline"));
                panel.Add(Desk.Text("难度    " + DifficultyPreset.Label(_difficulty) +
                    "      每局 10 万模拟资金，至少完成一笔成交。历史背景经过改编，行情与公司均为虚构。", "hint"));
                var scroll = new ScrollView();
                scroll.style.maxHeight = 620;
                foreach (Scenario chapter in Scenario.Load(dir))
                {
                    if (chapter.Theme != themes) continue;
                    var row = Desk.Box("setting-line");
                    var info = Desk.Box("entry-info");
                    info.Add(Desk.Text((themes ? "" : chapter.Start.Year + "     ") + chapter.Title, "section"));
                    info.Add(Desk.Text(themes ? string.Join("    /    ", chapter.Names) : chapter.Intro, "copy"));
                    row.Add(info);
                    row.Add(Desk.Action("开始", () => { close(); _resident = false; Begin(chapter.Id); }, "primary"));
                    scroll.Add(row);
                }
                panel.Add(scroll);
                panel.Add(Desk.Action("返回新游戏", close));
                return panel;
            });
        }

        VisualElement BuildMenu()
        {
            var page = Desk.Box("home-page");
            page.Add(Desk.Text("STOCK  SIM     /     市场与生涯", "eyebrow"));
            page.Add(Title("炒股模拟器"));
            page.Add(Sub("五个交易所，数百家虚构企业。读一份早报，跟踪一家公司，看看它和你的故事会走向哪里。"));
            string latest = SaveGame.Latest();
            SaveData recent = latest == null ? null : SaveGame.Read(latest);
            if (recent != null)
            {
                page.Add(MenuButton("继续游戏", () => Resume(latest)));
                page.Add(Hint(SaveGame.Label(latest) + "  ·  " + recent.DateText + "  ·  " +
                    (!string.IsNullOrEmpty(recent.ChapterId) ? "专题 · " + recent.ChapterId : recent.Sandbox != null ? "沙盒" : SavePage.Difficulty(recent.Difficulty))));
            }
            var newGame = MenuButton("新游戏", () =>
            {
                _menuPage.style.display = DisplayStyle.None;
                _identityPage.style.display = DisplayStyle.Flex;
            });
            newGame.EnableInClassList("primary", recent == null);
            page.Add(newGame);
            page.Add(MenuButton("沙盒模式", () =>
            {
                _menuPage.style.display = DisplayStyle.None;
                _sandbox.Root.style.display = DisplayStyle.Flex;
            }));
            if (recent != null)
                page.Add(MenuButton("选择存档", () => _loads.style.display = DisplayStyle.Flex));
            page.Add(MenuButton("新手入门", () => _about.style.display = DisplayStyle.Flex));
            page.Add(MenuButton("退出游戏", Application.Quit));
            return page;
        }

        VisualElement BuildAbout()
        {
            var overlay = Desk.Box("overlay");
            overlay.Add(Desk.Guide(() => overlay.style.display = DisplayStyle.None));
            return overlay;
        }

        void Choose(bool resident)
        {
            _resident = resident;
            Begin();
        }

        VisualElement DifficultyRow()
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginBottom = 12;
            row.Add(DiffButton("轻松", DifficultyPreset.Casual));
            row.Add(DiffButton("标准", DifficultyPreset.Standard));
            row.Add(DiffButton("严格", DifficultyPreset.Hard));
            row.Add(DiffButton("硬核", DifficultyPreset.Hardcore));
            return row;
        }

        Button DiffButton(string text, string id)
        {
            var button = new Button { text = text };
            button.userData = id;
            button.style.width = 88;
            button.style.height = 40;
            button.style.marginRight = 8;
            button.style.marginTop = 8;
            button.style.fontSize = 16;
            PaintDiff(button, id);
            button.clicked += () =>
            {
                _difficulty = id;
                _difficultyHint.text = id == DifficultyPreset.Casual ? "轻松    波动小，消息少，适合熟悉界面。"
                    : id == DifficultyPreset.Hard ? "严格    行情变化更快，监管更严格。"
                    : id == DifficultyPreset.Hardcore ? "硬核    破产或入狱直接结束，没有打工翻身。"
                    : "标准    常规行情波动，保留失败后的职业玩法。";
                VisualElement parent = button.parent;
                for (int i = 0; i < parent.childCount; i++)
                {
                    Button child = parent[i] as Button;
                    if (child != null)
                        PaintDiff(child, child.userData as string);
                }
            };
            return button;
        }

        void PaintDiff(Button button, string id)
        {
            button.EnableInClassList("is-on", _difficulty == id);
        }

        void Resume(string slot)
        {
            if (string.IsNullOrEmpty(slot) || SaveGame.Read(slot) == null)
                return;
            SessionLaunch.ChapterId = null;
            SessionLaunch.RestoreSlot = slot;
            SessionLaunch.Sandbox = null;
            EnterMarket();
        }

        /// <summary>读档弹层：列出自动存档和三个手动槽，点哪个读哪个。</summary>
        VisualElement BuildLoads()
        {
            var overlay = Desk.Box("overlay");
            var card = Desk.Box("dialog");
            card.style.width = 640;
            card.Add(Desk.Text("选择存档", "headline"));
            foreach (string slot in SaveGame.AllSlots())
            {
                SaveData save = SaveGame.Read(slot);
                if (save == null)
                    continue;
                string chosen = slot;
                Button button = MenuButton(SaveGame.Label(slot) + " · " + save.DateText + " · " + save.EquityText, () => Resume(chosen));
                button.style.width = 560;
                button.style.fontSize = 17;
                card.Add(button);
            }
            card.Add(MenuButton("关闭", () => overlay.style.display = DisplayStyle.None));
            overlay.Add(card);
            return overlay;
        }

        void BeginSandbox(SandboxSettings settings, string difficulty)
        {
            SessionLaunch.RestoreSlot = null;
            SessionLaunch.ChapterId = null;
            SessionLaunch.Sandbox = settings;
            SessionLaunch.Resident = settings.Resident;
            SessionLaunch.Difficulty = difficulty;
            EnterMarket();
        }

        void Begin(string chapterId = null)
        {
            SessionLaunch.ChapterId = chapterId;
            SessionLaunch.RestoreSlot = null;
            SessionLaunch.Sandbox = null;
            SessionLaunch.Resident = _resident;
            SessionLaunch.Difficulty = _difficulty;
            TerminalPrefs prefs = TerminalPrefs.Load();
            prefs.Difficulty = _difficulty;
            prefs.Save();
            EnterMarket();
        }

        void EnterMarket()
        {
            var session = new GameObject("Market").AddComponent<MarketSession>();
            if (session.StartupError == null)
            {
                Destroy(gameObject);
                return;
            }
            _sandbox.Root.style.display = DisplayStyle.None;
            _loads.style.display = DisplayStyle.None;
            _identityPage.style.display = DisplayStyle.None;
            _menuPage.style.display = DisplayStyle.Flex;
            if (_menuPage.Q<Label>("startup-error") == null)
            {
                var warning = Hint(session.StartupError);
                warning.name = "startup-error";
                _menuPage.Insert(1, warning);
            }
        }

        static Label Title(string text) => Desk.Text(text, "home-title");
        static Label Sub(string text) => Desk.Text(text, "home-sub");
        static Label Hint(string text) => Desk.Text(text, "hint");

        static Button MenuButton(string text, System.Action click)
        {
            var button = Desk.Action(text, click, "menu-button");
            button.EnableInClassList("primary", text == "继续游戏" || text == "本国居民" || text == "新游戏");
            return button;
        }

        static VisualElement BuildSpark()
        {
            var graph = Desk.Box("home-art");
            graph.pickingMode = PickingMode.Ignore;
            graph.generateVisualContent += ctx =>
            {
                var p = ctx.painter2D;
                float w = graph.contentRect.width, h = graph.contentRect.height;
                int[] bars = { 18, 24, 22, 34, 28, 40, 36, 48, 44, 38, 52, 46, 60, 55, 42, 58, 64, 50, 70, 62, 48, 66, 74, 68, 80, 72, 60, 78, 88, 76 };
                Vector2 Point(int i) => new Vector2(i * w / (bars.Length - 1), h * (1f - bars[i]/105f));
                p.strokeColor = new Color(0.35f,0.56f,0.93f,0.12f);
                p.lineWidth = 1;
                for (int i = 1; i < 10; i++)
                {
                    p.BeginPath();
                    p.MoveTo(new Vector2(0,i*h/10)); p.LineTo(new Vector2(w,i*h/10)); p.Stroke();
                }
                for (int i = 1; i < bars.Length; i++)
                {
                    Vector2 a = Point(i-1), b = Point(i);
                    p.strokeColor = b.y < a.y ? new Color(0.24f,0.58f,1f,0.64f) : new Color(0.25f,0.39f,0.65f,0.55f);
                    p.lineWidth = 2;
                    p.BeginPath(); p.MoveTo(new Vector2(b.x,Mathf.Min(a.y,b.y)-14)); p.LineTo(new Vector2(b.x,Mathf.Max(a.y,b.y)+18)); p.Stroke();
                    p.lineWidth = Mathf.Max(3,w/56);
                    p.BeginPath(); p.MoveTo(new Vector2(b.x,a.y)); p.LineTo(b); p.Stroke();
                }
            };
            return graph;
        }

        static Label Disclaimer()
        {
            var label = new Label("交易所、公司和行情都是虚构的，只供娱乐，不构成投资建议。");
            label.style.position = UnityEngine.UIElements.Position.Absolute;
            label.style.left = 0;
            label.style.right = 0;
            label.style.bottom = 28;
            label.style.fontSize = 13;
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            label.style.color = Desk.Muted;
            label.pickingMode = PickingMode.Ignore;
            return label;
        }
    }
}
