using System.IO;
using NUnit.Framework;
using StockSim.Core;
using UnityEngine;

namespace StockSim.Tests
{
    public class HelpTests
    {
        static readonly string[] TriggeredTips = { "market", "stock", "order", "fill", "review", "news", "regulation", "bank", "career", "saves" };

        [Test]
        public void EveryTriggeredTipHasText()
        {
            HelpBook book = Load();
            foreach (string id in TriggeredTips)
            {
                HelpTip tip = book.Tip(id);
                Assert.IsNotNull(tip, "help.json 缺少提示 " + id);
                Assert.IsNotEmpty(tip.Text);
            }
        }

        [Test]
        public void Glossary_SearchFindsByTermAndText()
        {
            HelpBook book = Load();
            Assert.GreaterOrEqual(book.Glossary.Count, 25);
            Assert.AreEqual(book.Glossary.Count, book.Search("").Count);
            Assert.IsTrue(book.Search("T+1").Exists(e => e.Term == "T+1"));
            Assert.IsTrue(book.Search("保证金").Exists(e => e.Term == "强平"));
            Assert.AreEqual(0, book.Search("不存在的词条xyz").Count);
        }

        static HelpBook Load()
        {
            return HelpBook.Read(JsonValue.ReadFile(Path.Combine(Application.dataPath, "_Project", "Data", "help.json")));
        }
    }
}
