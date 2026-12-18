using System;
using System.IO;

namespace StockSim.Core
{
    // One dossier per scenario. Keep private alternatives away from the public
    // outlook, which can only render clippings already published on the tape.
    public sealed class ChapterCase
    {
        internal sealed class Report
        {
            internal string Question, Metric, FollowUp;
            internal int Day, Minute, FollowDay, FollowMinute, FollowDelta;

            internal static Report Read(JsonValue row)
            {
                return new Report
                {
                    Question = Text(row, "question"), Metric = Text(row, "metric"),
                    Day = Number(row, "day"), Minute = Number(row, "minute"),
                    FollowDay = Number(row, "followDay"), FollowMinute = Number(row, "followMinute"),
                    FollowDelta = Number(row, "followDelta"), FollowUp = Text(row, "followUp")
                };
            }
        }

        internal sealed class Finding
        {
            internal string Check, Release, Consequence;
            internal int Delta;

            internal static Finding Read(JsonValue row)
            {
                return new Finding
                {
                    Check = Text(row, "check"), Release = Text(row, "release"),
                    Consequence = Text(row, "consequence"), Delta = Number(row, "delta")
                };
            }
        }

        internal string Title, Question, Lead, Rule, Guide, Credit, Correction;
        internal int Issuer;
        internal Finding Yes, No;
        internal Report[] Reports;
        internal int[] LegacyDeltas;
        // 考试大纲不再全统一：截稿（公告）日和三份材料的投递日都可按章配置。
        internal int VerdictDay = 5;
        internal int[] ClueDays = { 1, 2, 3 };

        static int Number(JsonValue row, string key) => row.Require(key).AsInt();
        static string Text(JsonValue row, string key)
        {
            string value = row.Require(key).AsString();
            if (string.IsNullOrWhiteSpace(value)) throw new InvalidDataException("调查材料缺少 " + key);
            return value;
        }

        internal static ChapterCase Read(JsonValue row)
        {
            var dossier = new ChapterCase
            {
                Title = Text(row, "title"), Question = Text(row, "question"),
                Issuer = Number(row, "issuer") - 1, Guide = Text(row, "guide"),
                Lead = Text(row, "lead"), Rule = Text(row, "rule"),
                Credit = row.Has("credit") ? Text(row, "credit") : "",
                Correction = row.Has("correction") ? Text(row, "correction") : "",
                Yes = Finding.Read(row.Require("yes")), No = Finding.Read(row.Require("no")),
                Reports = row.Require("reports").Array.ConvertAll(Report.Read).ToArray(),
                LegacyDeltas = row.Require("legacyDeltas").Array.ConvertAll(v => v.AsInt()).ToArray(),
                VerdictDay = row.Has("verdictDay") ? Number(row, "verdictDay") : 5,
                ClueDays = row.Has("clueDays")
                    ? row.Require("clueDays").Array.ConvertAll(v => v.AsInt()).ToArray()
                    : new[] { 1, 2, 3 }
            };
            if (dossier.Issuer < 0 || dossier.Issuer >= 3 || dossier.Reports.Length != 3 ||
                dossier.LegacyDeltas.Length != 3 || dossier.Yes.Check == dossier.No.Check ||
                dossier.Yes.Release == dossier.No.Release || dossier.Yes.Delta <= 0 || dossier.No.Delta >= 0)
                throw new InvalidDataException(dossier.Title + " 的公司、报道或核验分支无效");
            if (dossier.ClueDays.Length != 3 || dossier.ClueDays[0] < 1 ||
                dossier.ClueDays[1] <= dossier.ClueDays[0] || dossier.ClueDays[2] <= dossier.ClueDays[1] ||
                dossier.ClueDays[2] >= dossier.VerdictDay || dossier.VerdictDay < 3)
                throw new InvalidDataException(dossier.Title + " 的调查材料排期无效：材料须递增且早于截稿日");
            return dossier;
        }

        static bool InSession(int minute) => minute >= 570 && minute < 690 || minute >= 780 && minute < 900;

