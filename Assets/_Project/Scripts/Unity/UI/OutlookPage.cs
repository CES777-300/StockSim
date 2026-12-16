using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    public sealed class OutlookPage
    {
        public readonly VisualElement Root = Desk.Box("outlook-page");
        const int PageSize = 8;
        readonly ScrollView _index = new ScrollView();
        readonly ScrollView _reading = new ScrollView();
        readonly VisualElement _grid = Desk.Box("outlook-grid");
        readonly Label _date = Desk.Text("", "outlook-date");
        readonly Label _count = Desk.Text("", "outlook-small");
        readonly TextField _find = new TextField { name = "outlook-search" };
        readonly List<Button> _filters = new List<Button>();
        readonly Dictionary<string, string> _drafts = new Dictionary<string, string>();
        readonly Button _prev, _next;
        GameSimulation _sim;
        string _fingerprint, _selection, _filter = "待公布";
        int _page;
        List<OutlookIssue> _issues;
        readonly List<OutlookIssue> _visible = new List<OutlookIssue>();

        public OutlookPage()
        {
            var top = Desk.Box("outlook-row");
            top.Add(Desk.Text("财经前瞻", "outlook-heading"));
            top.Add(_date);
            _find.AddToClassList("bare-field");
            _find.AddToClassList("outlook-search");
            _find.textEdition.placeholder = "搜索公司、代码或事件";
            _find.RegisterValueChangedCallback(_ => Filter(_filter));
            top.Add(_find);
            Root.Add(top);
            var body = Desk.Box("outlook-body");
            var left = Desk.Box("outlook-index");
            var filters = Desk.Box("outlook-row");
            foreach (string label in new[] { "待公布", "已关注", "已公布", "政策", "行业", "财报", "特稿" })
            {
                var button = Desk.Action(label, () => Filter(label), "outlook-tab");
                _filters.Add(button);
                filters.Add(button);
            }
            left.Add(filters);
            _index.AddToClassList("outlook-list");
            _index.Add(_grid);
            left.Add(_index);
            var pages = Desk.Box("outlook-row");
            _count.style.flexGrow = 1;
            pages.Add(_count);
            _prev = Desk.Action("上一页", () => Turn(-1), "outlook-tab");
            _next = Desk.Action("下一页", () => Turn(1), "outlook-tab");
            pages.Add(_prev);
            pages.Add(_next);
            left.Add(pages);
            body.Add(left);
            _reading.AddToClassList("outlook-reading");
            body.Add(_reading);
            Root.Add(body);
        }

        public void Invalidate() => _fingerprint = null;

        public void Show(GameSimulation sim)
        {
            if (sim == null) return;
            if (_sim != sim)
            {
                _sim = sim;
                _filter = "待公布";
                _selection = null;
                _drafts.Clear();
                _find.SetValueWithoutNotify("");
                _page = 0;
                Invalidate();
            }
            string key = sim.Clock.TradingDayIndex + "/" + sim.Clock.MinuteOfDay + "/" + sim.Phase + "/" + sim.ActiveTicker;
            if (_fingerprint == key) return;
            _fingerprint = key;
            _issues = sim.ReadOutlook();
            _date.text = sim.Clock.Date + "    /    第 " + sim.RunDay + " 个交易日    ·    " + sim.Clock.TimeText;
            if (_filter == "待公布" && !_issues.Exists(e => !e.Published)) _filter = "已公布";
            Draw();
        }

        void Filter(string label)
        {
            _filter = label;
            _selection = null;
            _page = 0;
            Draw();
        }

        void Turn(int delta)
        {
            _page += delta;
            _selection = null;
            Draw();
        }

        void Draw(bool keepScroll = false)
        {
            if (_sim == null) return;
            foreach (var b in _filters) b.EnableInClassList("is-on", b.text == _filter);
            string query = _find.value?.Trim() ?? "";
            _visible.Clear();
            foreach (var issue in _issues)
            {
                if (_filter == "待公布" ? issue.Published :
                    _filter == "已公布" ? !issue.Published :
                    _filter == "已关注" ? !_sim.OutlookMark(issue.Key).Follow :
                    _filter != issue.Category) continue;
                if (query.Length > 0 && (issue.Title + issue.Topic + issue.Source).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                _visible.Add(issue);
            }
            int last = Math.Max(0, (_visible.Count - 1) / PageSize);
            _page = Mathf.Clamp(_page, 0, last);
            int start = _page * PageSize;
            int end = Math.Min(start + PageSize, _visible.Count);
            int selected = _visible.FindIndex(e => e.Key == _selection);
            if (selected < start || selected >= end) selected = start;
            _selection = selected < end ? _visible[selected].Key : null;
            _count.text = _visible.Count + " 项    /    " + (_page+1) + "  ·  " + (last+1) + " 页";
            _prev.SetEnabled(_page > 0);
            _next.SetEnabled(_page < last);
            _grid.Clear();
            if (!keepScroll) _index.scrollOffset = Vector2.zero;
            for (int i = start; i < end; i++) _grid.Add(Card(_visible[i]));
            if (_visible.Count == 0)
            {
                _grid.Add(Desk.Text(query.Length > 0 ? "当前分类下没有匹配项，试试缩短关键词。" :
                    _filter == "已关注" ? "点开一张卡片，选择「关注」把它放到这里。" :
                    _filter == "已公布" ? "还没有公布的事件。公告发布后可在此回看。" :
                    "本期没有这类事件，试试其他分类。", "outlook-empty"));
            }
            Read(selected < end ? _visible[selected] : null);
        }

        Button Card(OutlookIssue issue)
        {
            var row = Desk.Action("", () => { _selection = issue.Key; Draw(true); }, "outlook-card");
            row.name = "outlook-card-" + issue.Key;
            row.EnableInClassList("outlook-chosen", issue.Key == _selection);
            var top = Desk.Box("outlook-row");
            top.Add(Symbol(issue.Category));
            top.Add(Desk.Text(issue.Category + "    /    " + issue.Topic, "outlook-small"));
            var status = Desk.Text((_sim.OutlookMark(issue.Key).Follow ? "已关注   ·   " : "") +
                (issue.Published ? "已公布" : Remaining(issue)), "outlook-status");
            top.Add(status);
            row.Add(top);
            row.Add(Desk.Text(issue.Title, "outlook-question"));
            row.Add(Desk.Text(issue.Brief, "outlook-data"));
            row.Add(Desk.Text(issue.Due, "outlook-small"));
            foreach (var item in row.Query<VisualElement>().ToList())
                if (item != row) item.pickingMode = PickingMode.Ignore;
            return row;
        }

        string Remaining(OutlookIssue issue)
        {
            int days = issue.DueDay - _sim.Clock.TradingDayIndex;
            return days <= 0 ? "今日公布" : "还剩 " + days + " 个交易日";
        }

        void Read(OutlookIssue issue)
        {
            _reading.Clear();
            _reading.scrollOffset = Vector2.zero;
            if (issue == null)
            {
                _reading.Add(Desk.Text("选择事件查看报道与笔记", "outlook-empty"));
                return;
            }
            OutlookNote note = _sim.OutlookMark(issue.Key);
            var head = Desk.Box("outlook-row");
            var label = Desk.Text(issue.Category + "    /    " + (issue.Published ? "已公布" : "追踪中"), "outlook-small");
            label.style.flexGrow = 1;
            head.Add(label);
            var pin = Desk.Action(note.Follow ? "取消关注" : "+ 关注", () =>
            {
                _sim.SetOutlookMark(issue.Key, !note.Follow, note.Text);
                Draw(true);
            }, "outlook-tab");
            pin.name = "outlook-pin";
            head.Add(pin);
            _reading.Add(head);
            _reading.Add(Desk.Text(issue.Title, "outlook-title"));
            _reading.Add(Desk.Text(issue.Due + "    /    " + issue.Brief, "outlook-data"));
            _reading.Add(Desk.Text(issue.Source, "outlook-description"));
            if (issue.Published)
            {
                _reading.Add(Desk.Text("发布记录", "outlook-section"));
                _reading.Add(Desk.Text(issue.Result, "outlook-result"));
                _reading.Add(Desk.Text("当时的判断", "outlook-section"));
                if (note.Text.Length > 0) _reading.Add(Desk.Text(note.WrittenAt, "outlook-small"));
                var archived = Desk.Text(note.Text.Length > 0 ? note.Text : "公布前没有留下笔记。", "outlook-description");
                archived.enableRichText = false;
                _reading.Add(archived);
            }
            else
            {
                _reading.Add(Desk.Text("我的判断", "outlook-section"));
                var input = new TextField { name = "outlook-note", multiline = true, maxLength = OutlookNote.MaxLength };
                input.AddToClassList("bare-field");
                input.AddToClassList("outlook-note");
                input.textEdition.placeholder = "写下判断与依据。材料不足时可以留空。";
                input.SetValueWithoutNotify(_drafts.TryGetValue(issue.Key, out var draft) ? draft : note.Text);
                _reading.Add(input);
                var foot = Desk.Box("outlook-row");
                var hint = Desk.Text("", "outlook-small");
                hint.style.flexGrow = 1;
                void UpdateStatus(string value)
                {
                    hint.text = value != note.Text ? "未记录    " + value.Length + " / " + OutlookNote.MaxLength :
                        note.Text.Length == 0 ? "公布后锁定笔记" : "已记录    " + note.WrittenAt;
                }
                UpdateStatus(input.value);
                input.RegisterValueChangedCallback(e =>
                {
                    _drafts[issue.Key] = e.newValue;
                    UpdateStatus(e.newValue);
                });
                var save = Desk.Action("记录判断", () =>
                {
                    if (string.IsNullOrWhiteSpace(input.value))
                    {
                        hint.text = "请先填写判断。";
                        return;
                    }
                    if (!_sim.SetOutlookMark(issue.Key, true, input.value))
                    {
                        hint.text = "事件已公布，笔记已锁定。";
                        return;
                    }
                    _drafts.Remove(issue.Key);
                    Draw(true);
                }, "primary");
                save.name = "outlook-save";
                foot.Add(hint);
                foot.Add(save);
                _reading.Add(foot);
                _reading.Add(Desk.Text("记录后自动关注，随本局存档保存。", "outlook-small"));
            }
            _reading.Add(Desk.Text("公开材料    /    " + issue.Clippings.Count, "outlook-section"));
            if (issue.Clippings.Count == 0) _reading.Add(Desk.Text("尚未收到相关报道。", "outlook-small"));
            for (int i = issue.Clippings.Count - 1; i >= 0; i--)
                _reading.Add(Desk.Text(issue.Clippings[i], "outlook-clip"));
        }

        // Compact category pictograms, sized independently of the card layout.
        static VisualElement Symbol(string category)
        {
            var icon = Desk.Box("outlook-symbol");
            icon.generateVisualContent += ctx =>
            {
                var p = ctx.painter2D;
                p.strokeColor = Desk.Ink;
                p.lineWidth = 1.8f;
                void Stroke(float x, float y, float dx, float dy)
                {
                    p.BeginPath();
                    p.MoveTo(new Vector2(x, y));
                    p.LineTo(new Vector2(dx, dy));
                    p.Stroke();
                }
                if (category == "政策")
                {
                    Stroke(2,8,12,2); Stroke(12,2,22,8); Stroke(2,8,22,8);
                    for (int x = 5; x <= 19; x+=7) Stroke(x,11,x,18);
                    Stroke(2,21,22,21);
                }
                else if (category == "财报")
                {
                    Stroke(2,21,22,21); Stroke(3,21,3,3);
                    for (int i=0;i<3;i++) Stroke(8+6*i,18,8+6*i,13-4*i);
                }
                else if (category == "行业")
                {
                    Stroke(2,5,2,21); Stroke(2,21,22,21); Stroke(22,21,22,8);
                    Stroke(22,8,14,13); Stroke(14,13,14,8); Stroke(14,8,6,13); Stroke(6,13,6,5); Stroke(6,5,2,5);
                }
                else
                {
                    p.BeginPath(); p.Arc(new Vector2(10,10),7,0,360); p.Stroke(); Stroke(15,15,22,22);
                }
            };
            return icon;
        }
    }
}
