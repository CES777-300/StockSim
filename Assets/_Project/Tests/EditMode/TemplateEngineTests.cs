using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using StockSim.Core;
using UnityEngine;

namespace StockSim.Tests
{
    public class TemplateEngineTests
    {
        static readonly string[] MainSectors = { "银行", "交通运输", "食品饮料", "房地产", "机械设备", "新能源", "半导体", "医药生物", "公链", "原油" };
        static readonly string[] EarningsWords = { "财报", "净利润", "营业收入", "每股收益", "季报", "年报", "毛利率" };
        static readonly string[] BannedNames =
        {
            "贵州茅台", "腾讯", "阿里巴巴", "比亚迪", "宁德时代", "工商银行", "中国平安",
            "特斯拉", "英伟达", "苹果公司", "微软", "谷歌", "华为", "币安", "Binance", "Coinbase",
            "马云", "马化腾", "任正非", "雷军", "巴菲特", "马斯克", "刘强东", "王健林"
        };

        [Test]
        public void Coverage_FortyArchetypes_EightObjects_ThreeIntensities_AtLeast5000()
        {
            long count = CoverageReport.Count(40, 8, 3);
            long expected = 40L * 8L * 3L * CoverageReport.DirectionCount * CoverageReport.MinTemplatesPerArchetype;
            Assert.AreEqual(expected, count);
            Assert.IsTrue(count >= 5000L);
            Assert.AreEqual(0L, CoverageReport.Count(0, 8, 3));
            Assert.AreEqual(count * 2L, CoverageReport.Count(80, 8, 3));
            Assert.IsTrue(CoverageReport.Count(40, 8, 3) > CoverageReport.Count(40, 8, 2));
            Assert.IsTrue(CoverageReport.Count(40, 8, 3) > CoverageReport.Count(40, 7, 3));

            long wide = CoverageReport.Count(300, 50, 10);
            long wideExpected = 300L * 50L * 10L * CoverageReport.DirectionCount * CoverageReport.MinTemplatesPerArchetype;
            Assert.AreEqual(wideExpected, wide);
            Assert.IsTrue(wide >= 1000000L);
        }

        [Test]
        public void Allows_RejectsResumeBeforeHalt()
        {
            Assert.IsFalse(TemplateEngine.Allows("", NewsArchetype.ResumePhase));
            Assert.IsFalse(TemplateEngine.Allows(null, NewsArchetype.ResumePhase));
            Assert.IsFalse(TemplateEngine.Allows(NewsArchetype.ResumePhase, NewsArchetype.ResumePhase));
            Assert.IsTrue(TemplateEngine.Allows(NewsArchetype.HaltPhase, NewsArchetype.ResumePhase));
            Assert.IsTrue(TemplateEngine.Allows("", NewsArchetype.HaltPhase));
            Assert.IsFalse(TemplateEngine.Allows(NewsArchetype.HaltPhase, NewsArchetype.HaltPhase));
            Assert.IsTrue(TemplateEngine.Allows(NewsArchetype.ResumePhase, NewsArchetype.HaltPhase));
            Assert.IsTrue(TemplateEngine.Allows(NewsArchetype.HaltPhase, ""));
        }

        [Test]
        public void TryAdvance_RejectsResumeBeforeHalt_AndKeepsCompaniesApart()
        {
            TemplateEngine engine = Sample();
            Assert.IsFalse(engine.TryAdvance("plant", "resume"));
            Assert.AreEqual("", engine.PhaseOf("plant"));
            Assert.IsTrue(engine.TryAdvance("plant", "halt"));
            Assert.AreEqual(NewsArchetype.HaltPhase, engine.PhaseOf("plant"));
            Assert.IsFalse(engine.TryAdvance("plant", "halt"));
            Assert.AreEqual(NewsArchetype.HaltPhase, engine.PhaseOf("plant"));
            Assert.IsTrue(engine.TryAdvance("plant", "note"));
            Assert.AreEqual(NewsArchetype.HaltPhase, engine.PhaseOf("plant"));
            Assert.IsFalse(engine.TryAdvance("other", "resume"));
            Assert.IsTrue(engine.TryAdvance("plant", "resume"));
            Assert.AreEqual(NewsArchetype.ResumePhase, engine.PhaseOf("plant"));
            Assert.IsFalse(engine.TryAdvance("plant", "resume"));
            Assert.IsTrue(engine.TryAdvance("plant", "halt"));
            Assert.IsFalse(engine.TryAdvance("plant", "missing"));
            Assert.IsFalse(engine.TryAdvance("", "halt"));
        }

