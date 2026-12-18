using System;
using System.Collections.Generic;
using System.Text;

namespace StockSim.Core
{
    // Only the reader's markings belong in the save. The dated clippings come
    // from the public news tape and issued reports during simulation replay.
    public sealed class OutlookNote
    {
        public const int MaxLength = 220;
        public readonly bool Follow;
        public readonly string Text;
        public readonly string WrittenAt;

        public OutlookNote(bool follow, string text, string stamp)
        {
            Follow = follow;
            Text = text ?? "";
            WrittenAt = stamp ?? "";
        }

        internal static void Write(StringBuilder output, Dictionary<string, OutlookNote> notes)
        {
            if (notes.Count == 0) return;
            output.Append(",\"outlook\":[");
            bool first = true;
            foreach (var pair in notes)
            {
                if (!first) output.Append(',');
                first = false;
                output.Append("{\"key\":");
                CommandCodec.Str(output, pair.Key);
                output.Append(",\"text\":");
                CommandCodec.Str(output, pair.Value.Text);
                output.Append(",\"at\":");
                CommandCodec.Str(output, pair.Value.WrittenAt);
                output.Append(",\"follow\":").Append(pair.Value.Follow ? "true" : "false").Append('}');
            }
            output.Append(']');
        }

        internal static void Read(JsonValue source, Dictionary<string, OutlookNote> notes)
        {
            foreach (JsonValue row in source.Array)
            {
                string key = row.Require("key").AsString();
                string text = row.Require("text").AsString();
                if (string.IsNullOrEmpty(key) || text == null || text.Length > MaxLength) continue;
                notes[key] = new OutlookNote(row.Require("follow").AsBool(), text, row.Require("at").AsString());
            }
        }
    }

    public sealed class OutlookIssue
    {
        public readonly string Key, Category, Title, Brief, Source, Due, Result, Topic;
        public readonly int DueDay;
        public readonly IReadOnlyList<string> Clippings;
        public bool Published => !string.IsNullOrEmpty(Result);

        internal OutlookIssue(string key, string category, string topic, string title, string brief,
            string source, int dueDay, string due, string result, List<string> clippings)
        {
            Key = key;
            Category = category;
            Topic = topic;
            Title = title;
            Brief = brief;
            Source = source;
            DueDay = dueDay;
            Due = due;
            Result = result;
            Clippings = clippings;
        }
    }

    public sealed partial class GameSimulation
    {
        readonly Dictionary<string, OutlookNote> _outlookNotes = new Dictionary<string, OutlookNote>();
        readonly List<OutlookIssue> _publishedOutlook = new List<OutlookIssue>();
        readonly List<NewsEvent> _outlookWindow = new List<NewsEvent>();
        readonly Dictionary<string, NewsEvent> _storyDispatches = new Dictionary<string, NewsEvent>();
        static readonly OutlookNote NoNote = new OutlookNote(false, "", "");
        const int WindowDays = 3;

        public OutlookNote OutlookMark(string key) => _outlookNotes.TryGetValue(key, out var note) ? note : NoNote;

        public string TradeNote(int id) => OutlookMark("trade/" + id).Text;

        public bool WriteTradeNote(int id, string text)
        {
            if (text == null || text.Length > OutlookNote.MaxLength || !Trades.Exists(fill => fill.Id == id)) return false;
            string key = "trade/" + id;
            if (string.IsNullOrWhiteSpace(text)) _outlookNotes.Remove(key);
            else _outlookNotes[key] = new OutlookNote(false, text.Trim(), _date + "  " + Clock.TimeText);
            return true;
        }

        public bool SetOutlookMark(string key, bool follow, string text)
        {
            if (string.IsNullOrEmpty(key) || text == null || text.Length > OutlookNote.MaxLength) return false;
            OutlookIssue entry = ReadOutlook().Find(row => row.Key == key);
            if (entry == null) return false;
            OutlookNote prior = OutlookMark(key);
            text = text.Trim();
            if (entry.Published && prior.Text != text) return false;
            if (!follow && text.Length == 0)
                _outlookNotes.Remove(key);
            else
                _outlookNotes[key] = new OutlookNote(follow, text, text.Length == 0 ? "" :
                    prior.Text == text ? prior.WrittenAt : _date + "  " + Clock.TimeText);
            return true;
        }

