using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    public sealed class NewsPage
    {
        public readonly VisualElement Root = Desk.Box("news-root");
        readonly ScrollView _list = new ScrollView();
        // [任务 09b] 阅读页独立布局，避免继承盘面的工具栏高度。
        readonly VisualElement _filters = Desk.Box("press-filters");
        readonly VisualElement _reader = Desk.Box("reading-room");
        string _exchange = "";
        NewsEvent _selected, _latest;
        GameSimulation _sim;
        Action<string> _open;
        int _feel;
        bool _phone;
        public event Action<string, int> StoryStanceClicked;
        static readonly string[] Ids = { "", "dongfang", "xindalu", "xiangjiang", "crypto", "dazong" };
        static readonly string[] Names = { "全部", "东方", "新大陆", "香江", "加密", "大宗" };

        // [任务 09b / 12] 左列显示报道来源和发布时间，右列固定阅读区。
        readonly Label _feedCount = Desk.Text("", "press-count");
        Button _activeRow;
        int _day;

        public NewsPage()
        {
            var title = Desk.Box("press-head");
            title.Add(Desk.Text("资讯中心", "press-heading"));
            title.Add(_feedCount);
            title.Add(_filters);
            Root.Add(title);
            var desk = Desk.Box("press-split");
            _list.AddToClassList("press-feed");
            desk.Add(_list);
            desk.Add(_reader);
            Root.Add(desk);
        }

        // [任务 09b] 收盘跨日时刷新批注权限，阅读旧闻时保留所选版面。
        public void Show(GameSimulation sim, int feelLevel, Action<string> openStock)
        {
            _open = openStock;
            var tape = sim.NewsTape;
            var last = tape.Count > 0 ? tape[tape.Count - 1] : null;
            bool changed = _day != sim.Clock.TradingDayIndex || _feel != feelLevel;
            if (_sim == sim && last == _latest && !changed) return;
            if (_sim != sim)
            {
                _selected = null;
                _exchange = "";
                _list.scrollOffset = Vector2.zero;
            }
            _sim = sim;
            _day = sim.Clock.TradingDayIndex;
            _feel = feelLevel;
            _latest = last;
            Refresh(changed);
        }

        // [任务 09b / 14] 切换交易所时回到列表顶部。定时更新消息时保留当前文章。
        void Refresh(bool updateReader = false)
        {
            _filters.Clear();
            for (int i = 0; i < Ids.Length; i++)
            {
                string id = Ids[i];
                var filter = Desk.Action(Names[i], () =>
                {
                    _exchange = id;
                    _selected = null;
                    _list.scrollOffset = Vector2.zero;
                    Refresh();
                }, "press-tab");
                filter.EnableInClassList("is-on", _exchange == id);
                _filters.Add(filter);
            }

            _activeRow = null;
            _list.Clear();
            Button first = null;
            var tape = _sim.NewsTape;
            for (int i = tape.Count - 1; i >= 0; i--)
            {
                NewsEvent item = tape[i];
                if (_exchange != "" && _exchange != item.Exchange && item.Exchange != "global" && item.Exchange != "") continue;
                var story = FeedRow(item);
                if (first == null) first = story;
                if (_selected == item) _activeRow = story;
                _list.Add(story);
            }
            _feedCount.text = _list.childCount + " 篇";
            if (first == null)
            {
                _selected = null;
                _reader.Clear();
                _reader.Add(Opening(_sim));
                _list.Add(Desk.Text("本市场还没有快讯。可以从底栏跳到下一事件，或切到其他市场查看。", "hint"));
            }
            else if (_activeRow == null) Select(first);
            else if (updateReader) Read();
        }

        // [任务 09b / 03] 信息源与行情分列。让子元素将指针命中交给整行按钮。
        Button FeedRow(NewsEvent item)
        {
            var story = new Button { userData = item };
            story.AddToClassList("news-row");
            story.clicked += () => Select(story);
            story.EnableInClassList("is-current", _selected == item);
            var meta = Desk.Box("press-meta");
            meta.Add(Desk.Text(Source(item), "press-source"));
            if (item.Major) meta.Add(Desk.Text("要闻", "press-major"));
            var issued = Desk.Text(Stamp(item), "press-when");
            if (item.DateText.Length > 0) issued.AddToClassList("press-numeric");
            meta.Add(issued);
            story.Add(meta);
            story.Add(Desk.Text(item.Headline, "press-headline"));
            if (item.AffectedCount > 0)
            {
                var move = Desk.Text(Reaction(item), "press-reaction");
                move.style.color = QuoteColors.ForChange(item.ReactionBps);
                story.Add(move);
            }
            foreach (var content in story.Query<VisualElement>().ToList())
                if (content != story) content.pickingMode = PickingMode.Ignore;
            return story;
        }

        // [任务 09b / 14] 阅读状态兼容鼠标、焦点和键盘提交。
        void Select(Button story)
        {
            _activeRow?.RemoveFromClassList("is-current");
            _activeRow = story;
            _activeRow.AddToClassList("is-current");
            _selected = (NewsEvent)story.userData;
            _phone = _selected.IsSocial;
            Read();
        }

        void Read()
        {
            if (_selected == null) return;
            _reader.Clear();
            var modes = Desk.Box("press-modes");
            var paper = Desk.Action("报纸版", () => { _phone = false; Read(); }, "press-tab");
            var phone = Desk.Action("手机动态", () => { _phone = true; Read(); }, "press-tab");
            paper.name = "news-tab-paper";
            phone.name = "news-tab-phone";
            paper.EnableInClassList("is-on", !_phone);
            phone.EnableInClassList("is-on", _phone);
            modes.Add(paper);
            modes.Add(phone);
            if (!string.IsNullOrEmpty(_selected.Ticker))
            {
                var link = Desk.Action("查看 " + _selected.Ticker + "  →", () => _open(_selected.Ticker), "press-tab");
                link.AddToClassList("press-link");
                modes.Add(link);
            }
            _reader.Add(modes);
            _reader.Add(Article(_sim, _selected, _phone, _feel));
            if (_selected.ArchetypeId != null &&
                _selected.ArchetypeId.StartsWith("story:", StringComparison.Ordinal))
            {
                bool today = _selected.TradingDayIndex == _sim.Clock.TradingDayIndex;
                int? marked = _sim.StoryStance(_selected.ArchetypeId);
                var stance = Desk.Box("press-stance");
                void Stance(string label, int value)
                {
                    var b = Desk.Action(label, () =>
                    {
                        StoryStanceClicked?.Invoke(_selected.ArchetypeId, value);
                        Read();
                    }, "press-tab");
                    b.EnableInClassList("is-on", marked == value);
                    stance.Add(b);
                }
                if (today)
                {
                    stance.Add(Desk.Text("我的批注", "press-source"));
                    Stance("看多", 1);
                    Stance("观望", 0);
                    Stance("看空", -1);
                }
                else if (marked.HasValue)
                    stance.Add(Desk.Text("我的批注    " + (marked > 0 ? "看多" : marked < 0 ? "看空" : "观望"), "press-source"));
                if (stance.childCount > 0) _reader.Add(stance);
            }
        }

        public static string Stamp(NewsEvent item) =>
            (item.DateText.Length > 0 ? item.DateText : "第 " + (item.TradingDayIndex + 1) + " 日")
            + "  " + (item.MinuteOfDay / 60).ToString("00") + ":" + (item.MinuteOfDay % 60).ToString("00");

        static string Source(NewsEvent item)
        {
            if (item.ArchetypeId.StartsWith("case:"))
            {
                int end = item.Headline.IndexOf('】');
                if (item.Headline.StartsWith("【") && end > 1) return item.Headline.Substring(1, end - 1);
                return item.ArchetypeId == "case:4" ? "调查组 · 核验公告" : "调查组 · 线索摘录";
            }
            if (item.IsSocial) return "市声 · 社区动态";
            if (item.Headline.Contains("公告") || item.Headline.Contains("季报")) return "公司披露";
            if (!string.IsNullOrEmpty(item.Sector)) return "产业观察";
            return string.IsNullOrEmpty(item.Ticker) ? "宏观经济部" : "临江财经报";
        }

        // [任务 09b] 信息流和详情使用同一涨跌幅精度。
        static string Percent(NewsEvent item) =>
            (item.ReactionBps > 0 ? "+" : "") + (item.ReactionBps / 100m).ToString("0.00") + "%";

        public static string Reaction(NewsEvent item)
        {
            if (item.AffectedCount == 0) return "暂无同期报价";
            string move = Percent(item);
            return item.Before.Units > 0
                ? item.Ticker + "    " + item.Before.ToYuanString() + " → " + item.After.ToYuanString() + "    " + move
                : item.AffectedCount + " 个品种当分钟平均    " + move;
        }

        static string Explain(GameSimulation sim, NewsEvent item, string sector)
        {
            string m = BusinessCopy.Metric(item.Metric, sector) ?? "";
            if (item.ArchetypeId == "case:0") return sim.CaseQuestion + " 这是首份材料。第 " + sim.CaseClueDay(1) + " 日的文件会说明核对标准。";
            if (item.ArchetypeId == "case:1") return sim.CaseGuide + " 将这条规则与手记里的第一份材料对读。";
            if (item.ArchetypeId == "case:2") return sim.CaseGuide + " 独立核验材料已收录。请在第 " + sim.CaseVerdictDay + " 日 " + sim.CaseDeadlineText + " 前到手记提交判断。";
            if (item.ArchetypeId == "case:4") return sim.CaseReview;
            if (m == "平均保费" || m == "新签保单量") return "一张新保单会带来保费，也会增加未来的赔付责任。下一期经营简报中，承保规模和赔付支出需要放在一起读。";
            if (m == "运营成本" || m == "服务能力" || m == "正常运营网点占比") return "固定开支按月支付，实际业务量却每天在变。分支机构处理的申请越少，每份合同分摊到的开支就越高。";
            if (m == "平均服务价格" || m == "服务费率") return "现有合同通常要到续约时才会采用新费率，本期收入还取决于续签率和客户数量。";
            if (m.Contains("订单")) return "签约、交付、回款是三个不同的时间点。框架协议中有多少转为实际采购，要等下一批交付记录才能看清。";
            if (m.Contains("成本") || m.Contains("费用")) return "如果合同售价已经锁定，支出变化先体现在利润率上。原料库存和采购合同会让这项变化分几批进入报表。";
            if (m.Contains("产能") || m.Contains("开工")) return "产线能开多久，取决于订单和原料供应。额定产能与实际出货之间，还隔着良率、检验和交付周期。";
            if (m.Contains("库存") || m.Contains("供应")) return "库存同时受新增供给和提货速度影响。港口到货与仓库出库的时间差也会改变短期数据。";
            if (m.Contains("价")) return "价格调整影响每笔收入，但客户也可能改变采购量。观察下一期披露时，需要同时比较销量和售价。";
            if (m.Contains("链上") || m.Contains("质押")) return "链上活动按地址记录，同一个参与者可以持有多个地址。活跃度变化和真实用户增减并不等同。";
            if (m.Contains("量") || m.Contains("用户")) return "数量变化会传导至收入端。促销、季节因素和客户集中采购都可能造成短期波动，持续性仍待后续数据核实。";
            if (item.IsSocial) return "该消息来自社区转述，尚缺完整的原始材料。后续公告如有补充，请以新披露的时间和内容为准。";
            if (item.Major) return "事件公布后，市场正在重新评估此前的预期。盘中价格记录了当时的分歧，实际经营结果要等下一次正式披露。";
            return "本次报道记录消息发布时的市场反应。同期成交也受其他消息、流动性和交易限制影响。";
        }

        // [任务 09b] 列表和盘中弹窗复用同一版面与同一报道数据。
        static ScrollView Sheet(bool phone)
        {
            var sheet = new ScrollView(ScrollViewMode.Vertical);
            sheet.AddToClassList(phone ? "phone" : "paper");
            return sheet;
        }

        // [任务 09b / 03] 状态栏时钟取报道发布时间，图标为终端装饰。
        static VisualElement StatusBar(NewsEvent item)
        {
            var bar = Desk.Box("phone-status");
            bar.name = "news-phone-status";
            var time = Desk.Text((item.MinuteOfDay / 60).ToString("00") + ":" +
                (item.MinuteOfDay % 60).ToString("00"), "press-numeric");
            bar.Add(time);
            var signal = Desk.Box("phone-signal");
            for (int i = 0; i < 4; i++)
            {
                var barLine = Desk.Box("phone-signal-bar");
                barLine.style.height = 4 + i * 3;
                signal.Add(barLine);
            }
            bar.Add(signal);
            var battery = Desk.Box("phone-battery");
            battery.Add(Desk.Box("phone-charge"));
            bar.Add(battery);
            bar.Add(Desk.Box("phone-terminal"));
            return bar;
        }

        // [任务 09b] 发帖人与编辑采用不同底色、位置和署名。
        static VisualElement Message(string name, string text, bool reply)
        {
            var row = Desk.Box("phone-message");
            row.EnableInClassList("is-reply", reply);
            var portrait = Desk.Box("phone-portrait");
            portrait.Add(Desk.Box("phone-person"));
            portrait.Add(Desk.Box("phone-shoulders"));
            row.Add(portrait);
            var content = Desk.Box("phone-content");
            content.Add(Desk.Text(name, "phone-person-name"));
            content.Add(Desk.Text(text, "phone-bubble"));
            row.Add(content);
            return row;
        }

        // [任务 09b] 报头、版别、来源、正文和手记分层，特刊沿用同一编辑样式。
        static void Masthead(VisualElement sheet, string imprint)
        {
            var mast = Desk.Box("press-mast");
            mast.Add(Desk.Text("临 江 财 经 报", "masthead"));
            mast.Add(Desk.Text("LINJIANG FINANCIAL DAILY", "press-en"));
            sheet.Add(mast);
            sheet.Add(Desk.Text(imprint, "press-imprint"));
        }

        // [任务 09b / 03] 仅显示已发布事件的同期行情，信息网研判沿用原有解锁条件。
        static void Snapshot(VisualElement sheet, NewsEvent item, int feel)
        {
            var quote = Desk.Box("press-snapshot");
            quote.Add(Desk.Text("发布当分钟  /  行情记录", "press-source"));
            if (item.AffectedCount > 0 && item.Before.Units > 0)
            {
                var prices = Desk.Box("press-prices");
                if (!string.IsNullOrEmpty(item.Ticker)) prices.Add(Desk.Text(item.Ticker, "press-symbol"));
                prices.Add(Desk.Text(item.Before.ToYuanString(), "press-numeric"));
                prices.Add(Desk.Text("→", "press-source"));
                prices.Add(Desk.Text(item.After.ToYuanString(), "press-numeric"));
                var move = Desk.Text(Percent(item), "press-numeric");
                move.style.color = QuoteColors.ForChange(item.ReactionBps);
                prices.Add(move);
                quote.Add(prices);
            }
            else
            {
                var move = Desk.Text(Reaction(item), "article-text");
                if (item.AffectedCount > 0) move.style.color = QuoteColors.ForChange(item.ReactionBps);
                quote.Add(move);
            }
            if (feel > 0 && item.FairDeltaBps != 0)
                quote.Add(Desk.Text("信息网研判    " + (item.FairDeltaBps > 0 ? "偏正面" : "偏负面") +
                    (feel >= 2 ? "    模型估值调整 " + (item.FairDeltaBps / 100m).ToString("0.00") + "%" : ""), "article-text"));
            sheet.Add(quote);
        }

        // [任务 09b] 与报纸版共享解释、影响期和行情，不在手机端补造消息。
        public static VisualElement Article(GameSimulation sim, NewsEvent item, bool phone, int feel)
        {
            var sheet = Sheet(phone);
            Book book = string.IsNullOrEmpty(item.Ticker) ? null : sim.FindBook(item.Ticker);
            string scope = book != null ? book.Name + "  ·  " + book.Sector :
                !string.IsNullOrEmpty(item.Sector) ? item.Sector + "板块" : "市场综述";
            string note = Explain(sim, item, book?.Sector ?? item.Sector);
            string detail = "";
            if (!string.IsNullOrEmpty(item.Metric))
            {
                detail = BusinessCopy.Metric(item.Metric, book?.Sector ?? item.Sector) +
                    (item.MetricSign == 0 ? "" : item.MetricSign > 0 ? "上升" : "下降");
                if (item.DurationDays > 0) detail += "    /    模拟影响期 " + item.DurationDays + " 天";
            }
            if (phone)
            {
                sheet.Add(StatusBar(item));
                var title = Desk.Box("phone-title");
                title.Add(Desk.Text("市声", "phone-channel"));
                title.Add(Desk.Text(scope, "press-source"));
                sheet.Add(title);
                sheet.Add(Desk.Text(Stamp(item) + "  ·  " + Source(item), "phone-time"));
                sheet.Add(Message("市场观察员", item.Headline, false));
                sheet.Add(Message("数据编辑  ·  跟帖", note, true));
                if (!string.IsNullOrWhiteSpace(detail)) sheet.Add(Desk.Text(detail, "phone-metric"));
            }
            else
            {
                Masthead(sheet, Stamp(item) + "    /    " + Source(item));
                sheet.Add(Desk.Text(scope + "    /    " + (item.Major ? "要闻" : "快讯"), "byline"));
                sheet.Add(Desk.Text(item.Headline, "lead"));
                sheet.Add(Desk.Text("记者手记", "byline"));
                sheet.Add(Desk.Text(note, "article-text"));
                if (!string.IsNullOrWhiteSpace(detail)) sheet.Add(Desk.Text(detail, "article-text"));
            }
            Snapshot(sheet, item, feel);
            return sheet;
        }

        // [任务 09b / 06b] 开局特刊与图表的新闻入口用语一致。
        public static VisualElement Opening(GameSimulation sim)
        {
            var sheet = Sheet(false);
            Masthead(sheet, sim.Clock.Date + "    /    开局特刊    /    模拟市场");
            if (sim.Chapter != null)
            {
                Scenario ch = sim.Chapter;
                sheet.Add(Desk.Text(ch.Start.Year + "    /    " + ch.Title, "lead"));
                sheet.Add(Desk.Text(ch.Intro, "article-text"));
                sheet.Add(Desk.Text(string.Join("   ·   ", ch.Names), "byline"));
                sheet.Add(Desk.Text("期限 " + ch.Days + " 个交易日。" + ch.Requirements(sim.CampaignV3) +
                    "工作收入、奖金和自营拨款不计入。点上方「目标」可查看每一项的进度和差额。", "article-text"));
                if (sim.Investigation)
                    sheet.Add(Desk.Text("本期调查    " + sim.CaseTitle + "    /    第 " + sim.CaseVerdictDay + " 日 " + sim.CaseDeadlineText + " 截稿。打开「手记」核对证据。", "byline"));
                return sheet;
            }
            sheet.Add(Desk.Text("临江精密走向海外，供货谈判能否变成订单？", "lead"));
            sheet.Add(Desk.Text("本报产业组  ·  机械设备", "byline"));
            sheet.Add(Desk.Text("临江精密正在寻找新的海外客户。设备厂签下框架协议后，还需要排产、验收、收款。接下来几周，留意展会消息和公司的正式公告，看看两者有何差别。", "article-text"));
            sheet.Add(Desk.Text("本局速览    /    " + DifficultyPreset.Label(sim.Hardcore ? DifficultyPreset.Hardcore : SessionLaunch.Difficulty), "byline"));
            sheet.Add(Desk.Text((sim.Banking.Resident ? "本国居民从东方市场开始，银行页可以查看其他市场的开通条件。" : "五个市场均可浏览，各市场的交易时间、费用和交收规则见帮助。") +
                (sim.Hardcore ? " 硬核模式中，破产或入狱会结束本局。" : " 在生涯页可以体验工作、参加考核。"), "article-text"));
            sheet.Add(Desk.Text(sim.MentorNext, "article-text"));
            sheet.Add(Desk.Text("首日导读    搜索 LJ001 查看临江精密。点击图表上方的新闻标记可查看原文。新闻可能改变订单、成本和季报，也可能只是改变市场情绪。", "article-text"));
            return sheet;
        }
    }
}