        [Test]
        public void Render_SameSeed_SameText_WithoutApplyingState()
        {
            TemplateEngine engine = Sample();
            string first = engine.Render(42UL, "resume", "plant");
            string second = engine.Render(42UL, "resume", "plant");
            Assert.AreEqual(first, second);
            Assert.AreEqual("", engine.PhaseOf("plant"));
            Assert.IsFalse(engine.TryAdvance("plant", "resume"));

            TemplateEngine again = Sample();
            Assert.AreEqual(first, again.Render(42UL, "resume", "plant"));
            Assert.IsTrue(first.Contains("铸澜重工"));
            Assert.IsTrue(first.Contains("霍承川") || first.Contains("韩铸"));
            Assert.IsFalse(first.Contains("{"));
            Assert.IsTrue(Differs(engine, "halt", "plant", 7UL));
        }

        [Test]
        public void BrokenTemplate_Throws()
        {
            Assert.Throws<FormatException>(() => new TemplateEngine(JsonValue.Parse(MissingSlot), JsonValue.Parse(SampleEntities)));
            Assert.Throws<FormatException>(() => new TemplateEngine(JsonValue.Parse(BrokenFollowUp), JsonValue.Parse(SampleEntities)));
        }

        [Test]
        public void Catalog_CoversSectorsThemesAndFictionalNames()
        {
            TemplateEngine engine = LoadCatalog();
            Assert.GreaterOrEqual(engine.Archetypes.Count, 40);
            Assert.GreaterOrEqual(engine.Entities.Count, 8);

            var sectors = new HashSet<string>();
            int crypto = 0;
            int commodity = 0;
            int minIntensity = int.MaxValue;
            int minTemplates = int.MaxValue;
            bool up = false;
            bool down = false;
            var ids = new HashSet<string>();
            for (int i = 0; i < engine.Archetypes.Count; i++)
            {
                NewsArchetype archetype = engine.Archetypes[i];
                Assert.IsFalse(string.IsNullOrEmpty(archetype.Id));
                Assert.IsTrue(ids.Add(archetype.Id), archetype.Id);
                Assert.GreaterOrEqual(archetype.Sectors.Length, 1);
                Assert.IsFalse(string.IsNullOrEmpty(archetype.Metric));
                Assert.GreaterOrEqual(archetype.Intensities.Length, 3);
                Assert.GreaterOrEqual(archetype.Templates.Length, 4);
                Assert.Greater(archetype.DurationDays, 0);
                Assert.IsTrue(archetype.Sign == 1 || archetype.Sign == -1);
                Assert.IsNotNull(archetype.FollowUps);
                minIntensity = Math.Min(minIntensity, archetype.Intensities.Length);
                minTemplates = Math.Min(minTemplates, archetype.Templates.Length);
                if (archetype.Sign > 0)
                    up = true;
                else
                    down = true;

                for (int s = 0; s < archetype.Sectors.Length; s++)
                    sectors.Add(archetype.Sectors[s]);
                if (HasSector(archetype, "公链"))
                    crypto++;
                if (HasSector(archetype, "原油"))
                    commodity++;

                for (int t = 0; t < archetype.Templates.Length; t++)
                {
                    string template = archetype.Templates[t];
                    StringAssert.Contains("{company}", template, archetype.Id);
                    StringAssert.Contains("{product}", template, archetype.Id);
                    StringAssert.Contains("{city}", template, archetype.Id);
                    StringAssert.Contains("{figure}", template, archetype.Id);
                }
            }

            for (int i = 0; i < engine.Archetypes.Count; i++)
            {
                NewsArchetype archetype = engine.Archetypes[i];
                for (int f = 0; f < archetype.FollowUps.Length; f++)
                    Assert.IsTrue(ids.Contains(archetype.FollowUps[f]), archetype.Id + " -> " + archetype.FollowUps[f]);
            }

            for (int i = 0; i < MainSectors.Length; i++)
                Assert.IsTrue(sectors.Contains(MainSectors[i]), MainSectors[i]);
            Assert.GreaterOrEqual(crypto, 4);
            Assert.GreaterOrEqual(commodity, 4);
            Assert.IsTrue(up);
            Assert.IsTrue(down);
            Assert.GreaterOrEqual(minTemplates, CoverageReport.MinTemplatesPerArchetype);
            SimConfig config = SimConfig.Load(Path.Combine(Application.dataPath, "_Project", "Data"));
            for (int i = 0; i < config.Listings.Count; i++)
                Assert.GreaterOrEqual(engine.DistinctFor(config.Listings[i].Sector), 5000L, config.Listings[i].Ticker + " 的独立新闻不足 5000 条");
            AssertTheme(engine, "公链", "链上", "资金费率");
            AssertTheme(engine, "原油", "库存", "天气");
            AssertNoEarnings(engine, "公链");
            AssertNoEarnings(engine, "原油");
            AssertFictional(engine);
        }

