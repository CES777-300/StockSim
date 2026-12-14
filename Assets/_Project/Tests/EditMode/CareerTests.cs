using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using StockSim.Core;

namespace StockSim.Tests
{
    public class CareerTests
    {
        const string FailureJson =
            "{\n" +
            "  \"stories\": [\n" +
            "    {\n" +
            "      \"id\": \"move_out\",\n" +
            "      \"trigger\": \"bankruptcy\",\n" +
            "      \"title\": \"搬家\",\n" +
            "      \"lines\": [\n" +
            "        {\n" +
            "          \"speaker\": \"房东陈叔\",\n" +
            "          \"text\": \"临江老楼的租约到头了。箱子在楼梯口，雾桥巷的钥匙别再往门缝里塞。\"\n" +
            "        },\n" +
            "        {\n" +
            "          \"speaker\": \"你\",\n" +
            "          \"text\": \"净值归零那天就该停手。下一次，止损提醒会更早出现在眼前。\"\n" +
            "        },\n" +
            "        {\n" +
            "          \"speaker\": \"邻居阿禾\",\n" +
            "          \"text\": \"临江雾桥读书会的人说，亏光不是终点。先把铺盖卷走，信用还在。\"\n" +
            "        }\n" +
            "      ]\n" +
            "    },\n" +
            "    {\n" +
            "      \"id\": \"prison_visit\",\n" +
            "      \"trigger\": \"imprisonment\",\n" +
            "      \"title\": \"探监\",\n" +
            "      \"lines\": [\n" +
            "        {\n" +
            "          \"speaker\": \"狱友老梁\",\n" +
            "          \"text\": \"临江雾桥监区的探视只有这一小时。东方交易所的门，服刑期间别想再进。\"\n" +
            "        },\n" +
            "        {\n" +
            "          \"speaker\": \"你\",\n" +
            "          \"text\": \"账清了，信用落到最低一档。刑期按交易日一天天减，出来时口袋仍是空的。\"\n" +
            "        },\n" +
            "        {\n" +
            "          \"speaker\": \"探视员小周\",\n" +
            "          \"text\": \"我是临江雾桥读书会的志愿者，不代表任何衙门。家里人让我带句话：把日子数完再说话。\"\n" +
            "        }\n" +
            "      ]\n" +
            "    }\n" +
            "  ]\n" +
            "}\n";

        [Test]
        public void Bankruptcy_DropsCreditOneGrade_AndRecordsLesson()
        {
            CareerState career = CareerState.Start(Money.FromYuan(10000), false);
            long cash = career.Cash.Units;
            Assert.AreEqual(typeof(Money), typeof(CareerState).GetField("Cash").FieldType);

            Assert.IsFalse(career.ApplyNetWorth(Money.FromYuan(1)));
            Assert.AreEqual(CreditGrade.A, career.Credit);
            Assert.IsFalse(career.Bankrupt);
            Assert.AreEqual("", career.CurrentLessonId);
            Assert.IsFalse(career.EasternExchangeBanned);

            Assert.IsTrue(career.ApplyNetWorth(Money.Zero));
            Assert.AreEqual(CreditGrade.B, career.Credit);
            Assert.IsTrue(career.Bankrupt);
            Assert.IsFalse(career.GameOver);
            Assert.AreEqual("earlier_stop_loss", career.CurrentLessonId);
            Assert.IsTrue(career.CurrentLesson.Text.Contains("更早看到止损提醒"));
            Assert.AreEqual(1, career.RecordedLessons.Count);
            Assert.AreEqual(cash, career.Cash.Units);
            Assert.IsFalse(career.IsExchangeBanned("dongfang"));

            Assert.IsFalse(career.ApplyNetWorth(Money.FromUnits(-1)));
            Assert.AreEqual(CreditGrade.B, career.Credit);

            Assert.IsFalse(career.ApplyNetWorth(Money.FromYuan(1)));
            Assert.IsFalse(career.Bankrupt);
            Assert.AreEqual(CreditGrade.B, career.Credit);
            Assert.AreEqual("earlier_stop_loss", career.CurrentLessonId);

            Assert.IsTrue(career.ApplyNetWorth(Money.FromUnits(-1)));
            Assert.AreEqual(CreditGrade.C, career.Credit);

            Assert.IsFalse(career.ApplyNetWorth(Money.FromYuan(1)));
            Assert.IsTrue(career.ApplyNetWorth(Money.Zero));
            Assert.AreEqual(CreditGrade.D, career.Credit);

            Assert.IsFalse(career.ApplyNetWorth(Money.FromYuan(1)));
            Assert.IsTrue(career.ApplyNetWorth(Money.FromUnits(-1)));
            Assert.AreEqual(CreditGrade.D, career.Credit);
            Assert.IsTrue(career.Bankrupt);
            Assert.IsFalse(career.GameOver);
            Assert.AreEqual(cash, career.Cash.Units);
        }

