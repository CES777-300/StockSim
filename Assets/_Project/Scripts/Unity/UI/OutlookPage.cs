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
        readonly Button _prev, _next, _first, _lastPage;
        // [任务 13a] 日程只使用模拟器已经公开的日期，不推断事件结果。
        readonly VisualElement _calendar = Desk.Box("outlook-calendar");
        int? _dueDay;
        // [任务 13b] 页码与总页数放在一起，可输入回车或点击跳转。
        readonly TextField _jumpInput = new TextField { maxLength = 5, name = "outlook-page-input" };
        readonly Label _total = Desk.Text("", "outlook-pages");
        readonly Button _jump;
        GameSimulation _sim;
        string _fingerprint, _selection, _filter = "聚焦";
        int _page, _totalPages = 1;
        List<OutlookIssue> _issues;
        readonly List<OutlookIssue> _visible = new List<OutlookIssue>();
        /// <summary>自选判断（宿主注入）。财报卡片是否属于玩家关注的标的。</summary>
        public Func<string, bool> Watched;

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
            foreach (string label in new[] { "聚焦", "待公布", "已关注", "已公布", "政策", "行业", "财报", "特稿" })
            {
                var button = Desk.Action(label, () => Filter(label), "outlook-tab");
                _filters.Add(button);
                filters.Add(button);
            }
            left.Add(filters);
            // [任务 13a] 行业分类与公布日可交叉筛选。
            left.Add(_calendar);
            _index.AddToClassList("outlook-list");
            _index.Add(_grid);
            left.Add(_index);
            var pages = Desk.Box("outlook-row");
            _count.style.flexGrow = 1;
            pages.Add(_count);
            // [任务 13b] 页码输入和翻页按钮都经过同一套范围检查。
            pages.AddToClassList("outlook-pager");
            _first = Desk.Action("首页", () => JumpToPage(0), "outlook-tab");
            _prev = Desk.Action("上一页", () => Turn(-1), "outlook-tab");
            _jumpInput.AddToClassList("bare-field");
            _jumpInput.AddToClassList("outlook-jump");
            _jumpInput.textEdition.placeholder = "页码";
            _jumpInput.tooltip = "输入页码后按回车，或点击跳转";
            _jumpInput.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                {
                    evt.StopPropagation();
                    JumpFromInput();
                }
            }, TrickleDown.TrickleDown);
            _jump = Desk.Action("跳转", JumpFromInput, "outlook-tab");
            _jump.name = "outlook-jump";
            _next = Desk.Action("下一页", () => Turn(1), "outlook-tab");
            _lastPage = Desk.Action("末页", () => JumpToPage(_totalPages - 1), "outlook-tab");
            _first.name = "outlook-first";
            _prev.name = "outlook-prev";
            _next.name = "outlook-next";
            _lastPage.name = "outlook-last";
            pages.Add(_first);
            pages.Add(_prev);
            pages.Add(_jumpInput);
            pages.Add(_total);
            pages.Add(_jump);
            pages.Add(_next);
            pages.Add(_lastPage);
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
                _filter = "聚焦";
                // [任务 13a] 换存档后不继承上局的公布日筛选。
                _dueDay = null;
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
            if ((_filter == "待公布" || _filter == "聚焦") && !_issues.Exists(e => !e.Published)) _filter = "已公布";
            Draw();
        }

        // 聚焦：把几百项全市场日程收敛成“和你有关”的一页——本章剧情与特稿全收，
        // 政策/行业只看三日内到期的，财报只看你持仓、自选、当前股和本章公司的。
        bool Focused(OutlookIssue issue, int today, HashSet<string> mine)
        {
            if (issue.Published) return false;
            if (issue.Category == "特稿") return true;
            if (issue.Category == "政策" || issue.Category == "行业")
                return issue.DueDay - today <= 3;
            return mine.Contains(issue.Topic) || Watched?.Invoke(issue.Topic) == true;
        }

        HashSet<string> MyTickers()
        {
            var mine = new HashSet<string>();
            if (!string.IsNullOrEmpty(_sim.ActiveTicker)) mine.Add(_sim.ActiveTicker);
            foreach (var book in _sim.Books)
            {
                if (_sim.HasPosition(book.Ticker)) mine.Add(book.Ticker);
                if (_sim.Chapter != null && Array.IndexOf(_sim.Chapter.Names, book.Name) >= 0)
                    mine.Add(book.Ticker);
            }
            return mine;
        }

        void Filter(string label)
        {
            _filter = label;
            // [任务 13a] 切换分类或检索新词，从全日期开始查看。
            _dueDay = null;
            _selection = null;
            _page = 0;
            Draw();
        }

        // [任务 13b] 无效输入恢复当前页，不丢失事件选择或草稿。
        void JumpFromInput()
        {
            if (int.TryParse(_jumpInput.value?.Trim(), out int target))
                JumpToPage(target - 1);
            _jumpInput.SetValueWithoutNotify((_page + 1).ToString());
        }

        void Turn(int delta) => JumpToPage(_page + delta);

        void JumpToPage(int targetPage)
        {
            int clamped = Mathf.Clamp(targetPage, 0, _totalPages - 1);
            if (clamped == _page) return;
            _page = clamped;
            _selection = null;
            Draw();
        }

        // [任务 13a] 仅为当前筛选下的实际公布日创建日期按钮。已公布历史按最近优先。
        void DrawCalendar(int today)
        {
            _calendar.Clear();
            var dates = new SortedDictionary<int, (string Date, int Count)>();
            foreach (var issue in _visible)
            {
                dates.TryGetValue(issue.DueDay, out var slot);
                var date = issue.Due.Split(' ')[0];
                dates[issue.DueDay] = (date, slot.Count + 1);
            }
            if (_dueDay.HasValue && !dates.ContainsKey(_dueDay.Value)) _dueDay = null;
            _calendar.style.display = dates.Count > 1 ? DisplayStyle.Flex : DisplayStyle.None;
            if (dates.Count < 2) { _dueDay = null; return; }

            void AddDate(int? day, string caption, int count)
            {
                var chip = Desk.Action(caption + "  ·  " + count, () =>
                {
                    _dueDay = day;
                    _selection = null;
                    _page = 0;
                    Draw();
                }, "outlook-day");
                chip.name = "outlook-day-" + (day?.ToString() ?? "all");
                chip.EnableInClassList("is-on", _dueDay == day);
                _calendar.Add(chip);
            }
            _calendar.Add(Desk.Text("公布日", "outlook-small"));
            AddDate(null, "全部", _visible.Count);
            var days = new List<int>(dates.Keys);
            if (_filter == "已公布") days.Reverse();
            // 长生涯折叠成下拉框，避免历史日期挤占阅读区。
            if (days.Count > 5)
            {
                var labels = new List<string> { "选择日期" };
                foreach (int day in days) labels.Add(dates[day].Date + "    " + dates[day].Count + " 项");
                var choose = new DropdownField(labels, _dueDay.HasValue ? days.IndexOf(_dueDay.Value)+1 : 0);
                choose.name = "outlook-calendar-menu";
                choose.AddToClassList("outlook-dates");
                choose.RegisterValueChangedCallback(_ =>
                {
                    _dueDay = choose.index > 0 ? days[choose.index - 1] : (int?)null;
                    _selection = null;
                    _page = 0;
                    Draw();
                });
                _calendar.Add(choose);
            }
            else
            {
                foreach (int day in days)
                    AddDate(day, day == today ? "今天" : dates[day].Date, dates[day].Count);
            }
            if (_dueDay.HasValue) _visible.RemoveAll(row => row.DueDay != _dueDay.Value);
        }

        void Draw(bool keepScroll = false)
        {
            if (_sim == null) return;
            foreach (var b in _filters) b.EnableInClassList("is-on", b.text == _filter);
            string query = _find.value?.Trim() ?? "";
            HashSet<string> mine = _filter == "聚焦" ? MyTickers() : null;
            int today = _sim.Clock.TradingDayIndex;
            _visible.Clear();
            foreach (var issue in _issues)
            {
                if (_filter == "聚焦" ? !Focused(issue, today, mine) :
                    _filter == "待公布" ? issue.Published :
                    _filter == "已公布" ? !issue.Published :
                    _filter == "已关注" ? !_sim.OutlookMark(issue.Key).Follow :
                    _filter != issue.Category) continue;
                if (query.Length > 0 && (issue.Title + issue.Topic + issue.Source).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                _visible.Add(issue);
            }
            // [任务 13a] [任务 13b] 先筛公布日，再计算可跳转的页数。
            DrawCalendar(today);
            int last = Math.Max(0, (_visible.Count - 1) / PageSize);
            _totalPages = last + 1;
            _page = Mathf.Clamp(_page, 0, last);
            _jumpInput.SetValueWithoutNotify((_page + 1).ToString());
            int start = _page * PageSize;
            int end = Math.Min(start + PageSize, _visible.Count);
            int selected = _visible.FindIndex(e => e.Key == _selection);
            if (selected < start || selected >= end) selected = start;
            _selection = selected < end ? _visible[selected].Key : null;
            if (_filter == "聚焦")
            {
                int pending = 0;
                foreach (var issue in _issues) if (!issue.Published) pending++;
                _count.text = "聚焦 " + _visible.Count + " 项    ·    全部待公布 " + pending + " 项";
            }
            else _count.text = "共 " + _visible.Count + " 项";
            _total.text = "/ " + _totalPages;
            _jumpInput.SetEnabled(last > 0);
            _jump.SetEnabled(last > 0);
            _first.SetEnabled(_page > 0);
            _prev.SetEnabled(_page > 0);
            _next.SetEnabled(_page < last);
            _lastPage.SetEnabled(_page < last);
            _grid.Clear();
            if (!keepScroll) _index.scrollOffset = Vector2.zero;
            for (int i = start; i < end; i++) _grid.Add(Card(_visible[i]));
            if (_visible.Count == 0)
            {
                _grid.Add(Desk.Text(query.Length > 0 ? "当前分类下没有匹配项，试试缩短关键词。" :
                    _filter == "聚焦" ? "焦点内（持仓、自选、本章公司、三日内政策与行业）暂无待公布事件。全部日程在「待公布」页。" :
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
            // [任务 13a] 用图标、类别名和日期共同定位事件。
            var top = Desk.Box("outlook-row");
            top.Add(Symbol(issue.Category));
            var type = Desk.Text(issue.Category, "outlook-kind");
            type.style.color = CategoryInk(issue.Category);
            top.Add(type);
            top.Add(Desk.Text(issue.Topic, "outlook-small"));
            var status = Desk.Text((_sim.OutlookMark(issue.Key).Follow ? "已关注   ·   " : "") +
                (issue.Published ? "已公布" : Remaining(issue)), "outlook-status");
            top.Add(status);
            row.Add(top);
            row.Add(Desk.Text(issue.Title, "outlook-question"));
            row.Add(Desk.Text(issue.Brief, "outlook-data"));
            var due = Desk.Box("outlook-row");
            due.Add(Desk.Text(issue.Due, "outlook-small"));
            var tag = _drafts.ContainsKey(issue.Key) && !issue.Published ? "草稿" :
                _sim.OutlookMark(issue.Key).Text.Length > 0 ? "已记录" :
                issue.Clippings.Count == 0 ? "" : issue.Clippings.Count + " 条材料";
            due.Add(Desk.Text(tag, "outlook-status"));
            row.Add(due);
            // [任务 13a] 卡片与详情共享同一交易日日程，进度不代表预测概率。
            row.Add(ObservationMeter(issue, out _, out _, out _));
            foreach (var item in row.Query<VisualElement>().ToList())
                if (item != row) item.pickingMode = PickingMode.Ignore;
            return row;
        }

        string Remaining(OutlookIssue issue)
        {
            int days = issue.DueDay - _sim.Clock.TradingDayIndex;
            return days <= 0 ? "今日公布" : "还剩 " + days + " 个交易日";
        }

        // [任务 13a] 进度表示已到达的交易日，只依据游戏时钟和公开日程。
        VisualElement ObservationMeter(OutlookIssue issue, out bool briefing, out int elapsed, out int span)
        {
            int today = _sim.Clock.TradingDayIndex;
            int first = today - _sim.RunDay + 1;
            briefing = issue.Category == "政策" || issue.Category == "行业";
            if (briefing) first = Math.Max(first, issue.DueDay - 2);
            span = Math.Max(1, issue.DueDay - first + 1);
            elapsed = Mathf.Clamp(today - first + 1, 0, span);
            var meter = Desk.Box("outlook-meter");
            var fill = Desk.Box("outlook-elapsed");
            fill.style.width = Length.Percent(100f * elapsed / span);
            fill.style.backgroundColor = CategoryInk(issue.Category);
            meter.Add(fill);
            return meter;
        }

        void ObservationWindow(OutlookIssue issue)
        {
            var meter = ObservationMeter(issue, out bool briefing, out int elapsed, out int span);
            var line = Desk.Box("outlook-row");
            line.Add(Desk.Text(briefing ? "本期观察日" : "开局至公布日", "outlook-small"));
            var time = Desk.Text(elapsed + " / " + span + " 个交易日    ·    " +
                (issue.Published ? "已公布" : Remaining(issue)), "outlook-status");
            line.Add(time);
            _reading.Add(line);
            meter.name = "outlook-progress";
            meter.tooltip = "已到达的交易日 / 观察窗口的总交易日数。结果以实际公告为准。";
            _reading.Add(meter);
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
            // [任务 13a] 详情顶栏沿用当前卡片标识，关注状态与发布状态分开。
            head.Add(Symbol(issue.Category));
            var label = Desk.Text(issue.Category + "    /    " + issue.Topic, "outlook-small");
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
            ObservationWindow(issue);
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

        // [任务 13a] 四种类别的图标与时间进度条使用同一组低饱和色。
        static Color CategoryInk(string category) => category switch
        {
            "政策" => new Color32(235, 187, 124, 255),
            "行业" => new Color32(128, 200, 237, 255),
            "财报" => new Color32(123, 203, 176, 255),
            _ => new Color32(183, 166, 231, 255)
        };

        static VisualElement Symbol(string category)
        {
            var icon = Desk.Box("outlook-symbol");
            icon.generateVisualContent += ctx =>
            {
                var p = ctx.painter2D;
                p.strokeColor = CategoryInk(category);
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