        [Test]
        public void Catalog_Render_IsDeterministic_AndFillsSlots()
        {
            TemplateEngine engine = LoadCatalog();
            TemplateEngine again = LoadCatalog();
            Assert.Greater(engine.Archetypes.Count, 0);
            for (int i = 0; i < engine.Archetypes.Count; i++)
            {
                NewsArchetype archetype = engine.Archetypes[i];
                NewsEntity entity = EntityFor(engine, archetype.Sectors[0]);
                string text = engine.Render(11UL, archetype.Id, entity.Id);
                Assert.AreEqual(text, again.Render(11UL, archetype.Id, entity.Id));
                StringAssert.Contains(entity.Company, text);
                StringAssert.Contains(archetype.Metric, text);
                Assert.IsTrue(ContainsAny(text, entity.Products), archetype.Id);
                Assert.IsTrue(ContainsAny(text, entity.Cities), archetype.Id);
                Assert.IsTrue(ContainsAny(text, entity.Figures), archetype.Id);
                Assert.IsFalse(text.Contains("{"), archetype.Id);
                Assert.IsTrue(text.Contains("轻度") || text.Contains("中度") || text.Contains("重度"), archetype.Id);
            }

            NewsArchetype first = engine.Archetypes[0];
            NewsEntity home = EntityFor(engine, first.Sectors[0]);
            Assert.IsTrue(Differs(engine, first.Id, home.Id, 3UL));
        }

        [Test]
        public void Catalog_ResumeBeforeHalt_ReturnsFalse()
        {
            TemplateEngine engine = LoadCatalog();
            NewsArchetype halt = FindArchetype(engine, "mill-halt");
            NewsArchetype resume = FindArchetype(engine, "mill-resume");
            Assert.AreEqual(NewsArchetype.HaltPhase, halt.Phase);
            Assert.AreEqual(NewsArchetype.ResumePhase, resume.Phase);
            Assert.IsTrue(Has(halt.FollowUps, "mill-resume"));

            Assert.IsFalse(engine.TryAdvance("zhulan-industry", "mill-resume"));
            Assert.AreEqual("", engine.PhaseOf("zhulan-industry"));
            Assert.IsTrue(engine.TryAdvance("zhulan-industry", "mill-halt"));
            Assert.IsFalse(engine.TryAdvance("sector:银行", "mill-resume"));
            Assert.IsTrue(engine.TryAdvance("zhulan-industry", "mill-resume"));
            Assert.IsFalse(engine.TryAdvance("zhulan-industry", "mill-resume"));

            string rendered = engine.Render(5UL, "mill-resume", "sector:银行");
            Assert.AreEqual("", engine.PhaseOf("sector:银行"));
            Assert.IsFalse(string.IsNullOrEmpty(rendered));
        }

        [Test]
        public void CoreEventSources_DoNotReferenceUnityOrSystemRandom()
        {
            string directory = Path.Combine(Application.dataPath, "_Project", "Scripts", "Core", "Events");
            string[] files = Directory.GetFiles(directory, "*.cs");
            Assert.Greater(files.Length, 0);
            for (int i = 0; i < files.Length; i++)
            {
                string text = File.ReadAllText(files[i]);
                StringAssert.DoesNotContain("UnityEngine", text, files[i]);
                StringAssert.DoesNotContain("System.Random", text, files[i]);
            }
        }