        internal static void Schedule(SimConfig config, Scenario chapter, int index)
        {
            Report report = chapter.Inquiry.Reports[index];
            if (report.Day < 1 || report.FollowDay <= report.Day || report.FollowDay > chapter.Days ||
                !InSession(report.Minute) || !InSession(report.FollowMinute) ||
                index > 0 && report.Day <= chapter.Inquiry.Reports[index - 1].Day)
                throw new InvalidDataException(chapter.Title + " 的报道时间不在有效交易时段内");

            void Add(int day, int minute, int delta, string headline, string metric, bool main)
            {
                var indicator = EarningsCalendar.IndicatorFor(metric);
                bool expense = indicator == OperatingIndicator.Expense || indicator == OperatingIndicator.Cost;
                config.Events.Add(new NewsEvent
                {
                    TradingDayIndex = config.WarmupDays + day - 1, MinuteOfDay = minute,
                    Ticker = "SC0" + (index + 1), Headline = headline, Major = main,
                    Metric = metric, MetricSign = expense ? -Math.Sign(delta) : 0,
                    FairDeltaBps = delta, DurationDays = main ? report.FollowDay - day : 2,
                    ArchetypeId = (main ? "story:" : "chapter:") + chapter.Id + "-" + index
                });
            }

            Add(report.Day, report.Minute, chapter.Changes[index], chapter.Events[index], report.Metric, true);
            Add(report.FollowDay, report.FollowMinute, report.FollowDelta, report.FollowUp, report.Metric, false);
        }
    }

    public enum EvidenceStance { Unchecked, Supports, Disputes }

    public sealed partial class GameSimulation
    {
        ChapterCase ActiveInquiry => CampaignV3 ? Chapter?.Inquiry : null;

        // 最终公告的实际发布分钟（含种子抖动）。截稿提醒必须锚定它，
        // 不能再用写死的 630：公告提前发布时，固定提醒会比收卷还晚。
        int _caseReleaseMinute = 630;
        int _caseVerdictDay = 5;
        // 三份材料的计划投递日（RunDay，1 起）与计划分钟，供手记页预告排期。
        readonly int[] _caseClueDays = { 1, 2, 3 };
        readonly int[] _caseClueMinutes = { 605, 635, 795 };

        /// <summary>截稿时间 = 公告发布时刻。公告一见报，提交通道即关闭。</summary>
        public int CaseDeadlineMinute => _caseReleaseMinute;
        public string CaseDeadlineText => (_caseReleaseMinute / 60) + ":" + (_caseReleaseMinute % 60).ToString("00");
        /// <summary>截稿（公告）所在的章节交易日。</summary>
        public int CaseVerdictDay => _caseVerdictDay;
        /// <summary>第 index 份材料（0..2）计划投递的章节交易日。</summary>
        public int CaseClueDay(int index) => _caseClueDays[Math.Max(0, Math.Min(2, index))];
        public string CasePlanText(int index)
            => "第 " + _caseClueDays[index] + " 日   " +
               (_caseClueMinutes[index] / 60).ToString("00") + ":" + (_caseClueMinutes[index] % 60).ToString("00");

        void SetupChapterCase()
        {
            var inquiry = Chapter.Inquiry;
            if (inquiry.VerdictDay > Chapter.Days)
                throw new InvalidDataException(Chapter.Title + " 的截稿日超出章节长度");
            var subject = _books[inquiry.Issuer];
            CaseTitle = inquiry.Title;
            CaseCompany = subject.Name;
            CaseQuestion = inquiry.Question;
            var draw = new PcgRandom(MarketBooks.MixSeed(Seed, "dossier/" + Chapter.Id));
            _trueBid = draw.Range(0, 2) == 1;
            var finding = _trueBid ? inquiry.Yes : inquiry.No;
            _caseVerdictDay = inquiry.VerdictDay;
            int releaseDay = inquiry.VerdictDay - 1; // Issue 的 day 为 0 起偏移
            void Issue(int day, int minute, string text, int delta)
            {
                if (day == releaseDay)
                    _caseReleaseMinute = minute;
                _news.Events.Events.Add(new NewsEvent
                {
                    TradingDayIndex = _firstDay + day, MinuteOfDay = minute, Ticker = subject.Ticker,
                    Headline = text, FairDeltaBps = delta, Metric = "市场情绪", Major = day == releaseDay,
                    ArchetypeId = "case:" + day
                });
            }

            // The first three clippings are evidence, not a direction indicator.
            // Only the independent release gives the market a signed surprise.
            // 投递时间按种子在 ±15 分钟内抖动：玩家背不下时间表，且始终落在交易时段里。
            // 材料排期与截稿日都由章节数据驱动，十份考卷不再共用同一张大纲。
            var clock = new PcgRandom(MarketBooks.MixSeed(Seed, "dossier-times/" + Chapter.Id));
            int Jitter() => clock.Range(-15, 16);
            int[] minutes = { 605, 635, 795 };
            string[] clippings = { inquiry.Lead, inquiry.Rule, finding.Check };
            for (int i = 0; i < 3; i++)
            {
                _caseClueDays[i] = inquiry.ClueDays[i];
                _caseClueMinutes[i] = minutes[i] + Jitter();
                Issue(inquiry.ClueDays[i] - 1, _caseClueMinutes[i], clippings[i], 0);
            }
            Issue(releaseDay, 630 + Jitter(), finding.Release, finding.Delta);
        }

