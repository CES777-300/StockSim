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
                LegacyDeltas = row.Require("legacyDeltas").Array.ConvertAll(v => v.AsInt()).ToArray()
            };
            if (dossier.Issuer < 0 || dossier.Issuer >= 3 || dossier.Reports.Length != 3 ||
                dossier.LegacyDeltas.Length != 3 || dossier.Yes.Check == dossier.No.Check ||
                dossier.Yes.Release == dossier.No.Release || dossier.Yes.Delta <= 0 || dossier.No.Delta >= 0)
                throw new InvalidDataException(dossier.Title + " 的公司、报道或核验分支无效");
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

        void SetupChapterCase()
        {
            var inquiry = Chapter.Inquiry;
            var subject = _books[inquiry.Issuer];
            CaseTitle = inquiry.Title;
            CaseCompany = subject.Name;
            CaseQuestion = inquiry.Question;
            var draw = new PcgRandom(MarketBooks.MixSeed(Seed, "dossier/" + Chapter.Id));
            _trueBid = draw.Range(0, 2) == 1;
            var finding = _trueBid ? inquiry.Yes : inquiry.No;
            void Issue(int day, int minute, string text, int delta)
            {
                _news.Events.Events.Add(new NewsEvent
                {
                    TradingDayIndex = _firstDay + day, MinuteOfDay = minute, Ticker = subject.Ticker,
                    Headline = text, FairDeltaBps = delta, Metric = "市场情绪", Major = day == 4,
                    ArchetypeId = "case:" + day
                });
            }

            // The first three clippings are evidence, not a direction indicator.
            // Only the independent release gives the market a signed surprise.
            Issue(0, 605, inquiry.Lead, 0);
            Issue(1, 635, inquiry.Rule, 0);
            Issue(2, 795, finding.Check, 0);
            Issue(4, 630, finding.Release, finding.Delta);
        }

        public string CaseGuide => ActiveInquiry?.Guide ?? "对照消息来源、当事方的回应和第三日的独立材料。";
        public string CaseLetter
        {
            get
            {
                if (ActiveInquiry == null || !Chapter.Theme || Clues.Count < 4 || !Verdict.HasValue || RunDay < 6) return "";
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
                    (CaseLetter.Length == 0 ? "" : "\n第六日来信    " + CaseLetter);
            }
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
