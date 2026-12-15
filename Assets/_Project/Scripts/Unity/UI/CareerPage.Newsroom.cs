using System;
using StockSim.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace StockSim.Unity
{
    public sealed partial class CareerPage
    {
        VisualElement Newsroom(GameSimulation sim, Action<ICommand> run)
        {
            var card = Card("临江财经报    /    来源信誉 " + sim.EditorialTrust + " / 100");
            card.Add(Note("整班无差错，信誉 +5。每版差错扣 6，补发更正恢复 5。每版旧稿未处理会扣减下次编辑奖金的 10%，上限 50%。"));
            card.Add(Note("来源信誉达到 75 并清空勘误后，主编严荷将开放署名委托。"));
            if (!string.IsNullOrEmpty(sim.EditorFeedback)) card.Add(Desk.Text(sim.EditorFeedback, "career-callout"));
            if (sim.CorrectionsPending > 0)
            {
                var button = Btn("更正校样", () => OpenCorrection(sim, run));
                button.SetEnabled(!sim.Imprisoned);
                card.Add(Line("待勘误 " + sim.CorrectionsPending + " 版    /    下班奖金将扣减 " + sim.EditorBonusPenalty + "%",
                    sim.NextCorrection.Printed, button));
            }
            return card;
        }

        void OpenCorrection(GameSimulation sim, Action<ICommand> run)
        {
            var issue = sim.NextCorrection;
            if (issue == null) return;
            Desk.Modal(Root, close =>
            {
                var panel = Desk.Box("dialog");
                panel.style.width = 820;
                panel.style.maxWidth = Length.Percent(94);
                panel.Add(Desk.Text("临江财经报    /    更正 #" + issue.Ticket, "headline"));
                var scroll = new ScrollView();
                scroll.style.maxHeight = 400;
                panel.Add(scroll);
                scroll.Add(Desk.Text(issue.PrintedOn + "    原刊", "eyebrow"));
                scroll.Add(Desk.Text(issue.Printed));
                if (!string.IsNullOrEmpty(sim.EditorFeedback))
                    scroll.Add(Desk.Text(sim.EditorFeedback, "hint"));
                scroll.Add(Desk.Text("依次选取主标题和补充事实。再次点击可撤回。", "hint"));
                var brief = issue.Brief;
                var lead = Desk.Text("");
                var detail = Desk.Text("");
                var sources = new Button[4];
                int first = -1, second = -1;
                var actions = Desk.Box("btn-row");
                var submit = Desk.Action("签发更正", () =>
                {
                    if (first < 0 || second < 0) return;
                    close();
                    run(new CareerActionCommand(CareerAction.Correct, issue.Ticket, first * 4 + second));
                }, "primary");
                submit.name = "correction-submit";
                void ShowDraft()
                {
                    for (int i = 0; i < sources.Length; i++)
                    {
                        var button = sources[i];
                        button.EnableInClassList("is-on", i == first || i == second);
                        button.text = (i == first ? "主标题    " : i == second ? "补充    " : "") + brief.Citation(i);
                    }
                    lead.text = "主标题    /    " + brief.Lead + "    ·    " + (first < 0 ? "待选" : brief.Fact(first));
                    detail.text = "补充    /    " + brief.Detail + "    ·    " + (second < 0 ? "待选" : brief.Fact(second));
                    submit.SetEnabled(first >= 0 && second >= 0);
                }
                for (int n = 0; n < sources.Length; n++)
                {
                    int source = (n * 3 + issue.Ticket) % sources.Length;
                    var button = Desk.Action("", () =>
                    {
                        if (source == first) first = -1;
                        else if (source == second) second = -1;
                        else if (first < 0) first = source;
                        else second = source;
                        ShowDraft();
                    });
                    button.name = "correction-source-" + n;
                    button.style.minHeight = 40;
                    button.style.whiteSpace = WhiteSpace.Normal;
                    sources[source] = button;
                    scroll.Add(button);
                }
                scroll.Add(lead);
                scroll.Add(detail);
                actions.Add(Desk.Action("稍后处理", close));
                actions.Add(submit);
                panel.Add(actions);
                ShowDraft();
                return panel;
            });
        }
    }
}
