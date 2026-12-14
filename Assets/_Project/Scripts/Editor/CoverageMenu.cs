using System.IO;
using UnityEditor;
using UnityEngine;
using StockSim.Core;

namespace StockSim.EditorTools
{
    public static class CoverageMenu
    {
        const int Minimum = 5000;

        [MenuItem("StockSim/Check News Coverage")]
        public static void CheckNewsCoverage()
        {
            string data = Path.Combine(Application.dataPath, "_Project", "Data");
            TemplateEngine engine = TemplateEngine.Load(
                Path.Combine(data, "news", "archetypes.json"),
                Path.Combine(data, "news", "entities.json"));
            SimConfig config = SimConfig.Load(data);
            int failed = 0;
            for (int i = 0; i < config.Listings.Count; i++)
            {
                StockListing listing = config.Listings[i];
                long count = engine.DistinctFor(listing.Sector);
                if (count >= Minimum)
                    continue;
                failed++;
                Debug.LogError(listing.Ticker + " 独立新闻 " + count + " 条，少于 " + Minimum);
            }

            if (failed == 0)
                Debug.Log("每只股票独立新闻都不低于 " + Minimum + " 条。");
        }

        static long CountForSector(TemplateEngine engine, string sector)
        {
            int archetypes = 0;
            int intensity = 0;
            for (int i = 0; i < engine.Archetypes.Count; i++)
            {
                NewsArchetype item = engine.Archetypes[i];
                if (!Contains(item.Sectors, sector))
                    continue;
                archetypes++;
                if (item.Intensities != null && item.Intensities.Length > intensity)
                    intensity = item.Intensities.Length;
            }

            int objects = 0;
            for (int i = 0; i < engine.Entities.Count; i++)
            {
                NewsEntity entity = engine.Entities[i];
                if (entity.Sector != sector)
                    continue;
                int slots = Length(entity.Products) * Length(entity.Cities) * Length(entity.Figures);
                if (slots > objects)
                    objects = slots;
            }

            if (archetypes == 0)
                archetypes = engine.Archetypes.Count;
            if (objects == 0)
                objects = engine.Entities.Count;
            if (intensity == 0)
                intensity = 3;
            return CoverageReport.Count(archetypes, objects, intensity);
        }

        static int Length(string[] values)
        {
            return values == null ? 0 : values.Length;
        }

        static bool Contains(string[] values, string item)
        {
            if (values == null)
                return false;
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i] == item)
                    return true;
            }
            return false;
        }
    }
}