        [Test]
        public void Lesson_IsHintOnly_WithoutRuleFields()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            FieldInfo[] fields = typeof(Lesson).GetFields(flags);
            Assert.AreEqual(2, fields.Length);
            for (int i = 0; i < fields.Length; i++)
            {
                Assert.AreEqual(typeof(string), fields[i].FieldType, fields[i].Name);
                string name = fields[i].Name;
                Assert.IsTrue(name == "Id" || name == "Text", name);
                Assert.IsFalse(IsRuleName(name), name);
            }

            Assert.AreEqual(0, typeof(Lesson).GetProperties(flags).Length);

            FieldInfo[] bookFields = typeof(LessonBook).GetFields(
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            Assert.Greater(bookFields.Length, 0);
            for (int i = 0; i < bookFields.Length; i++)
            {
                Type type = bookFields[i].FieldType;
                bool lesson = type == typeof(Lesson) || type == typeof(Lesson[]);
                Assert.IsTrue(lesson, bookFields[i].Name);
                Assert.IsFalse(IsRuleType(type), bookFields[i].Name);
                Assert.IsFalse(IsRuleName(bookFields[i].Name), bookFields[i].Name);
            }

            IReadOnlyList<Lesson> all = LessonBook.All;
            Assert.GreaterOrEqual(all.Count, 1);
            for (int i = 0; i < all.Count; i++)
            {
                Assert.IsFalse(string.IsNullOrEmpty(all[i].Text));
                Assert.IsFalse(all[i].Text.Contains("手续费"), all[i].Id);
                Assert.IsFalse(all[i].Text.Contains("强平"), all[i].Id);
                Assert.IsFalse(all[i].Text.Contains("涨跌停"), all[i].Id);
                Assert.IsFalse(HasDigit(all[i].Text), all[i].Id);
            }
        }

        [Test]
        public void Imprison_ClearsAssets_AndBansEasternExchange()
        {
            CareerState career = CareerState.Start(Money.FromYuan(250000), false);
            long cash = career.Cash.Units;
            Assert.Greater(cash, 0L);

            Assert.Throws<ArgumentOutOfRangeException>(() => career.Imprison(239));
            Assert.Throws<ArgumentOutOfRangeException>(() => career.Imprison(721));
            Assert.IsFalse(career.Imprisoned);
            Assert.AreEqual(cash, career.Cash.Units);
            Assert.AreEqual(CreditGrade.A, career.Credit);
            Assert.IsFalse(career.EasternExchangeBanned);

            career.Imprison(720);
            Assert.AreEqual(CreditGrade.D, career.Credit);
            Assert.AreEqual(0L, career.Cash.Units);
            Assert.IsTrue(career.Imprisoned);
            Assert.AreEqual(720, career.RemainingSentenceDays);
            Assert.IsFalse(career.Bankrupt);
            Assert.IsFalse(career.GameOver);
            Assert.IsTrue(career.EasternExchangeBanned);
            Assert.IsTrue(career.IsExchangeBanned("dongfang"));
            Assert.IsTrue(career.IsExchangeBanned("东方交易所"));
            Assert.IsFalse(career.IsExchangeBanned("xindalu"));
            Assert.AreEqual(1, career.BannedExchangeIds.Count);
            Assert.AreEqual("dongfang", career.BannedExchangeIds[0]);
            Assert.AreEqual("leave_before_ban", career.CurrentLessonId);
            Assert.IsFalse(string.IsNullOrEmpty(career.CurrentLesson.Text));
            Assert.IsFalse(HasDigit(career.CurrentLesson.Text));

            Assert.IsTrue(career.ServeDay());
            Assert.AreEqual(719, career.RemainingSentenceDays);
            Assert.IsTrue(career.Imprisoned);
            Assert.AreEqual(0L, career.Cash.Units);
        }

