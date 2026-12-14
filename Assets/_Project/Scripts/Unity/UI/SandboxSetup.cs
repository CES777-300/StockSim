using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    /// <summary>沙盒开局设置页：每一项都能在开局前改，选好后点「开始」。</summary>
    public sealed class SandboxSetup
    {
        public readonly ScrollView Root = new ScrollView(ScrollViewMode.Vertical);
        readonly SandboxSettings _settings = new SandboxSettings();
        readonly TextField _cash = new TextField();
        readonly TextField _seed = new TextField();
        readonly Label _error = new Label();
        string _difficulty = DifficultyPreset.Standard;
        readonly Action<SandboxSettings, string> _start;
        readonly Action _back;

        static readonly Color Ink = Desk.Ink;

        public SandboxSetup(Action<SandboxSettings, string> start, Action back)
        {
            _start = start;
            _back = back;
            Desk.Center(Root, 1130);
            Root.AddToClassList("sandbox");
            Build();
        }

        void Build()
        {
            Root.Clear();
            var title = new Label("沙盒模式");
            title.style.fontSize = 34;
            title.style.color = Ink;
            Root.Add(title);
            Root.Add(Hint("选项仅对本局生效，随存档保存。沙盒不记录正式生涯成长。"));
            var top = Desk.Box("row");
            top.Add(Desk.Action("开始沙盒", Start, "primary"));
            top.Add(Desk.Action("返回主菜单", _back));
            Root.Add(top);
            Root.Add(_error);
            Root.Add(Desk.Text("开局与身份", "section"));

            Root.Add(Row("身份", new[] { "本国居民", "不设身份" }, new object[] { true, false }, _settings.Resident, v => _settings.Resident = (bool)v));
            Root.Add(Row("难度底子", new[] { "轻松", "标准", "严格", "硬核" },
                new object[] { DifficultyPreset.Casual, DifficultyPreset.Standard, DifficultyPreset.Hard, DifficultyPreset.Hardcore }, _difficulty, v => _difficulty = (string)v));

            var cash = Row("初始资金", new[] { "1 万", "10 万", "100 万", "1000 万", "1 亿" },
                new object[] { 10000L, 100000L, 1000000L, 10000000L, 100000000L }, _settings.StartingCash.Units / Money.UnitsPerYuan, v =>
                {
                    _settings.StartingCash = Money.FromYuan((long)v);
                    _cash.value = ((long)v).ToString(CultureInfo.InvariantCulture);
                });
            _cash.AddToClassList("bare-field");
            _seed.AddToClassList("bare-field");
            _cash.value = (_settings.StartingCash.Units / Money.UnitsPerYuan).ToString(CultureInfo.InvariantCulture);
            _cash.style.width = 220;
            _cash.style.marginTop = 8;
            cash.Add(Field("自定义（元）", _cash));
            Root.Add(cash);

            var seed = new VisualElement();
            seed.style.flexDirection = FlexDirection.Row;
            seed.style.alignItems = Align.Center;
            seed.style.marginTop = 14;
            seed.Add(Caption("种子"));
            _seed.style.width = 260;
            seed.Add(_seed);
            seed.Add(Chip("随机", false, () => _seed.value = ((ulong)DateTime.Now.Ticks % 9000000000UL + 1000000000UL).ToString(CultureInfo.InvariantCulture)));
            seed.Add(Hint("  留空就用默认种子。相同种子和设置可复现同一局。"));
            Root.Add(seed);

            Root.Add(Row("价格波动", new[] { "平稳", "正常", "剧烈", "疯狂" }, new object[] { 50, 100, 200, 400 }, _settings.VolatilityPercent, v => _settings.VolatilityPercent = (int)v));
            Root.Add(Row("新闻多少", new[] { "很少", "正常", "很多", "满屏" }, new object[] { 50, 100, 200, 400 }, _settings.NewsPercent, v => _settings.NewsPercent = (int)v));
            Root.Add(Row("东方监管", new[] { "关闭", "宽松", "标准", "严格" },
                new object[] { SandboxSettings.RegulationOff, SandboxSettings.RegulationLoose, SandboxSettings.RegulationStandard, SandboxSettings.RegulationStrict }, _settings.Regulation, v => _settings.Regulation = (string)v));
            Root.Add(Row("加密和大宗杠杆", new[] { "默认 10 倍", "5 倍", "20 倍", "50 倍", "100 倍" }, new object[] { 0, 5, 20, 50, 100 }, _settings.Leverage, v => _settings.Leverage = (int)v));
            Root.Add(Row("开局前的历史行情", new[] { "30 天", "90 天", "250 天" }, new object[] { 30, 90, 250 }, _settings.WarmupDays, v => _settings.WarmupDays = (int)v));

            string[] groups = { "行情形成", "新闻与调研", "市场制度", "生涯与考核" };
            for (int i = 0; i < SandboxSettings.Options.Length; i++)
            {
                if (i % 6 == 0)
                    Root.Add(Desk.Text(groups[i / 6], "section"));
                SandboxSettings.Option option = SandboxSettings.Options[i];
                _settings.Overrides.TryGetValue(option.Id, out int selected);
                Root.Add(Row(option.Name, option.Choices, new object[] { 0, 1, 2 }, selected,
                    value => _settings.Overrides[option.Id] = (int)value));
            }
            _error.style.color = new Color(0.604f, 0.604f, 0.604f, 1f);
            _error.style.marginTop = 10;
            var actions = new VisualElement();
            actions.style.flexDirection = FlexDirection.Row;
            actions.style.marginTop = 12;
            actions.style.marginBottom = 40;
            actions.Add(Big("开始", Start));
            actions.Add(Big("返回", () => _back()));
            Root.Add(actions);
            Root.style.backgroundColor = Desk.Background;
        }

        void Start()
        {
            if (!long.TryParse(_cash.value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long yuan) || yuan < 1000 || yuan > 100000000000L)
            {
                Root.ScrollTo(_error);
                _error.text = "初始资金要在 1000 元到 1000 亿元之间";
                return;
            }
            _settings.StartingCash = Money.FromYuan(yuan);
            string seed = _seed.value.Trim();
            _settings.Seed = 0;
            if (seed.Length > 0)
            {
                if (!ulong.TryParse(seed, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong parsed) || parsed == 0)
                {
                    Root.ScrollTo(_error);
                    _error.text = "种子要是正整数";
                    return;
                }
                _settings.Seed = parsed;
            }
            _error.text = "";
            _start(_settings, _difficulty);
        }

        VisualElement Row(string caption, string[] labels, object[] values, object current, Action<object> pick)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexWrap = Wrap.Wrap;
            row.style.alignItems = Align.Center;
            row.AddToClassList("setting-line");
            row.Add(Caption(caption));
            for (int i = 0; i < labels.Length; i++)
            {
                object value = values[i];
                Button chip = Chip(labels[i], Equals(value, current), null);
                chip.userData = value;
                chip.clicked += () =>
                {
                    pick(value);
                    for (int c = 0; c < row.childCount; c++)
                    {
                        if (row[c] is Button other && other.userData != null)
                            Paint(other, Equals(other.userData, value));
                    }
                };
                row.Add(chip);
            }
            return row;
        }

        static Button Chip(string text, bool on, Action click)
        {
            var button = new Button { text = text };
            button.style.height = 40;
            button.style.minWidth = 88;
            button.style.marginRight = 8;
            button.style.marginTop = 4;
            button.style.fontSize = 17;
            button.style.unityTextAlign = TextAnchor.MiddleCenter;
            Paint(button, on);
            if (click != null)
                button.clicked += click;
            return button;
        }

        static void Paint(Button button, bool on)
        {
            button.EnableInClassList("is-on", on);
        }

        static Button Big(string text, Action click)
        {
            var button = new Button { text = text };
            button.style.width = 200;
            button.style.height = 52;
            button.style.marginRight = 12;
            button.style.fontSize = 20;
            button.AddToClassList("primary");
            button.clicked += click;
            return button;
        }

        static Label Caption(string text)
        {
            var label = new Label(text);
            label.style.width = 180;
            label.style.fontSize = 18;
            label.style.color = Ink;
            return label;
        }

        static VisualElement Field(string caption, TextField field)
        {
            var box = new VisualElement();
            box.style.flexDirection = FlexDirection.Row;
            box.style.alignItems = Align.Center;
            box.style.marginLeft = 12;
            var label = new Label(caption);
            label.style.color = Ink;
            label.style.fontSize = 16;
            label.style.marginRight = 6;
            box.Add(label);
            box.Add(field);
            return box;
        }

        static Label Hint(string text)
        {
            var label = new Label(text);
            label.style.fontSize = 15;
            label.style.color = Desk.Muted;
            label.style.whiteSpace = WhiteSpace.Normal;
            return label;
        }
    }
}
