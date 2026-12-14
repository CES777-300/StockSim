using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace StockSim.Unity
{
    public sealed class StartMenuView
    {
        public const string AboutText = "五个虚构交易所：东方、新大陆、香江、加密、大宗。各所规则不同，行情互不相通。";

        readonly VisualElement _aboutPanel;
        readonly Button _continue;

        public event Action NewGame;
        public event Action ContinueGame;
        public event Action About;

        public StartMenuView(VisualElement root)
        {
            if (root == null)
                throw new ArgumentNullException(nameof(root));

            root.style.flexGrow = 1;
            root.style.backgroundColor = Rgb(0x0b, 0x0e, 0x13);
            Font face = Resources.Load<Font>("NotoSansSC-Regular");
            if (face != null)
                root.style.unityFontDefinition = FontDefinition.FromFont(face);

            Button continueButton;
            root.Add(BuildMenu(out continueButton));
            _continue = continueButton;
            _aboutPanel = BuildAbout();
            _aboutPanel.style.display = DisplayStyle.None;
            root.Add(_aboutPanel);
            SetContinueEnabled(SaveGame.Latest() != null);
        }

        public void SetContinueEnabled(bool enabled)
        {
            _continue.SetEnabled(enabled);
            _continue.style.opacity = enabled ? 1f : 0.45f;
        }

        VisualElement BuildMenu(out Button continueButton)
        {
            var menu = new VisualElement { name = "start-menu" };
            menu.style.flexGrow = 1;
            menu.style.alignItems = Align.Center;
            menu.style.justifyContent = Justify.Center;

            var title = new Label("炒股模拟器");
            title.style.fontSize = 40;
            title.style.color = Rgb(0xec, 0xe7, 0xdf);
            title.style.marginBottom = 8;
            title.style.unityTextAlign = TextAnchor.MiddleCenter;
            menu.Add(title);

            Button start = MenuButton("开始", "start", true);
            continueButton = MenuButton("继续", "continue", false);
            Button about = MenuButton("关于", "about", false);
            start.clicked += () => NewGame?.Invoke();
            continueButton.clicked += () => ContinueGame?.Invoke();
            about.clicked += () =>
            {
                _aboutPanel.style.display = DisplayStyle.Flex;
                About?.Invoke();
            };
            menu.Add(start);
            menu.Add(continueButton);
            menu.Add(about);
            return menu;
        }

        VisualElement BuildAbout()
        {
            var overlay = new VisualElement { name = "about-panel" };
            overlay.style.position = Position.Absolute;
            overlay.style.left = 0;
            overlay.style.right = 0;
            overlay.style.top = 0;
            overlay.style.bottom = 0;
            overlay.style.alignItems = Align.Center;
            overlay.style.justifyContent = Justify.Center;
            overlay.style.backgroundColor = new Color(0.027f, 0.027f, 0.027f, 0.72f);

            var dialog = new VisualElement();
            dialog.style.width = 520;
            dialog.style.paddingTop = 24;
            dialog.style.paddingRight = 28;
            dialog.style.paddingBottom = 24;
            dialog.style.paddingLeft = 28;
            dialog.style.backgroundColor = Rgb(0x12, 0x17, 0x1f);
            Frame(dialog, Rgb(0x12, 0x17, 0x1f), Rgb(0xd4, 0xa2, 0x4c));

            var heading = new Label("关于");
            heading.style.fontSize = 13;
            heading.style.color = Rgb(0xd4, 0xa2, 0x4c);
            heading.style.marginBottom = 12;
            dialog.Add(heading);

            var body = new Label(AboutText);
            body.style.whiteSpace = WhiteSpace.Normal;
            body.style.fontSize = 18;
            body.style.color = Rgb(0xec, 0xe7, 0xdf);
            body.style.marginBottom = 20;
            dialog.Add(body);

            Button close = MenuButton("关闭", "about-close", false);
            close.style.marginTop = 0;
            close.clicked += () => _aboutPanel.style.display = DisplayStyle.None;
            dialog.Add(close);
            overlay.Add(dialog);
            return overlay;
        }

        static Button MenuButton(string text, string elementName, bool primary)
        {
            var button = new Button { text = text, name = elementName };
            button.style.width = 280;
            button.style.height = 48;
            button.style.marginTop = 12;
            button.style.fontSize = 18;
            button.style.unityTextAlign = TextAnchor.MiddleCenter;
            Color ink = primary ? Rgb(0xd4, 0xa2, 0x4c) : Rgb(0xec, 0xe7, 0xdf);
            Color border = primary ? Rgb(0xd4, 0xa2, 0x4c) : Rgb(0x2a, 0x33, 0x42);
            button.style.color = ink;
            Frame(button, Rgb(0x23, 0x2b, 0x38), border);
            return button;
        }

        static void Frame(VisualElement element, Color fill, Color border)
        {
            element.style.backgroundColor = fill;
            element.style.borderTopWidth = 1;
            element.style.borderRightWidth = 1;
            element.style.borderBottomWidth = 1;
            element.style.borderLeftWidth = 1;
            element.style.borderTopColor = border;
            element.style.borderRightColor = border;
            element.style.borderBottomColor = border;
            element.style.borderLeftColor = border;
            element.style.borderTopLeftRadius = 6;
            element.style.borderTopRightRadius = 6;
            element.style.borderBottomLeftRadius = 6;
            element.style.borderBottomRightRadius = 6;
        }

        static Color Rgb(byte r, byte g, byte b)
        {
            return new Color32(r, g, b, 255);
        }
    }
}
