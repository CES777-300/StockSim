using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed class TemplateEngine
    {
        static readonly string[] KnownSlots = { "{company}", "{product}", "{city}", "{figure}" };

        public readonly List<NewsArchetype> Archetypes;
        public readonly List<NewsEntity> Entities;

        readonly Dictionary<string, NewsArchetype> _archetypes;
        readonly Dictionary<string, NewsEntity> _entities;
        readonly Dictionary<string, string> _phases;

        public TemplateEngine(JsonValue archetypes, JsonValue entities)
        {
            if (archetypes == null || entities == null)
                throw new FormatException("缺少新闻数据");

            Archetypes = ReadArchetypes(archetypes);
            Entities = ReadEntities(entities);
            _archetypes = new Dictionary<string, NewsArchetype>();
            _entities = new Dictionary<string, NewsEntity>();
            _phases = new Dictionary<string, string>();

            for (int i = 0; i < Archetypes.Count; i++)
            {
                NewsArchetype item = Archetypes[i];
                if (_archetypes.ContainsKey(item.Id))
                    throw new FormatException("重复原型 " + item.Id);
                _archetypes.Add(item.Id, item);
            }

            for (int i = 0; i < Entities.Count; i++)
            {
                NewsEntity item = Entities[i];
                if (_entities.ContainsKey(item.Id))
                    throw new FormatException("重复公司 " + item.Id);
                _entities.Add(item.Id, item);
            }

            for (int i = 0; i < Archetypes.Count; i++)
            {
                string[] follow = Archetypes[i].FollowUps;
                for (int j = 0; j < follow.Length; j++)
                {
                    if (!_archetypes.ContainsKey(follow[j]))
                        throw new FormatException("未知后续原型 " + follow[j]);
                }
            }
        }

        public static TemplateEngine Load(string archetypesPath, string entitiesPath)
        {
            return new TemplateEngine(JsonValue.ReadFile(archetypesPath), JsonValue.ReadFile(entitiesPath));
        }

        public void AppendGenerated(SimConfig config)
        {
            if (config == null || config.Listings.Count == 0)
                return;
            for (int i = 0; i < config.Listings.Count; i++)
            {
                StockListing listing = config.Listings[i];
                NewsEntity entity = BindListing(listing);
                NewsArchetype archetype = PickArchetype(listing.Sector, i);
                if (entity == null || archetype == null)
                    continue;
                ulong seed = config.Seed ^ (ulong)(i + 17) * 0x9E3779B97F4A7C15UL;
                string headline = Render(seed, archetype.Id, entity.Id);
                int band = archetype.Intensities.Length < 2 ? 0 : 1;
                int delta = archetype.Sign * archetype.Intensities[band];
                config.Events.Add(new NewsEvent
                {
                    TradingDayIndex = config.WarmupDays + 1 + i % 12,
                    MinuteOfDay = 600 + i % 40,
                    FairDeltaBps = delta,
                    Headline = headline,
                    Major = false,
                    Ticker = listing.Ticker,
                    Metric = archetype.Metric,
                    DurationDays = archetype.DurationDays
                });
            }
        }

        NewsEntity BindListing(StockListing listing)
        {
            NewsEntity existing;
            if (_entities.TryGetValue(listing.Ticker, out existing))
                return existing;
            NewsEntity sample = null;
            for (int i = 0; i < Entities.Count; i++)
            {
                if (Entities[i].Sector == listing.Sector)
                {
                    sample = Entities[i];
                    break;
                }
            }
            if (sample == null && Entities.Count > 0)
                sample = Entities[0];
            if (sample == null)
                return null;
            var bound = new NewsEntity
            {
                Id = listing.Ticker,
                Company = listing.Name,
                Sector = listing.Sector,
                Products = sample.Products,
                Cities = sample.Cities,
                Figures = sample.Figures
            };
            _entities.Add(bound.Id, bound);
            Entities.Add(bound);
            return bound;
        }

        NewsArchetype PickArchetype(string sector, int index)
        {
            int found = 0;
            NewsArchetype first = null;
            for (int i = 0; i < Archetypes.Count; i++)
            {
                NewsArchetype item = Archetypes[i];
                if (!HasSector(item, sector))
                    continue;
                if (first == null)
                    first = item;
                if (found == index % 32)
                    return item;
                found++;
            }
            return first;
        }

        static bool HasSector(NewsArchetype archetype, string sector)
        {
            if (archetype.Sectors == null)
                return false;
            for (int i = 0; i < archetype.Sectors.Length; i++)
            {
                if (archetype.Sectors[i] == sector)
                    return true;
            }
            return false;
        }

        public string Render(ulong seed, string archetypeId, string companyId)
        {
            if (string.IsNullOrEmpty(archetypeId) || string.IsNullOrEmpty(companyId))
                throw new FormatException("缺少原型或公司");

            NewsArchetype archetype;
            if (!_archetypes.TryGetValue(archetypeId, out archetype))
                throw new FormatException("未知原型 " + archetypeId);
            NewsEntity entity;
            if (!_entities.TryGetValue(companyId, out entity))
                throw new FormatException("未知公司 " + companyId);

            ulong mixed = Mix(Mix(seed, archetypeId), companyId);
            PcgRandom random = new PcgRandom(mixed);
            int templateIndex = random.Range(0, archetype.Templates.Length);
            int intensityIndex = random.Range(0, archetype.Intensities.Length);
            int productIndex = random.Range(0, entity.Products.Length);
            int cityIndex = random.Range(0, entity.Cities.Length);
            int figureIndex = random.Range(0, entity.Figures.Length);

            string body = archetype.Templates[templateIndex]
                .Replace("{company}", entity.Company)
                .Replace("{product}", entity.Products[productIndex])
                .Replace("{city}", entity.Cities[cityIndex])
                .Replace("{figure}", entity.Figures[figureIndex]);
            return body + Describe(archetype, intensityIndex);
        }

        // 复产只能从停产转入。已经停产时不能再次停产。
        public static bool Allows(string currentPhase, string nextPhase)
        {
            string current = currentPhase ?? "";
            string next = nextPhase ?? "";
            if (next == NewsArchetype.ResumePhase)
                return current == NewsArchetype.HaltPhase;
            if (next == NewsArchetype.HaltPhase)
                return current != NewsArchetype.HaltPhase;
            return true;
        }

        public bool TryAdvance(string companyId, string archetypeId)
        {
            if (string.IsNullOrEmpty(companyId) || string.IsNullOrEmpty(archetypeId))
                return false;

            NewsArchetype archetype;
            if (!_archetypes.TryGetValue(archetypeId, out archetype))
                return false;

            string next = archetype.Phase ?? "";
            if (!Allows(PhaseOf(companyId), next))
                return false;
            if (next == NewsArchetype.HaltPhase || next == NewsArchetype.ResumePhase)
                _phases[companyId] = next;
            return true;
        }

        public string PhaseOf(string companyId)
        {
            string phase;
            if (companyId != null && _phases.TryGetValue(companyId, out phase))
                return phase;
            return "";
        }

        static string Describe(NewsArchetype archetype, int intensityIndex)
        {
            string band = "中度";
            if (intensityIndex <= 0)
                band = "轻度";
            else if (intensityIndex >= archetype.Intensities.Length - 1)
                band = "重度";
            string way = archetype.Sign > 0 ? "抬升" : "回落";
            return archetype.Metric + "出现" + band + way + "，大约持续" + archetype.DurationDays + "天。";
        }

        static ulong Mix(ulong seed, string text)
        {
            ulong value = seed + 14695981039346656037UL;
            for (int i = 0; i < text.Length; i++)
                value = (value ^ (ulong)text[i]) * 1099511628211UL;
            return value;
        }

        static List<NewsArchetype> ReadArchetypes(JsonValue root)
        {
            List<JsonValue> items = Items(root, "archetypes");
            var list = new List<NewsArchetype>();
            for (int i = 0; i < items.Count; i++)
                list.Add(ReadArchetype(items[i]));
            return list;
        }

        static NewsArchetype ReadArchetype(JsonValue node)
        {
            if (node == null || node.Kind != JsonKind.Object)
                throw new FormatException("原型必须是对象");

            var item = new NewsArchetype();
            item.Id = RequireText(node, "id");
            item.Sectors = ReadTexts(node.Require("sectors"), 1, "原型至少适用一个板块");
            RequireHanList(item.Sectors, "板块需要中文");
            item.Metric = RequireText(node, "metric");
            RequireHan(item.Metric, "指标需要中文");
            item.Intensities = ReadMagnitudes(node.Require("intensities"));
            item.Sign = node.Require("sign").AsInt();
            if (item.Sign != 1 && item.Sign != -1)
                throw new FormatException("方向必须是 1 或 -1");
            item.DurationDays = node.Require("durationDays").AsInt();
            if (item.DurationDays <= 0)
                throw new FormatException("持续天数必须大于 0");
            item.FollowUps = ReadTexts(node.Require("followUps"), 0, "后续原型格式错误");
            item.Templates = ReadTexts(node.Require("templates"), 4, "每种原型至少 4 个句式");
            for (int i = 0; i < item.Templates.Length; i++)
                CheckTemplate(item.Templates[i], item.Id);

            item.Phase = "";
            if (node.Has("phase"))
                item.Phase = node.Require("phase").AsString() ?? "";
            if (item.Phase.Length > 0
                && item.Phase != NewsArchetype.HaltPhase
                && item.Phase != NewsArchetype.ResumePhase)
                throw new FormatException("未知阶段 " + item.Phase);

            item.Effect = node.Has("effect") ? node.Require("effect").AsInt() : item.Sign;
            if (item.Effect != 1 && item.Effect != -1)
                throw new FormatException("股价方向必须是 1 或 -1 " + item.Id);
            if (node.Has("scope"))
                item.Scope = node.Require("scope").AsString();
            if (item.Scope != NewsArchetype.CompanyScope
                && item.Scope != NewsArchetype.SectorScope
                && item.Scope != NewsArchetype.MacroScope)
                throw new FormatException("未知范围 " + item.Scope + " " + item.Id);
            if (node.Has("exchanges"))
                item.Exchanges = ReadTexts(node.Require("exchanges"), 0, "交易所格式错误");
            return item;
        }

        /// <summary>
        /// 用调用方的随机数挑句式、强度和对象，生成一条标题。intensity 返回强度档的下标。
        /// </summary>
        public string Compose(ref PcgRandom random, NewsArchetype archetype, NewsEntity entity, out int intensity)
        {
            int templateIndex = random.Range(0, archetype.Templates.Length);
            intensity = random.Range(0, archetype.Intensities.Length);
            string body = archetype.Templates[templateIndex]
                .Replace("{company}", entity.Company)
                .Replace("{product}", entity.Products[random.Range(0, entity.Products.Length)])
                .Replace("{city}", entity.Cities[random.Range(0, entity.Cities.Length)])
                .Replace("{figure}", entity.Figures[random.Range(0, entity.Figures.Length)]);
            return BusinessCopy.Story(archetype.Id, entity, body);
        }

        public NewsArchetype Archetype(string id)
        {
            return id != null && _archetypes.TryGetValue(id, out NewsArchetype item) ? item : null;
        }

        public NewsEntity Entity(string id)
        {
            return id != null && _entities.TryGetValue(id, out NewsEntity item) ? item : null;
        }

        /// <summary>某个板块的词汇（产品、城市、人物）；没有就用第一份。</summary>
        public NewsEntity SectorVocabulary(string sector)
        {
            for (int i = 0; i < Entities.Count; i++)
            {
                if (Entities[i].Sector == sector)
                    return Entities[i];
            }
            return Entities.Count > 0 ? Entities[0] : null;
        }

        /// <summary>
        /// 一只股票能出的独立新闻数：对每个适用原型，句式 × 强度档 × 对象（产品 + 城市 + 人物）相加。
        /// 只换数字不算；方向由原型决定，不重复计。
        /// </summary>
        public long DistinctFor(string sector)
        {
            NewsEntity vocabulary = SectorVocabulary(sector);
            if (vocabulary == null)
                return 0;
            long objects = vocabulary.Products.Length + vocabulary.Cities.Length + vocabulary.Figures.Length;
            long total = 0;
            for (int i = 0; i < Archetypes.Count; i++)
            {
                NewsArchetype item = Archetypes[i];
                if (item.Scope != NewsArchetype.CompanyScope || !HasSector(item, sector))
                    continue;
                total += (long)item.Templates.Length * item.Intensities.Length * objects;
            }
            return total;
        }

        public bool AppliesTo(NewsArchetype archetype, string sector)
        {
            return HasSector(archetype, sector);
        }

        static List<NewsEntity> ReadEntities(JsonValue root)
        {
            List<JsonValue> items = Items(root, "entities");
            var list = new List<NewsEntity>();
            for (int i = 0; i < items.Count; i++)
                list.Add(ReadEntity(items[i]));
            return list;
        }

        static NewsEntity ReadEntity(JsonValue node)
        {
            if (node == null || node.Kind != JsonKind.Object)
                throw new FormatException("公司必须是对象");

            var item = new NewsEntity();
            item.Id = RequireText(node, "id");
            item.Company = RequireText(node, "company");
            RequireHan(item.Company, "公司名需要中文");
            item.Sector = RequireText(node, "sector");
            RequireHan(item.Sector, "板块需要中文");
            item.Products = ReadTexts(node.Require("products"), 1, "公司至少有一个产品");
            item.Cities = ReadTexts(node.Require("cities"), 1, "公司至少有一个城市");
            item.Figures = ReadTexts(node.Require("figures"), 1, "公司至少有一个人物");
            RequireHanList(item.Products, "产品需要中文");
            RequireHanList(item.Cities, "城市需要中文");
            RequireHanList(item.Figures, "人物需要中文");
            return item;
        }

        static List<JsonValue> Items(JsonValue root, string wrappedKey)
        {
            if (root.Kind == JsonKind.Array)
            {
                if (root.Array == null)
                    throw new FormatException("需要数组");
                return root.Array;
            }

            if (root.Kind == JsonKind.Object)
            {
                JsonValue wrapped = root.Require(wrappedKey);
                if (wrapped.Kind != JsonKind.Array || wrapped.Array == null)
                    throw new FormatException("需要数组");
                return wrapped.Array;
            }

            throw new FormatException("需要数组");
        }

        static string RequireText(JsonValue node, string key)
        {
            string text = node.Require(key).AsString();
            if (string.IsNullOrEmpty(text))
                throw new FormatException("缺少字段 " + key);
            return text;
        }

        static string[] ReadTexts(JsonValue node, int minCount, string message)
        {
            if (node.Kind != JsonKind.Array || node.Array == null || node.Array.Count < minCount)
                throw new FormatException(message);
            var values = new string[node.Array.Count];
            for (int i = 0; i < node.Array.Count; i++)
            {
                string text = node.Array[i].AsString();
                if (string.IsNullOrEmpty(text))
                    throw new FormatException(message);
                values[i] = text;
            }
            return values;
        }

        static int[] ReadMagnitudes(JsonValue node)
        {
            if (node.Kind != JsonKind.Array || node.Array == null || node.Array.Count < 3)
                throw new FormatException("至少 3 个强度档");
            var values = new int[node.Array.Count];
            for (int i = 0; i < node.Array.Count; i++)
            {
                int value = node.Array[i].AsInt();
                if (value <= 0)
                    throw new FormatException("强度档必须是正数");
                if (i > 0 && value <= values[i - 1])
                    throw new FormatException("强度档需要递增");
                values[i] = value;
            }
            return values;
        }

        static void CheckTemplate(string template, string id)
        {
            if (!HasHan(template))
                throw new FormatException("句式需要中文 " + id);
            for (int i = 0; i < KnownSlots.Length; i++)
            {
                if (template.IndexOf(KnownSlots[i], StringComparison.Ordinal) < 0)
                    throw new FormatException("句式缺少槽位 " + KnownSlots[i] + " " + id);
            }

            for (int i = 0; i < template.Length; i++)
            {
                if (template[i] != '{')
                    continue;
                int end = template.IndexOf('}', i + 1);
                if (end < 0)
                    throw new FormatException("槽位没有结束 " + id);
                string token = template.Substring(i, end - i + 1);
                bool known = false;
                for (int s = 0; s < KnownSlots.Length; s++)
                {
                    if (token == KnownSlots[s])
                    {
                        known = true;
                        break;
                    }
                }
                if (!known)
                    throw new FormatException("未知槽位 " + token + " " + id);
                i = end;
            }
        }

        static void RequireHan(string text, string message)
        {
            if (!HasHan(text))
                throw new FormatException(message);
        }

        static void RequireHanList(string[] values, string message)
        {
            for (int i = 0; i < values.Length; i++)
                RequireHan(values[i], message);
        }

        static bool HasHan(string text)
        {
            if (string.IsNullOrEmpty(text))
                return false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= '\u4e00' && c <= '\u9fff')
                    return true;
            }
            return false;
        }
    }
}
