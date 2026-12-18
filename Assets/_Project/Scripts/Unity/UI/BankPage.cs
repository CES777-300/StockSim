using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    public sealed partial class BankPage
    {
        public readonly ScrollView Root = new ScrollView(ScrollViewMode.Vertical);
        public Func<ICommand, CommandResult> Transact;
        string _painted = "", _kind = "", _country, _query = "", _lobby = "全部银行";
        bool _openableOnly;
        float _lobbyOffset;
        GameSimulation _sim;
        BankBrand _bank;
        Action<string, string> _onOpen;
        Action<string, string> _onUse;
        Action _onEmigrate;

        public BankPage()
        {
            Root.name = "bank-page";
            Root.AddToClassList("bank-page");
            Desk.Center(Root, 1580);
            Root.contentViewport.RegisterCallback<GeometryChangedEvent>(e =>
            {
                if (_bank != null) SizeBody(Root.Q("bank-atm-body"), e.newRect.height);
            });
        }

        public void Show(GameSimulation sim, Action<string, string> onOpen, Action<string, string> onUse, Action onEmigrate)
        {
            if (_sim != sim)
            {
                _bank = null;
                _lobbyOffset = 0;
                _query = _kind = "";
                _lobby = "全部银行";
                _country = null;
                _openableOnly = false;
                // [任务 08] 每个新局默认使用桌面键鼠输入。
                _showKeypad = false;
                Invalidate();
            }
            _sim = sim;
            _onOpen = onOpen;
            _onUse = onUse;
            _onEmigrate = onEmigrate;
            string key = Signature(sim.BankBook, sim.Banking, sim.Equity()) + "|" + sim.RunDay + "|" +
                sim.BankTotal.Units + "|" + sim.BankCashAvailable.Units + "|" + sim.ActiveTicker;
            if (_bank != null) key += "|" + sim.Vault(_bank.Id).Revision;
            if (_painted == key) return;
            _painted = key;
            Draw(Root.scrollOffset.y);
        }

        public void Invalidate() => _painted = "";

        void Draw(float scroll = 0)
        {
            Root.Clear();
            Root.contentContainer.style.paddingTop = _bank == null ? 16 : 5;
            Root.contentContainer.style.paddingBottom = _bank == null ? 30 : 4;
            if (_bank == null) DrawLobby(); else DrawBranch();
            Root.schedule.Execute(() => Root.scrollOffset = new Vector2(0, scroll));
        }

        void Portal(BankBrand bank)
        {
            if (_bank == null) _lobbyOffset = Root.scrollOffset.y;
            _bank = bank;
            SelectPage("home");
        }

        void Back()
        {
            _bank = null;
            Draw(_lobbyOffset);
        }

        static Label Text(string text, string css = "bn-text")
        {
            var label = Desk.Text(text, css);
            label.pickingMode = PickingMode.Ignore;
            return label;
        }

        static Button Action(string text, Action callback, string name = null, string css = "bn-button")
        {
            var button = Desk.Action(text, callback, css);
            if (name != null) button.name = name;
            return button;
        }

        static VisualElement Plate(BankBrand bank, float width)
        {
            var tile = Desk.Box("bn-wordmark");
            tile.Add(BankIdentity.Wordmark(bank.Id, width));
            return tile;
        }

        // [任务 03 / 07 / 08] 单位放在指标标题，只有纯数字使用等宽字形。
        static VisualElement Metric(string label, string amount)
        {
            var col = Desk.Box("bn-col");
            bool money = amount.EndsWith(" 元", StringComparison.Ordinal);
            col.Add(Text(money ? label + "（元）" : label, "bn-muted"));
            var value = Text(money ? amount.Substring(0, amount.Length - 2) : amount, "bn-value");
            if (money) value.AddToClassList("bn-tabular");
            col.Add(value);
            return col;
        }

        static string Cash(Money amount) => amount.ToYuanString() + " 元";
        static string CountryLabel(string country) => string.IsNullOrEmpty(country) ? "离岸" : country;

        // [任务 07] 大厅筛选、搜索和卡片随可用宽度换行。
        void DrawLobby()
        {
            BankCatalog catalog = _sim.BankBook;
            PlayerBanking banking = _sim.Banking;
            var top = Desk.Box("bn-row");
            var title = Text("银行大厅", "bn-title");
            title.style.flexGrow = 1;
            top.Add(title);
            foreach (string mode in new[] { "全部银行", "有存款", "我的卡包", "身份与市场" })
            {
                var tab = Action(mode, () => { _lobby = mode; Draw(); });
                tab.EnableInClassList("is-on", mode == _lobby);
                top.Add(tab);
            }
            Root.Add(top);
            var totals = Desk.Box("bn-totals");
            totals.Add(Metric("可存交易现金", Cash(_sim.BankCashAvailable)));
            totals.Add(Metric("全部银行存款", Cash(_sim.BankTotal)));
            totals.Add(Metric("当前交易卡", banking.Cards.Count == 0 ? "未使用银行卡" : banking.Label(catalog)));
            totals.Add(Metric("账户总资产", Cash(_sim.Equity())));
            Root.Add(totals);
            if (_lobby == "我的卡包")
            {
                Root.Add(Held(catalog, banking, _onUse));
                Root.Add(Note("进入 ATM 后打开「银行卡」，可申领新卡或升级。"));
                Root.Add(Action("查看全部银行", () => { _lobby = "全部银行"; Draw(); }));
                return;
            }
            if (_lobby == "身份与市场")
            {
                var info = Desk.Box("bn-row");
                var who = Identity(_sim,catalog,banking,_sim.Equity());
                var access = Access(_sim,catalog,banking);
                who.style.flexGrow = access.style.flexGrow = 1;
                who.style.flexBasis = access.style.flexBasis = 0;
                who.style.marginRight = 16;
                info.Add(who);
                info.Add(access);
                Root.Add(info);
                if (banking.Resident && !banking.Emigrated) Root.Add(Emigration(catalog,_onEmigrate));
                return;
            }

            var filters = Desk.Box("bn-filters");
            var grid = Desk.Box("bn-grid");
            // [任务 07] 仅在经过断点时切换列数，不在尺寸回调里重建按钮。
            grid.RegisterCallback<GeometryChangedEvent>(e =>
            {
                grid.EnableInClassList("bn-two", e.newRect.width < 1200);
                grid.EnableInClassList("bn-one", e.newRect.width < 800);
            });
            var search = new TextField { name = "bank-search" };
            search.AddToClassList("bare-field");
            search.AddToClassList("bn-search");
            search.textEdition.placeholder = "搜索银行、柜员或专属服务";
            search.SetValueWithoutNotify(_query);
            search.RegisterValueChangedCallback(e => { _query = e.newValue.Trim(); FillGrid(grid); });
            filters.Add(search);
            var countries = new List<string>();
            foreach (var bank in catalog.Banks)
                if (!countries.Contains(bank.CountryName)) countries.Add(bank.CountryName);
            void Filter(string label, bool active, Action on)
            {
                var tab = Action(label, () => { on(); Draw(); }, null,"bn-filter");
                tab.EnableInClassList("is-on",active);
                filters.Add(tab);
            }
            Filter("全部地区",_country == null, () => _country = null);
            foreach (var country in countries)
                Filter(CountryLabel(country),_country == country, () => _country = country);
            Root.Add(filters);
            filters = Desk.Box("bn-filters");
            Filter("全部卡种",_kind == "", () => _kind = "");
            foreach (var pair in catalog.KindNames)
                Filter(pair.Value, _kind == pair.Key, () => _kind = pair.Key);
            Filter("可办新卡或升级",_openableOnly, () => _openableOnly = !_openableOnly);
            filters.Add(Text("无需办卡即可存取款。各行独立记账，存款计入总资产。","bn-caption"));
            Root.Add(filters);
            FillGrid(grid);
            Root.Add(grid);
        }

        void FillGrid(VisualElement grid)
        {
            grid.Clear();
            var catalog = _sim.BankBook;
            Money equity = _sim.Equity();
            foreach (BankBrand bank in catalog.Banks)
            {
                var vault = _sim.Vault(bank.Id);
                if (_lobby == "有存款" && vault.Balance.Units <= 0) continue;
                if (_country != null && bank.CountryName != _country) continue;
                if (_kind.Length > 0 && !bank.Issues(_kind)) continue;
                if (_openableOnly && !CanOpenAny(catalog,bank,_sim.Banking,equity)) continue;
                if ((bank.Name+bank.Id+vault.SpecialName+vault.Staff).IndexOf(_query,StringComparison.OrdinalIgnoreCase) < 0) continue;
                var card = Action("", () => Portal(bank), "bank-open-" + bank.Id, "bn-branch");
                // [任务 07 / 14] 整张卡使用暗底，行徽、行名与账户状态各自可辨。
                var header = Desk.Box("bn-cardtop");
                header.Add(BankIdentity.Badge(bank.Id, bank.Name));
                var status = Desk.Box("bn-status");
                status.EnableInClassList("is-blocked", vault.Blocked);
                status.Add(Desk.Box("bn-status-dot"));
                status.Add(Text(vault.Status, "bn-stamp"));
                header.Add(status);
                card.Add(header);

                var body = Desk.Box("bn-cardbody");
                var service = Desk.Box("bn-benefit");
                service.Add(Text(CountryLabel(bank.CountryName) + "    /    " + vault.SpecialName, "bn-service"));
                if (vault.Balance.Units > 0)
                {
                    var balance = Desk.Box("bn-saved");
                    balance.Add(Text("存款余额（元）", "bn-muted"));
                    balance.Add(Text(vault.Balance.ToYuanString(), "bn-tabular"));
                    service.Add(balance);
                }
                else
                    service.Add(Text(bank.Note + "    /    " + (bank.IssueFee.Units == 0 ?
                        "免开卡费" : "开卡费 " + Cash(bank.IssueFee)), "bn-muted"));
                body.Add(service);
                body.Add(Text("进入 ATM  →","bn-enter"));
                card.Add(body);
                card.tooltip = bank.Name + "   ·   " + vault.SpecialDescription;
                // [任务 07] 图文只负责显示，保留整张卡片的鼠标命中。
                foreach (var item in card.Query<VisualElement>().ToList())
                    if (item != card) item.pickingMode = PickingMode.Ignore;
                grid.Add(card);
            }
            if (grid.childCount == 0)
                grid.Add(Text(_lobby == "有存款" ? "当前条件下暂无存款账户。" : "暂无符合条件的银行，请调整筛选条件。", "bn-text"));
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
                // [任务 07] 文字和色彩同时传达权限。
                row.ElementAt(1).style.color = ok ? Desk.Ink : Desk.Muted;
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
                if (bank != null) row.Add(Plate(bank, 134));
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

        bool CanOpenAny(BankCatalog catalog, BankBrand bank, PlayerBanking banking, Money equity)
        {
            for (int k = 0; k < bank.KindList.Count; k++)
            {
                string kind = bank.KindList[k];
                if (_kind.Length > 0 && _kind != kind) continue;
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
            card.style.maxWidth = 1580;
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
