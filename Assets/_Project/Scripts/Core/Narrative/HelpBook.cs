using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed class HelpTip
    {
        public string Id;
        public string Title;
        public string Text;
    }

    public sealed class GlossaryEntry
    {
        public string Term;
        public string Text;
    }

    /// <summary>新手提示和术语词典，来自 Data/help.json。</summary>
    public sealed class HelpBook
    {
        public readonly List<HelpTip> Tips = new List<HelpTip>();
        public readonly List<GlossaryEntry> Glossary = new List<GlossaryEntry>();

        public static HelpBook Empty()
        {
            return new HelpBook();
        }

        public static HelpBook Read(JsonValue root)
        {
            var book = new HelpBook();
            List<JsonValue> tips = root.Require("tips").Array;
            for (int i = 0; i < tips.Count; i++)
            {
                book.Tips.Add(new HelpTip
                {
                    Id = tips[i].Require("id").AsString(),
                    Title = tips[i].Require("title").AsString(),
                    Text = tips[i].Require("text").AsString()
                });
            }
            List<JsonValue> terms = root.Require("glossary").Array;
            for (int i = 0; i < terms.Count; i++)
            {
                book.Glossary.Add(new GlossaryEntry
                {
                    Term = terms[i].Require("term").AsString(),
                    Text = terms[i].Require("text").AsString()
                });
            }
            return book;
        }

        public HelpTip Tip(string id)
        {
            for (int i = 0; i < Tips.Count; i++)
            {
                if (Tips[i].Id == id)
                    return Tips[i];
            }
            return null;
        }

        /// <summary>按词条名或解释里的字查找；空查询返回全部。</summary>
        public List<GlossaryEntry> Search(string query)
        {
            var hits = new List<GlossaryEntry>();
            string q = (query ?? "").Trim();
            for (int i = 0; i < Glossary.Count; i++)
            {
                GlossaryEntry entry = Glossary[i];
                if (q.Length == 0
                    || entry.Term.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                    || entry.Text.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                    hits.Add(entry);
            }
            return hits;
        }
    }
}
