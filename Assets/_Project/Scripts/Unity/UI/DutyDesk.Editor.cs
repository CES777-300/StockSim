using System;
using System.Collections.Generic;
using StockSim.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace StockSim.Unity
{
    public sealed partial class DutyDesk
    {
        readonly List<int> _misprints = new List<int>();

        void Edit()
        {
            var briefs = EditorialBrief.Briefs;
            int start = (int)((_sim.Seed % (ulong)briefs.Length + (ulong)_sim.Clock.TradingDayIndex * 3UL) % (ulong)briefs.Length);
            int issue = (start + _deck[_round]) % briefs.Length;
            var item = briefs[issue];
            Prompt("要闻版    /    第 " + (_round+1) + " 版", "两条消息组成一篇短讯。点击或拖到版面，再点排好的稿件撤回。");
            var board = Desk.Box("duty-row");
            _stage.Add(board);
            var wire = Desk.Box("duty-fill");
            board.Add(wire);
            var paper = Desk.Box("duty-proof");
            board.Add(paper);
            paper.Add(Desk.Text("临江财经报", "proof-masthead"));
            paper.Add(Desk.Text("城市快讯      /      " + _sim.Clock.Date.ToString() + "      /      校样", "proof-caption"));
            var order = Shuffle(4);
            var options = new Button[4];
            // [任务 09c] 来源标识和稿件正文分层，已入版状态始终可见。
            var sources = new Label[4];
            var slots = new Button[2];
            var positions = new[] { -1,-1 };
            string Source(int i) => item.Source(i);
            string Fact(int i) => item.Fact(i);
            var status = Desk.Text("", "duty-note");
            // [任务 09c] 所有 Render 回调捕获的控件在注册前声明。
            Button swap = null, submit = null, clear = null;
            for (int i=0; i<slots.Length; i++)
            {
                int n = i;
                paper.Add(Desk.Text((n == 0 ? "主标题     /     " + item.Lead : "补充事实   /   " + item.Detail), "proof-label"));
                slots[n] = Desk.Action("", () => { positions[n] = -1; Render(); }, "proof-slot");
                slots[n].name = "proof-" + n;
                paper.Add(slots[n]);
            }
            var foot = Desk.Box("duty-row");
            status.AddToClassList("duty-fill");
            foot.Add(status);
            swap = Desk.Action("调换顺序", () =>
            {
                (positions[0],positions[1]) = (positions[1],positions[0]);
                Render();
            });
            swap.name = "swap-proof";
            foot.Add(swap);
            // [任务 09c] 编辑工具与签发分开，空版不允许清空。
            clear = Desk.Action("清空版面", () => { positions[0] = positions[1] = -1; Render(); });
            foot.Add(clear);
            _stage.Add(foot);
            bool Ready() => positions[0] >= 0 && positions[1] >= 0;
            submit = Submit("签发本版", Ready, () =>
            {
                bool correct = positions[0] == 0 && positions[1] == 1;
                if (!correct && _sim.CareerProjects)
                    _misprints.Add(EditorialCorrection.Encode(issue, positions[0], positions[1]));
                return (correct, item.Citation(0) + "。" + item.Citation(1) + "。");
            });
            void Render()
            {
                for (int n=0; n<4; n++)
                {
                    int i = order[n];
                    var card = options[n];
                    int slot = Array.IndexOf(positions,i);
                    card.EnableInClassList("used", slot != -1);
                    // [任务 09c] 单独更新来源行，不重建拖动节点。
                    sources[n].text = (slot == -1 ? ((char)('A'+n)).ToString() : (slot == 0 ? "标题" : "补充")) +
                        "      " + Source(i);
                }
                for (int j=0; j<slots.Length; j++)
                {
                    int i = positions[j];
                    slots[j].text = i < 0 ? "待排入稿件" : Fact(i);
                    slots[j].EnableInClassList("filled", i >= 0);
                }
                status.text = Ready() ? "复核标题与补充材料的来源、时点和顺序，再签发。" :
                    "先找「" + (positions[0] < 0 ? item.Lead : item.Detail) + "」的可靠材料。";
                submit.SetEnabled(Ready());
                swap.SetEnabled(Ready());
                clear.SetEnabled(positions[0] >= 0 || positions[1] >= 0);
            }
            void Place(int i, int target)
            {
                int old = Array.IndexOf(positions,i);
                if (target < 0)
                {
                    if (old >= 0) positions[old] = -1;
                    else if (!Ready()) positions[Array.IndexOf(positions,-1)] = i;
                    else { status.text = "两个位置已满。请先退回一条，或直接拖到目标位置替换。"; return; }
                }
                else
                {
                    if (old >= 0) positions[old] = positions[target];
                    positions[target] = i;
                }
                Render();
            }
            for (int n=0; n<order.Length; n++)
            {
                int i = order[n];
                var button = Desk.Action("", () => Place(i,-1), "proof-wire");
                button.name = "newswire-" + n;
                // [任务 09c] 文字不拦截鼠标，按下、拖动和松开均归属于原稿按钮。
                sources[n] = Desk.Text("", "wire-source");
                var text = Desk.Text(Fact(i), "wire-fact");
                sources[n].pickingMode = text.pickingMode = PickingMode.Ignore;
                button.Add(sources[n]);
                button.Add(text);
                button.tooltip = Source(i) + "  /  " + Fact(i);
                AttachClipping(button, slots, Fact(i), target => Place(i,target));
                options[n] = button;
                wire.Add(button);
            }
            Render();
        }

        // Separate drag capture from Button's built-in submit event for keyboard users.
        void AttachClipping(Button card, Button[] slots, string title, Action<int> place)
        {
            Label ghost = null;
            Vector2 start = default;
            int captured = -1;
            int Over(Vector2 point) => Array.FindIndex(slots, b => b.worldBound.Contains(point));
            void Release()
            {
                captured = -1;
                ghost?.RemoveFromHierarchy();
                ghost = null;
                foreach (var slot in slots) slot.RemoveFromClassList("drop");
            }
            card.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || captured >= 0) return;
                e.StopImmediatePropagation();
                start = e.position;
                captured = e.pointerId;
                card.CapturePointer(captured);
                card.Focus();
            }, TrickleDown.TrickleDown);
            card.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (captured != e.pointerId) return;
                if (ghost == null && ((Vector2)e.position - start).sqrMagnitude < 49) return;
                if (ghost == null)
                {
                    ghost = Desk.Text(title,"proof-ghost");
                    ghost.pickingMode = PickingMode.Ignore;
                    _dialog.Add(ghost);
                }
                var local = _dialog.WorldToLocal(e.position);
                ghost.style.left = local.x + 10;
                ghost.style.top = local.y + 10;
                int target = Over(e.position);
                for (int i=0; i<slots.Length; i++) slots[i].EnableInClassList("drop",i==target);
            });
            card.RegisterCallback<PointerUpEvent>(e =>
            {
                if (captured != e.pointerId) return;
                e.StopImmediatePropagation();
                int target = Over(e.position);
                bool click = ghost == null && card.worldBound.Contains(e.position);
                Release();
                card.ReleasePointer(e.pointerId);
                if (click || target >= 0) place(target);
            }, TrickleDown.TrickleDown);
            card.RegisterCallback<PointerCaptureOutEvent>(e => { if (captured == e.pointerId) Release(); });
        }
    }
}