        static void AssertTheme(TemplateEngine engine, string sector, string first, string second)
        {
            string blob = JoinTemplates(engine, sector);
            StringAssert.Contains(first, blob);
            StringAssert.Contains(second, blob);
            for (int i = 0; i < engine.Archetypes.Count; i++)
            {
                NewsArchetype archetype = engine.Archetypes[i];
                if (!HasSector(archetype, sector))
                    continue;
                string text = Join(archetype.Templates);
                Assert.IsTrue(text.Contains(first) || text.Contains(second), archetype.Id);
            }
        }

        static void AssertNoEarnings(TemplateEngine engine, string sector)
        {
            string blob = JoinTemplates(engine, sector);
            for (int i = 0; i < EarningsWords.Length; i++)
                StringAssert.DoesNotContain(EarningsWords[i], blob, sector);
        }

        static void AssertFictional(TemplateEngine engine)
        {
            var builder = new System.Text.StringBuilder();
            for (int i = 0; i < engine.Entities.Count; i++)
            {
                NewsEntity entity = engine.Entities[i];
                Assert.Greater(entity.Products.Length, 0);
                Assert.Greater(entity.Cities.Length, 0);
                Assert.Greater(entity.Figures.Length, 0);
                // 用分隔符隔开，免得「支付币」+「安全审计员」被拼成「币安」。
                builder.Append(entity.Company).Append("|");
                builder.Append(entity.Sector).Append("|");
                builder.Append(string.Join("|", entity.Products)).Append("|");
                builder.Append(string.Join("|", entity.Cities)).Append("|");
                builder.Append(string.Join("|", entity.Figures)).Append("|");
            }
            for (int i = 0; i < engine.Archetypes.Count; i++)
                builder.Append(string.Join("|", engine.Archetypes[i].Templates)).Append("|");
            string blob = builder.ToString();
            for (int i = 0; i < BannedNames.Length; i++)
                StringAssert.DoesNotContain(BannedNames[i], blob);
        }

        static string JoinTemplates(TemplateEngine engine, string sector)
        {
            var builder = new System.Text.StringBuilder();
            for (int i = 0; i < engine.Archetypes.Count; i++)
            {
                if (!HasSector(engine.Archetypes[i], sector))
                    continue;
                builder.Append(Join(engine.Archetypes[i].Templates));
            }
            return builder.ToString();
        }

        static string Join(string[] values)
        {
            var builder = new System.Text.StringBuilder();
            for (int i = 0; i < values.Length; i++)
                builder.Append(values[i]);
            return builder.ToString();
        }

        static bool HasSector(NewsArchetype archetype, string sector)
        {
            for (int i = 0; i < archetype.Sectors.Length; i++)
            {
                if (archetype.Sectors[i] == sector)
                    return true;
            }
            return false;
        }