        public string CaseGuide => ActiveInquiry?.Guide ?? "对照消息来源、当事方的回应和第三日的独立材料。";
        public string CaseLetter
        {
            get
            {
                if (ActiveInquiry == null || !Chapter.Theme || Clues.Count < 4 || !Verdict.HasValue || RunDay < _caseVerdictDay + 1) return "";
                return Solved ? ActiveInquiry.Credit : ActiveInquiry.Correction;
            }
        }

        public string CaseReview
        {
            get
            {
                if (Clues.Count < 4) return "";
                string status = CaseWaived ? "你已放弃提交。" : !Verdict.HasValue ? "截稿前未提交判断。"
                    : Solved ? "你的判断得到核验。" : "你的判断与公告不符。";
                var inquiry = ActiveInquiry;
                return status + (inquiry == null ? Clues[3].Headline
                    : (_trueBid ? inquiry.Yes : inquiry.No).Consequence) +
                    (CaseLetter.Length == 0 ? "" : "\n第 " + (_caseVerdictDay + 1) + " 日来信    " + CaseLetter) +
                    (CaseReward.Units > 0 ? "\n案件奖励    调研费返还加线人奖金共 " + CaseReward.ToYuanString() + " 元已入账。" : "");
            }
        }

        /// <summary>案件答对的实际奖励：全额调研费返还 + 固定线人奖金。结算时一次性入账。</summary>
        public Money CaseReward { get; private set; }

        // 答对才有钱：全额退还本章调研费，另发一笔线人奖金。答错、放弃或没提交都一分没有。
        internal void ApplyCaseRewardIfDue()
        {
            if (_caseRewardPaid || !CampaignV3 || Chapter?.Inquiry == null || !Solved)
                return;
            _caseRewardPaid = true;
            CaseReward = Money.FromUnits(_researchPaidUnits) + Money.FromYuan(3000);
            Inject(CaseReward);
        }

        // Evidence tags are dated personal annotations. The existing note
        // serializer round-trips them without replaying or altering the market.
        static string EvidenceKey(int index) => "evidence/" + index;
        public EvidenceStance EvidenceAt(int index)
        {
            if (index < 0 || index >= 3 || index >= Clues.Count) return EvidenceStance.Unchecked;
            string tag = OutlookMark(EvidenceKey(index)).Text;
            return tag == "support" ? EvidenceStance.Supports :
                tag == "dispute" ? EvidenceStance.Disputes : EvidenceStance.Unchecked;
        }

        public bool MarkEvidence(int index, EvidenceStance stance)
        {
            if (index < 0 || index >= 3 || index >= Clues.Count || !CaseOpen ||
                !Enum.IsDefined(typeof(EvidenceStance), stance)) return false;
            string key = EvidenceKey(index);
            if (stance == EvidenceStance.Unchecked)
                _outlookNotes.Remove(key);
            else
                _outlookNotes[key] = new OutlookNote(false,
                    stance == EvidenceStance.Supports ? "support" : "dispute", _date + "  " + Clock.TimeText);
            return true;
        }
    }
}