        [Test]
        public void ServeDay_EndsSentence_CashStaysZero()
        {
            CareerState career = CareerState.Start(Money.FromYuan(80), false);
            career.Imprison(CareerState.MinSentenceDays);
            Assert.AreEqual(240, career.RemainingSentenceDays);
            Assert.AreEqual(0L, career.Cash.Units);

            for (int day = 0; day < 239; day++)
            {
                Assert.IsTrue(career.ServeDay());
                Assert.IsTrue(career.Imprisoned);
            }

            Assert.AreEqual(1, career.RemainingSentenceDays);
            Assert.IsTrue(career.ServeDay());
            Assert.IsFalse(career.Imprisoned);
            Assert.AreEqual(0, career.RemainingSentenceDays);
            Assert.AreEqual(0L, career.Cash.Units);
            Assert.AreEqual(CreditGrade.D, career.Credit);
            Assert.IsTrue(career.EasternExchangeBanned);
            Assert.IsFalse(career.GameOver);

            Assert.IsFalse(career.ServeDay());
            Assert.IsFalse(career.Imprisoned);
            Assert.AreEqual(0L, career.Cash.Units);
        }

        [Test]
        public void Hardcore_OneFailure_IsGameOver_ServeDayCannotRecover()
        {
            CareerState broke = CareerState.Start(Money.FromYuan(8000), true);
            long cash = broke.Cash.Units;
            Assert.IsTrue(broke.ApplyNetWorth(Money.Zero));
            Assert.IsTrue(broke.GameOver);
            Assert.IsTrue(broke.Bankrupt);
            Assert.AreEqual(CreditGrade.B, broke.Credit);
            Assert.IsFalse(broke.Imprisoned);

            Assert.IsFalse(broke.ApplyNetWorth(Money.FromYuan(1)));
            Assert.IsFalse(broke.ServeDay());
            Assert.IsTrue(broke.GameOver);
            Assert.IsTrue(broke.Bankrupt);
            Assert.AreEqual(CreditGrade.B, broke.Credit);
            Assert.AreEqual(cash, broke.Cash.Units);
            Assert.Throws<InvalidOperationException>(() => broke.Imprison(240));

            CareerState jailed = CareerState.Start(Money.FromYuan(8000), true);
            jailed.Imprison(240);
            Assert.IsTrue(jailed.GameOver);
            Assert.IsTrue(jailed.Imprisoned);
            Assert.AreEqual(CreditGrade.D, jailed.Credit);
            Assert.AreEqual(0L, jailed.Cash.Units);
            Assert.AreEqual(240, jailed.RemainingSentenceDays);
            Assert.IsTrue(jailed.EasternExchangeBanned);

            for (int day = 0; day < 240; day++)
                Assert.IsFalse(jailed.ServeDay());

            Assert.IsTrue(jailed.GameOver);
            Assert.IsTrue(jailed.Imprisoned);
            Assert.AreEqual(240, jailed.RemainingSentenceDays);
            Assert.AreEqual(0L, jailed.Cash.Units);
            Assert.AreEqual(CreditGrade.D, jailed.Credit);
            Assert.IsFalse(jailed.ApplyNetWorth(Money.FromYuan(50)));
            Assert.IsTrue(jailed.GameOver);
            Assert.AreEqual(0L, jailed.Cash.Units);
        }

