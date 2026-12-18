using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    /// <summary>帮助页：新手引导全文 + 可搜索的术语词典。</summary>
    public sealed class HelpPage
    {
        public readonly ScrollView Root = new ScrollView(ScrollViewMode.Vertical);
        readonly VisualElement _terms = new VisualElement();
        HelpBook _book;

        public HelpPage()
        {
            Desk.Center(Root, 980);
        }

        public void Show(HelpBook book, System.Action onResetTips)
        {
            if (_book == book && Root.childCount > 0)
                return;
            _book = book;
            Root.Clear();

            // [任务 09c] 标题和入门入口同排，正文列宽独立于按钮。
            var heading = Desk.Box("help-heading");
            heading.Add(Desk.Text("帮助中心", "headline"));
            var guideButton = Desk.Action("零基础入门    /    第一天", () => Desk.Modal(Root, Desk.Guide), "primary");
            guideButton.name = "beginner-guide";
            heading.Add(guideButton);
            Root.Add(heading);
            var guide = Card("新手引导");
            for (int i = 0; i < book.Tips.Count; i++)
            {
                var title = new Label((i + 1) + ". " + book.Tips[i].Title);
                title.AddToClassList("v");
                title.style.marginTop = 8;
                guide.Add(title);
                guide.Add(Note(book.Tips[i].Text));
            }
            var reset = new Button { text = "重新显示提示" };
            reset.AddToClassList("btn");
            reset.style.flexGrow = 0;
            reset.style.width = 160;
            reset.style.marginTop = 12;
            reset.clicked += () => onResetTips();
            guide.Add(reset);
            Root.Add(guide);

            var dictionary = Card("术语词典");
            var search = new TextField();
            search.AddToClassList("bare-field");
            search.style.marginBottom = 8;
            search.RegisterValueChangedCallback(evt => FillTerms(evt.newValue));
            var hint = Note("输入词条或解释里的字查找，例如「保证金」。");
            dictionary.Add(hint);
            dictionary.Add(search);
            dictionary.Add(_terms);
            Root.Add(dictionary);
            FillTerms("");
        }

        void FillTerms(string query)
        {
            _terms.Clear();
            List<GlossaryEntry> hits = _book.Search(query);
            if (hits.Count == 0)
                _terms.Add(Note("没有找到。"));
            for (int i = 0; i < hits.Count; i++)
            {
                var row = new VisualElement();
                row.style.marginTop = 8;
                var term = new Label(hits[i].Term);
                term.AddToClassList("v");
                row.Add(term);
                row.Add(Note(hits[i].Text));
                _terms.Add(row);
            }
        }

        static VisualElement Card(string title)
        {
            var card = new VisualElement();
            card.AddToClassList("card");
            card.style.maxWidth = 980;
            var head = new Label(title);
            head.AddToClassList("card-title");
            card.Add(head);
            return card;
        }

        static Label Note(string text)
        {
            var label = new Label(text);
            label.AddToClassList("k");
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginTop = 2;
            return label;
        }
    }
}