        static int TopicSign(string id, bool policy)
        {
            if (policy)
            {
                switch (id)
                {
                    case "macro-dongfang-crackdown":
                    case "macro-crypto-crackdown":
                    case "sector-rectify":
                    case "sector-export-block": return -1;
                    case "sector-policy-up":
                    case "macro-xindalu-stimulus":
                    case "macro-xiangjiang-property":
                    case "macro-dongfang-stamp": return 1;
                }
            }
            else
            {
                switch (id)
                {
                    case "sector-demand-up":
                    case "order-win": return 1;
                    case "sector-demand-down":
                    case "order-loss": return -1;
                }
            }
            return 0;
        }

        void CollectOutlookNews()
        {
            foreach (var item in _news.LastPublished)
            {
                if (item.ArchetypeId.StartsWith("story:", StringComparison.Ordinal))
                    _storyDispatches[item.ArchetypeId] = item;
                else if (TopicSign(item.ArchetypeId, true) != 0 || TopicSign(item.ArchetypeId, false) != 0)
                    _outlookWindow.Add(item);
            }
        }

        // Capture every listed company's disclosure, including companies that
        // were not selected when the player skipped past the quarter end.
        void PublishOutlook()
        {
            if (EarningsCalendar.IsQuarterEnd(_date))
                foreach (var book in Books)
                    if (book.Operations != null && !string.IsNullOrEmpty(book.LastEarningsHeadline))
                        _publishedOutlook.Add(QuarterIssue(book, _day, _date, book.LastEarningsHeadline));
            if (RunDay % WindowDays == 0 || Chapter != null && RunDay == Chapter.Days)
            {
                if (Chapter == null)
                {
                    _publishedOutlook.Add(Briefing(true, _day, _date, true));
                    _publishedOutlook.Add(Briefing(false, _day, _date, true));
                }
                _outlookWindow.Clear();
            }
        }

        static string Clip(NewsEvent e) => e.DateText + "  " + (e.MinuteOfDay / 60).ToString("00")
            + ":" + (e.MinuteOfDay % 60).ToString("00") + "    " + e.Headline;

        OutlookIssue Briefing(bool policy, int end, CivilDate day, bool complete)
        {
            var items = new List<string>();
            int up = 0, down = 0;
            foreach (var e in _outlookWindow)
            {
                int sign = TopicSign(e.ArchetypeId, policy);
                if (sign == 0) continue;
                if (sign > 0) up++; else down++;
                items.Add(Clip(e));
            }
            string summary = policy ? "收紧 " + down + " 条    扶持 " + up + " 条" : "回暖 " + up + " 条    转弱 " + down + " 条";
            string result = "";
            if (complete)
            {
                if (items.Count == 0)
                    result = "本期没有符合口径的公开报道，保留判断。";
                else if (policy)
                    result = (down > 0 ? up > 0 ? "收紧与扶持并存。" : "本期出现收紧信号。" : "仅见扶持措施。") + summary;
                else
                    result = (up > down ? "正面消息较多。" : up == down ? "两类消息一样多。" : "转弱消息较多。") + summary;
            }
            int number = (end - _firstDay) / WindowDays + 1;
            return new OutlookIssue((policy ? "rules/" : "orders/") + end,
                policy ? "政策" : "行业", "第 " + number.ToString("00") + " 期",
                policy ? "监管政策会出现收紧信号吗？" : "订单与需求的回暖消息会更多吗？",
                summary, policy ? "三日内汇总公开的严查、行业整顿与出口限制，对照产业扶持、减税与刺激措施。"
                    : "三日内对照全市场公布的订单得失和行业需求报道。每条报道只记一次。",
                end, day + "  收盘", result, items);
        }

