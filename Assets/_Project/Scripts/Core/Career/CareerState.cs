using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    /// <summary>
    /// 职业模式里的失败循环。不接入行情模拟：净值由调用方传入，刑期由调用方给定。
    /// 教训只记提示，现金用 Money。
    /// </summary>
    public sealed class CareerState
    {
        public const int MinSentenceDays = 240;
        public const int MaxSentenceDays = 720;
        public const string EasternExchangeId = "dongfang";
        public const string EasternExchangeName = "东方交易所";

        public CreditGrade Credit;
        public Money Cash;
        public bool Bankrupt;
        public bool Imprisoned;
        public int RemainingSentenceDays;
        public string CurrentLessonId;
        public readonly bool Hardcore;
        public bool GameOver;
        public readonly List<Lesson> RecordedLessons = new List<Lesson>();
        public readonly List<string> BannedExchangeIds = new List<string>();

        CareerState(Money cash, bool hardcore)
        {
            Cash = cash;
            Hardcore = hardcore;
            Credit = CreditGrade.A;
            CurrentLessonId = "";
        }

        public static CareerState Start(Money cash, bool hardcore)
        {
            return new CareerState(cash, hardcore);
        }

        public Lesson CurrentLesson
        {
            get
            {
                if (string.IsNullOrEmpty(CurrentLessonId))
                    return null;
                for (int i = 0; i < RecordedLessons.Count; i++)
                {
                    if (RecordedLessons[i].Id == CurrentLessonId)
                        return RecordedLessons[i];
                }
                return null;
            }
        }

        public bool EasternExchangeBanned
        {
            get { return IsExchangeBanned(EasternExchangeId); }
        }

        /// <summary>
        /// 净值小于等于 0 时破产：信用降一档，并记下止损教训。已在破产中则不重复降级。
        /// 净值回到正数且尚未结局时，只清除破产标记，信用和教训保留。
        /// 硬核模式下这次失败即结局，之后状态不再变化。
        /// </summary>
        public bool ApplyNetWorth(Money netWorth)
        {
            if (GameOver)
                return false;

            if (netWorth > Money.Zero)
            {
                Bankrupt = false;
                return false;
            }

            if (Bankrupt)
                return false;

            Credit = DropCredit(Credit);
            Bankrupt = true;
            Remember(LessonBook.EarlierStopLoss);
            if (Hardcore)
                GameOver = true;
            return true;
        }

        /// <summary>
        /// 入狱：信用落到 D，现金清零，禁入东方交易所。刑期必须在 240 到 720 个交易日之间。
        /// </summary>
        public void Imprison(int sentenceDays)
        {
            if (sentenceDays < MinSentenceDays || sentenceDays > MaxSentenceDays)
            {
                throw new ArgumentOutOfRangeException(
                    "sentenceDays",
                    sentenceDays,
                    "刑期必须在 " + MinSentenceDays + " 到 " + MaxSentenceDays + " 个交易日之间。");
            }

            if (GameOver)
                throw new InvalidOperationException("已经结局，不能再入狱。");
            if (Imprisoned)
                throw new InvalidOperationException("正在服刑。");

            Credit = CreditGrade.D;
            Cash = Money.Zero;
            Imprisoned = true;
            RemainingSentenceDays = sentenceDays;
            BanEastern();
            Remember(LessonBook.LeaveBeforeBan);
            if (Hardcore)
                GameOver = true;
        }

        /// <summary>
        /// 服刑一个交易日。刑满后 Imprisoned 为 false，现金保持 0。
        /// 硬核结局或并未在押时返回 false，状态不变。
        /// </summary>
        public bool ServeDay()
        {
            if (GameOver || !Imprisoned)
                return false;

            if (RemainingSentenceDays > 0)
                RemainingSentenceDays--;

            if (RemainingSentenceDays <= 0)
            {
                RemainingSentenceDays = 0;
                Imprisoned = false;
            }

            return true;
        }

        public bool IsExchangeBanned(string exchangeId)
        {
            if (!IsEastern(exchangeId))
                return false;

            for (int i = 0; i < BannedExchangeIds.Count; i++)
            {
                if (IsEastern(BannedExchangeIds[i]))
                    return true;
            }

            return false;
        }

        static CreditGrade DropCredit(CreditGrade grade)
        {
            switch (grade)
            {
                case CreditGrade.A:
                    return CreditGrade.B;
                case CreditGrade.B:
                    return CreditGrade.C;
                case CreditGrade.C:
                    return CreditGrade.D;
                default:
                    return CreditGrade.D;
            }
        }

        void Remember(Lesson lesson)
        {
            CurrentLessonId = lesson.Id;
            for (int i = 0; i < RecordedLessons.Count; i++)
            {
                if (RecordedLessons[i].Id == lesson.Id)
                    return;
            }
            RecordedLessons.Add(lesson);
        }

        void BanEastern()
        {
            if (EasternExchangeBanned)
                return;
            BannedExchangeIds.Add(EasternExchangeId);
        }

        static bool IsEastern(string exchangeId)
        {
            return exchangeId == EasternExchangeId || exchangeId == EasternExchangeName;
        }
    }
}
