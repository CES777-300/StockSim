using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    /// <summary>成长页：交易员等级和技能、图鉴、破产博物馆、成就、结局。跨局保留。</summary>
    public sealed class GrowthPage
    {
        public readonly ScrollView Root = new ScrollView(ScrollViewMode.Vertical);
        string _painted = "";

        public GrowthPage()
        {
            Desk.Center(Root, 980);
        }

        public void Invalidate()
        {
            _painted = "";
        }

        public void Show(Profile profile, IReadOnlyDictionary<string, int> activeSkills, List<MilestoneText> achievements,
            List<MilestoneText> endings, int newsKinds, int sectorCount, Action<string> onRaise)
        {
            string key = profile.ToJson();
            if (key == _painted)
                return;
            _painted = key;
            Root.Clear();

            var level = Card("交易员等级");
            level.Add(Kv("等级", profile.Level + " / " + Profile.MaxLevel));
            long next = profile.XpForLevel(profile.Level + 1);
            level.Add(Kv("经验", profile.Xp + (profile.Level < Profile.MaxLevel ? " / " + next : "")));
            level.Add(Kv("可用技能点", profile.SkillPoints.ToString()));
            level.Add(Note("经验来自每天收盘、调研、考核、比赛和成就；失败也算经验。技能只给信息和效率，新点的技能从下一局开始生效。"));
            Root.Add(level);

            var skills = Card("技能");
            for (int i = 0; i < Skills.All.Length; i++)
            {
                string skill = Skills.All[i];
                int owned = Skills.Level(profile.Skills, skill);
                int now = Skills.Level(activeSkills, skill);
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.marginTop = 8;
                var col = new VisualElement();
                col.style.flexGrow = 1;
                var title = new Label(Skills.Name(skill) + "  " + owned + " / " + Skills.MaxLevel + (now != owned ? "（本局 " + now + "）" : ""));
                title.AddToClassList("v");
                col.Add(title);
                col.Add(Note(Skills.Effect(skill, Math.Max(1, owned))));
                row.Add(col);
                var raise = new Button { text = "升级" };
                raise.AddToClassList("btn");
                raise.style.flexGrow = 0;
                raise.style.width = 100;
                string id = skill;
                raise.clicked += () => onRaise(id);
                if (profile.SkillPoints <= 0 || owned >= Skills.MaxLevel)
                {
                    raise.SetEnabled(false);
                    raise.style.opacity = 0.4f;
                }
                row.Add(raise);
                skills.Add(row);
            }
            Root.Add(skills);

            var codex = Card("图鉴");
            codex.Add(Kv("交易过的交易所", profile.Exchanges.Count + " / 5"));
            codex.Add(Kv("交易过的板块", profile.Sectors.Count + " / " + sectorCount));
            codex.Add(Kv("调研过的公司", profile.Researched.Count.ToString()));
            codex.Add(Kv("见过的新闻类型", profile.NewsKinds.Count + " / " + newsKinds));
            codex.Add(Kv("玩过的局数", profile.Runs.ToString()));
            Root.Add(codex);

            var museum = Card("破产博物馆");
            if (profile.Museum.Count == 0)
                museum.Add(Note("还没有展品。祝它一直空着。"));
            for (int i = profile.Museum.Count - 1; i >= 0; i--)
            {
                MuseumEntry entry = profile.Museum[i];
                var title = new Label(entry.Kind + " · 游戏内 " + entry.GameDate + " · 当时最高总资产 " + entry.Peak);
                title.AddToClassList("v");
                title.style.marginTop = 8;
                museum.Add(title);
                museum.Add(Note((string.IsNullOrEmpty(entry.Lesson) ? "" : "教训：" + entry.Lesson + "  ") + "（" + entry.RealDate + "）"));
            }
            Root.Add(museum);

            Root.Add(List("成就", achievements, profile.Achievements));
            Root.Add(List("结局", endings, profile.Endings));
        }

        static VisualElement List(string title, List<MilestoneText> items, HashSet<string> got)
        {
            int count = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (got.Contains(items[i].Id))
                    count++;
            }
            var card = Card(title + "  " + count + " / " + items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                bool have = got.Contains(items[i].Id);
                var name = new Label((have ? "★ " : "☆ ") + items[i].Name);
                name.AddToClassList("v");
                name.style.marginTop = 6;
                name.style.opacity = have ? 1f : 0.55f;
                card.Add(name);
                card.Add(Note(have ? items[i].Text : "未解锁"));
            }
            return card;
        }

        static VisualElement Card(string title)
        {
            var card = new VisualElement();
            card.AddToClassList("card");
            card.style.maxWidth = 980;
            var head = new Label(title);
            head.AddToClassList("card-title");
            card.Add(head);
            return card;
        }

        static VisualElement Kv(string key, string value)
        {
            var row = new VisualElement();
            row.AddToClassList("kv");
            var k = new Label(key);
            k.AddToClassList("k");
            var v = new Label(value);
            v.AddToClassList("v");
            row.Add(k);
            row.Add(v);
            return row;
        }

        static Label Note(string text)
        {
            var label = new Label(text);
            label.AddToClassList("k");
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginTop = 2;
            return label;
        }
    }
}