        [Test]
        public void Story_DialogueMatchesTrigger()
        {
            StoryCatalog catalog = StoryCatalog.Load(FailureJson);
            Assert.GreaterOrEqual(catalog.Segments.Count, 2);

            StorySegment move = catalog.FindByTrigger("bankruptcy");
            Assert.IsNotNull(move);
            Assert.AreEqual("move_out", move.Id);
            Assert.AreEqual("搬家", move.Title);
            IReadOnlyList<StoryLine> moveLines = catalog.Dialogue("bankruptcy");
            Assert.GreaterOrEqual(moveLines.Count, 2);
            AssertSpokenChinese(moveLines);

            StorySegment visit = catalog.FindByTrigger("imprisonment");
            Assert.IsNotNull(visit);
            Assert.AreEqual("prison_visit", visit.Id);
            Assert.AreEqual("探监", visit.Title);
            IReadOnlyList<StoryLine> visitLines = catalog.Dialogue("imprisonment");
            Assert.GreaterOrEqual(visitLines.Count, 2);
            AssertSpokenChinese(visitLines);
            Assert.AreNotEqual(moveLines[0].Text, visitLines[0].Text);

            Assert.IsNull(catalog.FindByTrigger("listing"));
            Assert.Throws<KeyNotFoundException>(() => catalog.Dialogue("listing"));

            const string tooShort =
                "{\"stories\":[{\"id\":\"x\",\"trigger\":\"bankruptcy\",\"title\":\"搬家\",\"lines\":[{\"speaker\":\"甲\",\"text\":\"只有一句\"}]}]}";
            Assert.Throws<FormatException>(() => StoryCatalog.Load(tooShort));
        }

        static void AssertSpokenChinese(IReadOnlyList<StoryLine> lines)
        {
            string[] banned =
            {
                "证监会", "公安", "检察院", "法院", "上交所", "深交所",
                "银保监", "央行", "中金所", "港交所"
            };
            for (int i = 0; i < lines.Count; i++)
            {
                Assert.IsFalse(string.IsNullOrEmpty(lines[i].Speaker));
                Assert.IsTrue(ContainsCjk(lines[i].Text), lines[i].Text);
                for (int j = 0; j < banned.Length; j++)
                {
                    Assert.IsFalse(lines[i].Speaker.Contains(banned[j]), lines[i].Speaker);
                    Assert.IsFalse(lines[i].Text.Contains(banned[j]), lines[i].Text);
                }
            }
        }

        static bool ContainsCjk(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= 0x4E00 && c <= 0x9FFF)
                    return true;
            }
            return false;
        }

        static bool HasDigit(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] >= '0' && text[i] <= '9')
                    return true;
            }
            return false;
        }

        static bool IsRuleName(string name)
        {
            string lower = name.ToLowerInvariant();
            string[] forbidden =
            {
                "commission", "fee", "stamp", "slippage", "liquidat", "margin",
                "limit", "bps", "leverage", "haircut", "threshold", "force"
            };
            for (int i = 0; i < forbidden.Length; i++)
            {
                if (lower.Contains(forbidden[i]))
                    return true;
            }
            return false;
        }

        static bool IsRuleType(Type type)
        {
            return type == typeof(int)
                || type == typeof(long)
                || type == typeof(short)
                || type == typeof(byte)
                || type == typeof(float)
                || type == typeof(double)
                || type == typeof(decimal)
                || type == typeof(bool)
                || type == typeof(Money);
        }
    }
}
