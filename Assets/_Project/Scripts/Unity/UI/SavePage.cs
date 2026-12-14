using System;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    /// <summary>存档页：自动存档 + 三个手动槽，可以存，也可以读回。</summary>
    public sealed class SavePage
    {
        public readonly ScrollView Root = new ScrollView(ScrollViewMode.Vertical);

        public SavePage()
        {
            Desk.Center(Root, 980);
        }

        public void Show(Action<string> onSave, Action<string> onLoad, Action onReturn)
        {
            Root.Clear();
            var card = new VisualElement();
            card.AddToClassList("card");
            card.style.maxWidth = 980;
            var head = new Label("存档");
            head.AddToClassList("card-title");
            card.Add(head);
            card.Add(Note("此页已暂停。换日和退出时自动保存。读取存档会放弃本局未保存的进度。"));
            foreach (string slot in SaveGame.AllSlots())
                card.Add(Row(slot, onSave, onLoad));
            var leave = Btn("保存并返回主菜单", onReturn);
            leave.style.width = 220;
            leave.style.marginTop = 24;
            card.Add(leave);
            Root.Add(card);
        }

        static VisualElement Row(string slot, Action<string> onSave, Action<string> onLoad)
        {
            SaveData save = SaveGame.Read(slot);
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginTop = 10;
            var col = new VisualElement();
            col.style.flexGrow = 1;
            var title = new Label(SaveGame.Label(slot));
            title.AddToClassList("v");
            col.Add(title);
            col.Add(Note(save == null ? "空" : "游戏内 " + save.DateText + " · 总资产 " + save.EquityText + " · " + (save.Sandbox != null ? "沙盒 · " : "") + Difficulty(save.Difficulty) + " · 存于 " + save.SavedAt));
            row.Add(col);

            if (slot != SaveGame.Auto)
                row.Add(save == null ? Btn("存到这里", () => onSave(slot))
                    : Confirm("覆盖存档", "确认覆盖", () => onSave(slot)));
            Button load = Confirm("读取", "确认读取", () => onLoad(slot));
            if (save == null)
            {
                load.SetEnabled(false);
                load.style.opacity = 0.4f;
            }
            row.Add(load);
            return row;
        }

        public static string Difficulty(string id)
        {
            switch (DifficultyPreset.Normalize(id))
            {
                case DifficultyPreset.Casual:
                    return "轻松";
                case DifficultyPreset.Hard:
                    return "严格";
                case DifficultyPreset.Hardcore:
                    return "硬核";
                default:
                    return "标准";
            }
        }

        static Label Note(string text)
        {
            var label = new Label(text);
            label.AddToClassList("k");
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginTop = 4;
            return label;
        }

        static Button Confirm(string label, string prompt, Action action)
        {
            var button = Btn(label, null);
            button.clicked += () =>
            {
                if (button.text == prompt)
                {
                    button.text = label;
                    action();
                    return;
                }
                button.text = prompt;
                button.schedule.Execute(() => button.text = label).StartingIn(3500);
            };
            button.RegisterCallback<BlurEvent>(_ => button.text = label);
            return button;
        }

        static Button Btn(string text, Action onClick)
        {
            var button = new Button { text = text };
            button.AddToClassList("btn");
            button.style.flexGrow = 0;
            button.style.width = 120;
            if (onClick != null)
                button.clicked += onClick;
            return button;
        }
    }
}