        OutlookIssue QuarterIssue(Book book, int day, CivilDate date, string release)
        {
            var clippings = new List<string>();
            for (int i = NewsTape.Count - 1; i >= 0 && clippings.Count < 5; i--)
            {
                var item = NewsTape[i];
                if (NewsDispatcher.Targets(item, book)) clippings.Add(Clip(item));
            }
            clippings.Reverse();
            int quarter = date.Month / 3;
            return new OutlookIssue("report/" + book.Ticker + "/" + day, "财报", book.Ticker,
                book.Name + "第" + "一二三四"[quarter-1] + "季度净利润会高于预期吗？",
                release == "" ? "一致预期    " + EarningsCalendar.Big(book.ConsensusProfit)
                    : "已披露净利润    " + EarningsCalendar.Big(book.LastReport.Profit),
                book.Sector + "    " + book.Rules.Name + "。以季末收盘后公司披露的报告为准。列出新闻库中最近五条相关报道。",
                day, date + "  收盘", release, clippings);
        }

        CivilDate DateFromToday(int offset)
        {
            CivilDate date = _date;
            while (offset-- > 0) date = TradingSession.NextWeekday(date);
            return date;
        }

        CivilDate DateAtStartOffset(int offset)
        {
            int distance = RunDay - 1 - offset;
            if (distance <= 0) return DateFromToday(-distance);
            CivilDate date = _date;
            while (distance > 0)
            {
                date = date.AddDays(-1);
                if (date.DayOfWeek != DayOfWeek.Saturday && date.DayOfWeek != DayOfWeek.Sunday) distance--;
            }
            return date;
        }

        public List<OutlookIssue> ReadOutlook()
        {
            var rows = new List<OutlookIssue>();
            if (Chapter == null && !(Phase == SessionPhase.Review && RunDay % WindowDays == 0))
            {
                int offset = WindowDays - 1 - (RunDay - 1) % WindowDays;
                rows.Add(Briefing(true, _day + offset, DateFromToday(offset), false));
                rows.Add(Briefing(false, _day + offset, DateFromToday(offset), false));
            }
            if (Investigation && !string.IsNullOrEmpty(CaseCompany) && Clues.Count > 0)
            {
                var items = new List<string>();
                foreach (var clue in Clues) items.Add(Clip(clue));
                rows.Add(new OutlookIssue("case", "特稿", CaseTitle, CaseQuestion,
                    CaseCompany + "    已公开 " + Clues.Count + " / 4 份材料", CaseGuide + " 在手记页提交正式判断。",
                    _firstDay + _caseVerdictDay - 1, DateAtStartOffset(_caseVerdictDay - 1) + "  " + CaseDeadlineText, Clues.Count >= 4 ? Clues[3].Headline : "", items));
            }
            if (Chapter != null)
            {
                for (int i = 0; i < Chapter.Names.Length; i++)
                {
                    string key = "story:" + Chapter.Id + "-" + i;
                    var report = ActiveInquiry?.Reports[i];
                    int offset = report != null ? report.Day - 1 : i * (Chapter.Days / 3);
                    int minute = report?.Minute ?? 582 + 45 * i;
                    _storyDispatches.TryGetValue(key, out var published);
                    rows.Add(new OutlookIssue(key, "特稿", Chapter.Sectors[i], report?.Question ?? Chapter.Names[i] + "将披露哪些新进展？",
                        Chapter.Title, "以本章当日首发报道为准。", _firstDay + offset,
                        DateAtStartOffset(offset) + "  " + (minute / 60).ToString("00") + ":" + (minute % 60).ToString("00"),
                        published?.Headline ?? "", new List<string>()));
                }
            }
            CivilDate date = _date;
            int day = _day;
            if (Phase == SessionPhase.Review) { date = TradingSession.NextWeekday(date); day++; }
            while (!EarningsCalendar.IsQuarterEnd(date)) { date = TradingSession.NextWeekday(date); day++; }
            if (Chapter == null || day < _firstDay + Chapter.Days)
            {
                var active = ActiveBook();
                if (active?.Operations != null) rows.Add(QuarterIssue(active, day, date, ""));
                foreach (var book in Books)
                    if (book != active && book.Operations != null)
                        rows.Add(QuarterIssue(book, day, date, ""));
            }
            for (int i = _publishedOutlook.Count - 1; i >= 0; i--) rows.Add(_publishedOutlook[i]);
            return rows;
        }
    }
}