        static bool Has(string[] values, string expected)
        {
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i] == expected)
                    return true;
            }
            return false;
        }

        static bool ContainsAny(string text, string[] values)
        {
            for (int i = 0; i < values.Length; i++)
            {
                if (text.Contains(values[i]))
                    return true;
            }
            return false;
        }

        static bool Differs(TemplateEngine engine, string archetypeId, string companyId, ulong seed)
        {
            string origin = engine.Render(seed, archetypeId, companyId);
            for (ulong i = seed + 1UL; i < seed + 48UL; i++)
            {
                if (engine.Render(i, archetypeId, companyId) != origin)
                    return true;
            }
            return false;
        }

        static NewsArchetype FindArchetype(TemplateEngine engine, string id)
        {
            for (int i = 0; i < engine.Archetypes.Count; i++)
            {
                if (engine.Archetypes[i].Id == id)
                    return engine.Archetypes[i];
            }
            Assert.Fail("缺少原型 " + id);
            return null;
        }

        static NewsEntity EntityFor(TemplateEngine engine, string sector)
        {
            for (int i = 0; i < engine.Entities.Count; i++)
            {
                if (engine.Entities[i].Sector == sector)
                    return engine.Entities[i];
            }
            Assert.Fail("缺少板块实体 " + sector);
            return null;
        }

        static TemplateEngine Sample()
        {
            return new TemplateEngine(JsonValue.Parse(SampleArchetypes), JsonValue.Parse(SampleEntities));
        }

        static TemplateEngine LoadCatalog()
        {
            string directory = Path.Combine(Application.dataPath, "_Project", "Data", "news");
            return TemplateEngine.Load(
                Path.Combine(directory, "archetypes.json"),
                Path.Combine(directory, "entities.json"));
        }

        const string SampleEntities = @"[
  {
    ""id"": ""plant"",
    ""company"": ""铸澜重工"",
    ""sector"": ""工业"",
    ""products"": [""铸澜阀门"", ""矿用轴承""],
    ""cities"": [""澜口"", ""澜西""],
    ""figures"": [""霍承川"", ""韩铸""]
  }
]";

        const string SampleArchetypes = @"[
  {
    ""id"": ""halt"",
    ""sectors"": [""工业""],
    ""metric"": ""产能"",
    ""intensities"": [100, 250, 500],
    ""sign"": -1,
    ""durationDays"": 12,
    ""followUps"": [""resume""],
    ""phase"": ""停产"",
    ""templates"": [
      ""{city}厂区里，{company}的{product}停产，{figure}封闭了产线。"",
      ""{figure}在{city}宣布，{company}的{product}已经停产。"",
      ""{company}的{product}位于{city}，{figure}确认停产。"",
      ""{company}{figure}通知{city}客户，{product}产线停产。""
    ]
  },
  {
    ""id"": ""resume"",
    ""sectors"": [""工业""],
    ""metric"": ""产能"",
    ""intensities"": [80, 180, 360],
    ""sign"": 1,
    ""durationDays"": 8,
    ""followUps"": [""note""],
    ""phase"": ""复产"",
    ""templates"": [
      ""{city}检修结束，{company}的{product}复产，{figure}恢复排班。"",
      ""{figure}在{city}宣布，{company}的{product}已经复产。"",
      ""{company}的{product}在{city}复产，{figure}在现场值守。"",
      ""{company}{figure}告诉{city}客户，{product}产线复产。""
    ]
  },
  {
    ""id"": ""note"",
    ""sectors"": [""工业""],
    ""metric"": ""新订单"",
    ""intensities"": [20, 60, 140],
    ""sign"": 1,
    ""durationDays"": 10,
    ""followUps"": [""halt""],
    ""templates"": [
      ""{city}客户加单，{company}的{product}订单增加，{figure}改了排产。"",
      ""{figure}在{city}签下合同，{company}的{product}订单变多。"",
      ""{company}的{product}卖到{city}，{figure}确认订单增加。"",
      ""{company}{figure}告知{city}，{product}新订单增加。""
    ]
  }
]";

        const string MissingSlot = @"[
  {
    ""id"": ""halt"",
    ""sectors"": [""工业""],
    ""metric"": ""产能"",
    ""intensities"": [100, 250, 500],
    ""sign"": -1,
    ""durationDays"": 6,
    ""followUps"": [],
    ""phase"": ""停产"",
    ""templates"": [
      ""{city}厂区里，{company}的{product}停产。"",
      ""{figure}在{city}宣布，{company}的{product}已经停产。"",
      ""{company}的{product}位于{city}，{figure}确认停产。"",
      ""{company}{figure}通知{city}客户，{product}产线停产。""
    ]
  }
]";

        const string BrokenFollowUp = @"[
  {
    ""id"": ""halt"",
    ""sectors"": [""工业""],
    ""metric"": ""产能"",
    ""intensities"": [100, 250, 500],
    ""sign"": -1,
    ""durationDays"": 6,
    ""followUps"": [""missing""],
    ""phase"": ""停产"",
    ""templates"": [
      ""{city}厂区里，{company}的{product}停产，{figure}封闭了产线。"",
      ""{figure}在{city}宣布，{company}的{product}已经停产。"",
      ""{company}的{product}位于{city}，{figure}确认停产。"",
      ""{company}{figure}通知{city}客户，{product}产线停产。""
    ]
  }
]";
    }
}
