using System;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    public sealed partial class MarketView
    {
        readonly Label _missionTitle = Desk.Text("", "mission-title");
        readonly Label _missionProgress = Desk.Text("", "mission-line");
        readonly Button _endNow = Btn("提前结算");
        readonly Button _tasks = Btn("目标");
        readonly Button _readClose = Btn("今日复盘");
        readonly Button _reviewFinish = Btn("提前结算");
        readonly Button _reviewHide = Btn("返回终端");
        public event Action TaskClicked, SettleClicked, ReviewHideClicked, ReviewShowClicked;

        VisualElement BuildObjectives()
        {
            var strip = Row("mission-strip");
            strip.name = "objectives";
            strip.Add(_missionTitle);
            strip.Add(_missionProgress);
            _tasks.name = "mission-open";
            _endNow.name = "mission-finish";
            _readClose.name = "review-reopen";
            _tasks.clicked += () => TaskClicked?.Invoke();
            _endNow.clicked += () => SettleClicked?.Invoke();
            _readClose.clicked += () => ReviewShowClicked?.Invoke();
            strip.Add(_readClose);
            strip.Add(_endNow);
            strip.Add(_tasks);
            return strip;
        }

        void BuildReviewButtons()
        {
            var panel = _nextDay.parent;
            panel.style.width = 1110;
            _review.Q<Label>(className: "dialog-k").AddToClassList("review-title");
            _reviewBody.AddToClassList("review-details");
            _review.name = "day-review";
            panel.style.maxWidth = Length.Percent(94);
            _review.Q<ScrollView>().style.minHeight = 0;
            _review.Q<ScrollView>().style.flexShrink = 1;
            var buttons = Row("mission-actions");
            _nextDay.RemoveFromHierarchy();
            _reviewHide.clicked += () => ReviewHideClicked?.Invoke();
            _reviewFinish.clicked += () => SettleClicked?.Invoke();
            _reviewFinish.name = "review-finish";
            _reviewHide.name = "review-hide";
            buttons.Add(_reviewHide);
            buttons.Add(_reviewFinish);
            buttons.Add(_nextDay);
            panel.Add(buttons);
        }

        public void Objectives(GameSimulation sim)
        {
            bool ready = sim.CanFinishEarly;
            bool hold = sim.PlayerBlocked;
            bool risk = sim.IsHalted || sim.Regulation?.CountdownActive == true;
            _tasks.text = hold ? "处理待办" : "目标";
            _tasks.EnableInClassList("urgent-action", hold);
            _endNow.text = ready ? "提前结算" : "委托推进";
            Show(_endNow, !hold && (ready || sim.CanDelegate));
            Show(_reviewFinish, ready);
            Show(_reviewHide, !sim.Finished);
            Show(_readClose, sim.Phase == SessionPhase.Review);
            _missionTitle.text = (sim.Chapter?.Title ?? "生涯") + "    第 " + sim.RunDay +
                (sim.Chapter != null ? " / " + sim.Chapter.Days : "") + " 日";
            string text;
            if (sim.PendingDecision) text = "时间已暂停    " + sim.CurrentDecision.Title + "    请先作出决定";
            else if (sim.CaseDue) text = "时间已暂停    " + sim.CaseTitle + "    第 " + sim.CaseVerdictDay + " 日 " + sim.CaseDeadlineText + " 截稿，尚未提交结论";
            else if (sim.Finished) text = sim.ChapterOutcome;
            else if (sim.Chapter != null)
            {
                var goals = sim.ChapterGoals;
                int count = 0;
                string gap = "";
                foreach (var goal in goals)
                    if (goal.Met) count++;
                    else if (gap.Length == 0) gap = goal.Title + "  " + goal.Reason;
                text = "目标 " + count + "/" + goals.Count + "     净值 " + goals[0].Current +
                    "     成交额 " + goals[2].Current + " / " + Money.FromUnits(sim.ChapterRequiredTurnoverUnits).ToYuanString() +
                    "     " + (ready ? "已满足完整结局" : gap);
            }
            else text = !string.IsNullOrEmpty(sim.ProjectReminder) ? sim.ProjectReminder : sim.MentorHint;
            if (!hold && sim.CaseOpen) text += "   │   调查 " + sim.Clues.Count + "/3   ·   第 " + sim.CaseVerdictDay + " 日 " + sim.CaseDeadlineText + " 截稿";
            if (risk && !hold)
                text = (sim.IsHalted ? "当前市场已熔断" : "监管倒计时 " + sim.Regulation.CountdownDaysRemaining + " 日") + "   │   " + text;
            _missionProgress.text = text;
            _missionProgress.tooltip = text;
            _missionProgress.style.color = hold || risk ? Desk.Amber : Desk.Ink;
        }
    }

    public sealed partial class MarketSession
    {
        int _shownTaskDay = -1, _hiddenReviewDay = -1;
        bool _shownDeadline;
        string _reviewSummary;
        int _reviewDay = -1, _reviewCommands = -1;

        void OpenTasks()
        {
            if (_ui.DialogOpen) return;
            if (_sim.PendingDecision) _shownTaskDay = _sim.RunDay;
            if (_sim.CaseDue) _shownDeadline = true;
            Desk.Modal(_root, close =>
            {
                var panel = Desk.Box("dialog");
                panel.name = "mission-panel";
                panel.style.width = 990;
                panel.style.maxWidth = Length.Percent(94);
                var scroll = new ScrollView();
                scroll.style.maxHeight = 660;
                scroll.style.minHeight = 0;
                scroll.style.flexShrink = 1;
                panel.Add(scroll);
                void Section(string title) => scroll.Add(Desk.Text(title, "mission-section"));
                void Line(string text)
                {
                    if (!string.IsNullOrWhiteSpace(text)) scroll.Add(Desk.Text(text, "mission-copy"));
                }
                var pick = _sim.CurrentDecision;
                Section((_sim.Chapter?.Title ?? "交易生涯") + "    /    第 " + _sim.RunDay + " 日");
                if (pick != null)
                {
                    // [任务 10b] 决策优先，保留所有实际后果与当日截止提醒。
                    panel.style.width = 1120;
                    var opening = Desk.Box("story-opening");
                    opening.Add(Desk.Scene(_sim.Chapter.Id));
                    var narrative = Desk.Box("story-narrative");
                    narrative.Add(Desk.Text(pick.Title, "headline"));
                    narrative.Add(Desk.Text(pick.Prompt, "mission-copy"));
                    opening.Add(narrative);
                    scroll.Add(opening);
                    var choices = Desk.Box("mission-actions");
                    void Choice(int index, string title, string effect)
                    {
                        var key = Desk.Action(title + "\n" + effect, () =>
                        {
                            close();
                            var result = RunBank(new EraDecisionCommand(pick.Stage, index));
                            _ui.ShowJuice(result.Message, result.Ok);
                            if (result.Ok) AutoSave();
                        }, "mission-choice");
                        key.name = "era-option-" + index;
                        choices.Add(key);
                    }
                    Choice(0, pick.ChoiceA, pick.ResultA);
                    Choice(1, pick.ChoiceB, pick.ResultB);
                    scroll.Add(choices);
                }
                if (_sim.CaseOpen)
                {
                    Section(_sim.CaseTitle + "    /    " + _sim.Clues.Count + " 份材料    第 " + _sim.CaseVerdictDay + " 日 " + _sim.CaseDeadlineText + " 截稿");
                    Line(_sim.CaseQuestion);
                    var row = Desk.Box("mission-actions");
                    var read = Desk.Action("打开手记", () =>
                    {
                        close();
                        _shell = Shell.Journal;
                        Refresh(true);
                    }, "primary");
                    read.name = "mission-case";
                    row.Add(read);
                    if (_sim.CaseDue)
                    {
                        bool confirm = false;
                        var leave = Desk.Action("放弃调查", null);
                        leave.name = "mission-waive";
                        leave.clicked += () =>
                        {
                            if (!confirm)
                            {
                                leave.text = _sim.Chapter?.Id == "2017" ? "放弃，无完整结局" : "确认放弃";
                                confirm = true;
                                return;
                            }
                            close();
                            RunBank(new WaiveCaseCommand());
                            AutoSave();
                        };
                        row.Add(leave);
                    }
                    scroll.Add(row);
                }
                if (_sim.Chapter != null)
                {
                    // [任务 10b] 折叠只影响显示，通关条件仍逐项使用模拟引擎的判定结果。
                    var goals = Desk.Box("mission-goals");
                    if (pick != null)
                    {
                        goals.style.display = DisplayStyle.None;
                        var toggle = Desk.Action("展开完整目标", null);
                        toggle.name = "mission-goals-toggle";
                        toggle.clicked += () =>
                        {
                            bool expand = goals.style.display == DisplayStyle.None;
                            goals.style.display = expand ? DisplayStyle.Flex : DisplayStyle.None;
                            toggle.text = expand ? "收起完整目标" : "展开完整目标";
                            if (expand) scroll.schedule.Execute(() => scroll.ScrollTo(goals));
                        };
                        toggle.style.alignSelf = Align.FlexStart;
                        scroll.Add(toggle);
                    }
                    scroll.Add(goals);
                    goals.Add(Desk.Text("完整结局    /    第 " + _sim.Chapter.Days + " 日收盘截止", "mission-section"));
                    foreach (var goal in _sim.ChapterGoals)
                    {
                        var label = Desk.Text((goal.Met ? "已达成" : "待完成") + "    " + goal.Title + "    " +
                            goal.Current + "    " + goal.Required + (goal.Met ? "" : "    " + goal.Reason), "mission-goal");
                        label.EnableInClassList("met", goal.Met);
                        goals.Add(label);
                    }
                    goals.Add(Desk.Text("考核净值扣除职业收入、奖金和自营拨款。委托推进会保留持仓和挂单，遇到待办自动停下。", "mission-copy"));
                    if (!string.IsNullOrWhiteSpace(_sim.StorySummary)) goals.Add(Desk.Text(_sim.StorySummary, "mission-copy"));
                    if (!string.IsNullOrWhiteSpace(_sim.CaseReview)) goals.Add(Desk.Text(_sim.CaseReview, "mission-copy"));
                }
                else
                {
                    Section(_sim.MentorHint);
                    Line(_sim.MentorNext);
                    Line(_sim.ProjectReminder);
                }
                // [任务 09c] 任务弹窗底部操作右对齐紧凑排列
                var footer = Desk.Box("dialog-actions");
                if (_sim.Chapter == null)
                    footer.Add(Desk.Action("前往生涯", () => { close(); _shell = Shell.Career; Refresh(true); }, "more-link"));
                footer.Add(Desk.Action("返回", close, "more-link"));
                panel.Add(footer);
                return panel;
            });
        }

        void ConfirmSettlement()
        {
            bool ready = _sim.CanFinishEarly;
            if (!ready && !_sim.CanDelegate) return;
            Desk.Modal(_root, close =>
            {
                var panel = Desk.Box("dialog");
                panel.Add(Desk.Text(ready ? "按当前报价结束本章" : "委托推进至下一项待办", "mission-section"));
                panel.Add(Desk.Text(ready ?
                    "已满足全部通关条件。确定后撤销挂单，保留本刻净值并进入结局，余下交易日、未完成的调查和行情事件都将跳过。" :
                    "财务条件已达标。现有持仓和挂单继续生效，净值仍会变化。遇到调查截稿、剧情决定、风险通知或全部达标时暂停。", "mission-copy"));
                var footer = Desk.Box("dialog-actions");
                footer.Add(Desk.Action("取消", close, "more-link"));
                var confirm = Desk.Action(ready ? "确认结算" : "开始推进", () =>
                {
                    close();
                    if (!ready) { Jump(PlayerJump.Delegate); return; }
                    _hiddenReviewDay = -1;
                    RunBank(new FinishEarlyCommand());
                    if (_sim.Finished) { Progress(); AutoSave(); }
                }, "primary");
                confirm.name = "mission-confirm";
                footer.Add(confirm);
                panel.Add(footer);
                return panel;
            });
        }
    }
}
