using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    /// <summary>
    /// 银行页：身份、各交易所能不能做、手里的卡、开新卡、移民。
    /// 只在内容变了才重建，免得 16 倍速下按钮一直被换掉点不中。
    /// </summary>
    public sealed class BankPage
    {
        public readonly ScrollView Root = new ScrollView(ScrollViewMode.Vertical);
        string _painted = "";
        // 开新卡的筛选：卡种（空为全部）、国家（null 为全部）、只看现在能办的。
        string _kind = "";
        string _country;
        bool _openableOnly;
        GameSimulation _sim;
        Action<string, string> _onOpen;
        Action<string, string> _onUse;
        Action _onEmigrate;

        public BankPage()
        {
            Desk.Center(Root, 1140);
        }

        public void Show(GameSimulation sim, Action<string, string> onOpen, Action<string, string> onUse, Action onEmigrate)
        {
            _sim = sim;
            _onOpen = onOpen;
            _onUse = onUse;
            _onEmigrate = onEmigrate;
            BankCatalog catalog = sim.BankBook;
            PlayerBanking banking = sim.Banking;
            Money equity = sim.Equity();
            string key = Signature(catalog, banking, equity) + "|" + _kind + "|" + _country + "|" + _openableOnly;
            if (key == _painted)
                return;
            _painted = key;

            float scroll = Root.scrollOffset.y;
            Root.Clear();
            Root.Add(Desk.Text("银行服务", "headline"));
            var top = Desk.Box("row");
            var identity = Identity(sim, catalog, banking, equity);
            var access = Access(sim, catalog, banking);
            identity.style.flexGrow = access.style.flexGrow = 1;
            identity.style.flexBasis = access.style.flexBasis = 0;
            identity.style.marginRight = 12;
            top.Add(identity);
            top.Add(access);
            Root.Add(top);
            Root.Add(Access(sim, catalog, banking));
            Root.Add(Held(catalog, banking, onUse));
            Root.Add(Catalog(catalog, banking, equity, onOpen));
            if (banking.Resident && !banking.Emigrated)
                Root.Add(Emigration(catalog, onEmigrate));
            Root.schedule.Execute(() => Root.scrollOffset = new Vector2(0, scroll));
        }

        void Refilter()
        {
            if (_sim != null)
                Show(_sim, _onOpen, _onUse, _onEmigrate);
        }

        VisualElement Filters(BankCatalog catalog)
        {
            var box = new VisualElement();
            var kinds = new VisualElement();
            kinds.AddToClassList("btn-row");
            kinds.Add(Chip("全部卡种", _kind == "", () => { _kind = ""; Refilter(); }));
            foreach (KeyValuePair<string, string> pair in catalog.KindNames)
            {
                string id = pair.Key;
                kinds.Add(Chip(pair.Value, _kind == id, () => { _kind = id; Refilter(); }));
            }
            box.Add(kinds);

            var countries = new VisualElement();
            countries.AddToClassList("btn-row");
            countries.Add(Chip("全部国家", _country == null, () => { _country = null; Refilter(); }));
            var names = new List<string>();
            for (int i = 0; i < catalog.Banks.Count; i++)
            {
                if (!names.Contains(catalog.Banks[i].CountryName))
                    names.Add(catalog.Banks[i].CountryName);
            }
            for (int i = 0; i < names.Count; i++)
            {
                string name = names[i];
                countries.Add(Chip(CountryLabel(name), _country == name, () => { _country = name; Refilter(); }));
            }
            countries.Add(Chip("只看能办的", _openableOnly, () => { _openableOnly = !_openableOnly; Refilter(); }));
            box.Add(countries);
            return box;
        }

        static string CountryLabel(string name)
        {
            return string.IsNullOrEmpty(name) ? "离岸" : name;
        }

        static Button Chip(string text, bool on, Action click)
        {
            Button button = Btn(text);
            button.style.flexGrow = 0;
            button.style.paddingLeft = 12;
            button.style.paddingRight = 12;
            if (on)
                button.AddToClassList("is-on");
            button.clicked += click;
            return button;
        }

        public void Invalidate()
        {
            _painted = "";
        }

        static VisualElement Identity(GameSimulation sim, BankCatalog catalog, PlayerBanking banking, Money equity)
        {
            var card = Card("我的身份");
            string who = !banking.Resident ? "不设身份（所有市场都能做）" : (banking.Emigrated ? "已移民（所有市场都能做）" : "东方居民");
            card.Add(Kv("身份", who));
            card.Add(Kv("当前用卡", banking.Label(catalog)));
            card.Add(Kv("总资产", EarningsCalendar.Big(equity)));
            if (banking.ActiveKind == "credit")
            {
                card.Add(Kv("信用额度", EarningsCalendar.Big(banking.CreditLimit(equity))));
                card.Add(Kv("已借", EarningsCalendar.Big(banking.Debt)));
                card.Add(Note("信用卡负债每天计息 0.04%，现金不够时买入会自动刷卡。"));
            }
            CardLevel next = NextLevel(catalog, equity);
            if (next != null)
                card.Add(Note("总资产到 " + EarningsCalendar.Big(next.Equity) + " 可以升级到" + next.Name + "。"));
            return card;
        }

        static VisualElement Access(GameSimulation sim, BankCatalog catalog, PlayerBanking banking)
        {
            var card = Card("市场权限");
            var seen = new List<string>();
            string why = null;
            IReadOnlyList<Book> books = sim.Books;
            for (int i = 0; i < books.Count; i++)
            {
                ExchangeRules rules = books[i].Rules;
                if (seen.Contains(rules.Id))
                    continue;
                seen.Add(rules.Id);
                bool ok = banking.CanTrade(catalog, rules.Id, out string reason);
                var row = Kv(rules.Name, ok ? "可以交易" : "不能交易");
                row.ElementAt(1).style.color = ok ? new Color(0.55f, 0.82f, 0.6f) : new Color(0.9f, 0.5f, 0.45f);
                card.Add(row);
                if (!ok && why == null)
                    why = reason;
            }
            if (why != null)
                card.Add(Note(why));
            return card;
        }

        VisualElement Held(BankCatalog catalog, PlayerBanking banking, Action<string, string> onUse)
        {
            var card = Card("我的卡");
            if (banking.Cards.Count == 0)
                card.Add(Note("还没有卡。"));
            for (int i = 0; i < banking.Cards.Count; i++)
            {
                HeldCard held = banking.Cards[i];
                BankBrand bank = catalog.Find(held.BankId);
                string name = (bank == null ? held.BankId : bank.Name) + " · " + catalog.KindName(held.Kind) + " · " + catalog.RankLabel(held.Rank);
                var row = new VisualElement();
                row.AddToClassList("kv");
                row.style.alignItems = Align.Center;
                if (bank != null) row.Add(Mark(bank, catalog.Banks.IndexOf(bank)));
                var label = new Label(name);
                label.AddToClassList("v");
                row.Add(label);
                if (bank != null) row.Add(Desk.Action("银行主页", () => Portal(bank)));
                bool active = held.BankId == banking.ActiveBankId && held.Kind == banking.ActiveKind;
                var use = Btn(active ? "正在用" : "改用这张");
                use.style.flexGrow = 0;
                use.style.width = 110;
                if (active)
                {
                    use.AddToClassList("is-on");
                    use.SetEnabled(false);
                }
                else
                {
                    string bankId = held.BankId;
                    string kind = held.Kind;
                    use.clicked += () => onUse(bankId, kind);
                }
                row.Add(use);
                card.Add(row);
            }
            return card;
        }

        VisualElement Catalog(BankCatalog catalog, PlayerBanking banking, Money equity, Action<string, string> onOpen)
        {
            var card = Card("银行大厅");
            card.Add(Note("能办到哪一级看总资产。外国银行的卡能做那一国的市场；U 卡和托管卡能做所有外盘。"));
            card.Add(Filters(catalog));
            int shown = 0;
            for (int b = 0; b < catalog.Banks.Count; b++)
            {
                BankBrand bank = catalog.Banks[b];
                if (_country != null && bank.CountryName != _country)
                    continue;
                if (_kind.Length > 0 && !bank.Issues(_kind))
                    continue;
                if (_openableOnly && !CanOpenAny(catalog, bank, banking, equity))
                    continue;
                shown++;
                var row = Desk.Box("setting-line");
                row.Add(Mark(bank, b));
                var info = Desk.Box("entry-info");
                info.Add(Desk.Text(bank.Name + "   /   " + CountryLabel(bank.CountryName), "v"));
                info.Add(Note(bank.Note + "   ·   " + (bank.IssueFee.Units == 0 ? "免开卡费" : "开卡费 " + EarningsCalendar.Big(bank.IssueFee))));
                row.Add(info);
                row.Add(Desk.Action("进入银行", () => Portal(bank)));
                card.Add(row);
            }
            if (shown == 0)
                card.Add(Note("没有符合条件的银行。"));
            return card;
        }

        static Color Accent(int index) => Color.HSVToRGB((0.57f + index * 0.381966f) % 1f, 0.63f, 0.88f);

        // Each house has its own colour, monogram and seal.
        static VisualElement Mark(BankBrand bank, int index)
        {
            var icon = Desk.Box("seal");
            icon.style.backgroundColor = Accent(index) * new Color(0.30f,0.30f,0.30f,1);
            icon.generateVisualContent += ctx =>
            {
                var p = ctx.painter2D;
                p.lineWidth = 2;
                p.strokeColor = Accent(index);
                int sides = 4 + index % 5;
                p.BeginPath();
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2 / sides - Mathf.PI / 2 + index / 5 * 0.10f;
                    var point = icon.contentRect.center + new Vector2(Mathf.Cos(a), Mathf.Sin(a))*23;
                    if (i == 0) p.MoveTo(point); else p.LineTo(point);
                }
                p.ClosePath();
                p.Stroke();
            };
            icon.Add(Desk.Text(bank.Name.Substring(0,1), "seal-letter"));
            return icon;
        }

        void Portal(BankBrand bank)
        {
            Desk.Modal(Root, close =>
            {
                var catalog = _sim.BankBook;
                var banking = _sim.Banking;
                int index = catalog.Banks.IndexOf(bank);
                var panel = Desk.Box("dialog");
                panel.style.width = 760;
                var banner = Desk.Box("bank-banner");
                banner.style.backgroundColor = Accent(index) * new Color(0.34f,0.34f,0.34f,1);
                banner.Add(Mark(bank,index));
                var name = Desk.Box("entry-info");
                name.Add(Desk.Text(bank.Name, "headline"));
                name.Add(Desk.Text(CountryLabel(bank.CountryName) + "    /    " + bank.Note));
                banner.Add(name);
                panel.Add(banner);
                panel.Add(Kv("开卡费用", bank.IssueFee.ToYuanString() + " 元"));
                panel.Add(Kv("外盘附加费率", Bps(bank.FxBps + bank.CommissionExtraBps)));
                panel.Add(Desk.Text("我的银行卡与可选服务", "section"));
                foreach (string kind in bank.KindList)
                {
                    var owned = banking.Find(bank.Id, kind);
                    var equity = _sim.Equity();
                    int best = catalog.BestRank(bank, kind, equity);
                    string deny = catalog.Deny(bank, kind, equity, banking);
                    var line = Desk.Box("setting-line");
                    line.Add(Desk.Text(catalog.KindName(kind) + "    " + (owned == null ? "未开通" : catalog.RankLabel(owned.Rank))));
                    if (owned != null)
                    {
                        bool active = banking.ActiveBankId == bank.Id && banking.ActiveKind == kind;
                        var use = Desk.Action(active ? "当前用卡" : "使用此卡", () => { close(); _onUse(bank.Id,kind); });
                        use.SetEnabled(!active);
                        line.Add(use);
                    }
                    if (owned == null || best > owned.Rank)
                    {
                        var issue = Desk.Action((owned == null ? "开通" : "升级") + (best > 0 ? catalog.RankLabel(best) : ""),
                            () => { close(); _onOpen(bank.Id, kind); });
                        issue.SetEnabled(deny == null && best > 0);
                        line.Add(issue);
                    }
                    panel.Add(line);
                    if (deny != null) panel.Add(Note(deny));
                }
                panel.Add(Desk.Action("返回银行大厅", close));
                return panel;
            });
        }

        static bool CanOpenAny(BankCatalog catalog, BankBrand bank, PlayerBanking banking, Money equity)
        {
            for (int k = 0; k < bank.KindList.Count; k++)
            {
                string kind = bank.KindList[k];
                HeldCard owned = banking.Find(bank.Id, kind);
                int best = catalog.BestRank(bank, kind, equity);
                if (catalog.Deny(bank, kind, equity, banking) == null && (owned == null || owned.Rank < best))
                    return true;
            }
            return false;
        }

        static VisualElement Emigration(BankCatalog catalog, Action onEmigrate)
        {
            var card = Card("移民");
            card.Add(Note("移民后不再受本国居民的开户和外盘限制，但要一次付清 " + EarningsCalendar.Big(catalog.EmigrateFee) + "。"));
            var row = new VisualElement();
            row.AddToClassList("btn-row");
            var go = Btn("付费移民");
            go.style.flexGrow = 0;
            go.style.width = 160;
            go.clicked += () => onEmigrate();
            row.Add(go);
            card.Add(row);
            return card;
        }

        static CardLevel NextLevel(BankCatalog catalog, Money equity)
        {
            CardLevel best = null;
            for (int i = 0; i < catalog.Levels.Count; i++)
            {
                CardLevel level = catalog.Levels[i];
                if (level.Equity.Units <= equity.Units)
                    continue;
                if (best == null || level.Equity.Units < best.Equity.Units)
                    best = level;
            }
            return best;
        }

        static string Signature(BankCatalog catalog, PlayerBanking banking, Money equity)
        {
            var text = new System.Text.StringBuilder();
            text.Append(banking.Resident).Append(banking.Emigrated).Append('|')
                .Append(banking.ActiveBankId).Append('/').Append(banking.ActiveKind).Append('|')
                .Append(banking.Debt.Units / Money.UnitsPerYuan).Append('|');
            for (int i = 0; i < banking.Cards.Count; i++)
                text.Append(banking.Cards[i].BankId).Append(banking.Cards[i].Kind).Append(banking.Cards[i].Rank).Append(';');
            // Repaint when the reachable card level changes, not on every price tick.
            int tier = 0;
            for (int i = 0; i < catalog.Levels.Count; i++)
            {
                if (equity.Units >= catalog.Levels[i].Equity.Units)
                    tier++;
            }
            text.Append('|').Append(tier);
            return text.ToString();
        }

        static string Bps(int bps)
        {
            return (bps / 100) + "." + (bps % 100).ToString("00") + "%";
        }

        static VisualElement Card(string title)
        {
            var card = new VisualElement();
            card.AddToClassList("card");
            card.style.maxWidth = 1140;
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
            label.style.marginTop = 4;
            return label;
        }

        static Button Btn(string text)
        {
            var button = new Button { text = text };
            button.AddToClassList("btn");
            return button;
        }
    }
}
