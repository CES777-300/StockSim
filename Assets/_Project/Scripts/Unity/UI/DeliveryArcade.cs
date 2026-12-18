using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    /// <summary>
    /// 外卖骑手 2D 跑单小游戏的全屏界面（纯 UI Toolkit + Painter2D 程序化绘制）。
    /// 游戏逻辑全部在 Core 的 <see cref="DeliveryGame"/> 里，这里只负责：
    /// 简报 → 每帧轮询键盘并推进模拟 → HUD/城市绘制 → 结算屏。
    /// 由 MarketSession（有偿执勤）或 FrontDoor（练习模式）创建，宿主每帧调用 <see cref="Tick"/>。
    /// </summary>
    public sealed class DeliveryArcade
    {
        // [任务 11] 低饱和街景与可交互的目标分层，取餐为琥珀旗帜、送达为绿色圆环。
        static readonly Color ToneInk = new Color32(222, 235, 245, 255);
        static readonly Color ToneMuted = new Color32(159, 182, 202, 255);
        static readonly Color ToneBlue = new Color32(110, 209, 247, 255);
        static readonly Color ToneAmber = new Color32(249, 192, 92, 255);
        static readonly Color ToneGreen = new Color32(74, 223, 161, 255);
        static readonly Color ToneRed = new Color32(251, 107, 119, 255);
        static readonly Color ToneAsphalt = new Color32(39, 54, 72, 255);
        static readonly Color ToneAsphaltEdge = new Color32(88, 114, 140, 255);
        static readonly Color ToneLane = new Color32(142, 165, 186, 255);
        static readonly Color[] VehiclePaint = {
            new Color32(198, 132, 94, 255), new Color32(111, 158, 193, 255),
            new Color32(162, 175, 194, 255), new Color32(82, 166, 158, 255),
            new Color32(186, 107, 126, 255)
        };

        const float DefaultWorldWidth = 1280f;
        const float DefaultWorldHeight = 720f;
        const float TopInset = 145f;
        const float BottomInset = 50f;
        const float SideInset = 14f;
        /// <summary>宽屏时右侧订单栏的独立宽度（卡片 326 + 右间距 16 + 少量留白）。</summary>
        const float OrdersGutter = 350f;
        /// <summary>与 Core 的 InteractRadius 一致：取餐/送达都算 34 世界单位内。</summary>
        const float InteractHintRadius = 34f;

        enum ArcadePhase
        {
            Briefing,
            Playing,
            Report,
            Closed
        }

        readonly VisualElement _root;
        readonly bool _paidDuty;
        readonly ulong _seed;

        readonly VisualElement _briefingLayer;
        readonly VisualElement _gameLayer;
        readonly VisualElement _reportLayer;

        readonly VisualElement _stage;
        readonly VisualElement _effects;
        readonly DeliveryCanvas _city;
        readonly DeliveryCanvas _canvas;

        readonly Label _clock;
        readonly VisualElement _shiftFill;
        readonly Label _incomeValue;
        readonly Label _deliveredValue;
        readonly Label _failedValue;
        readonly Label _comboValue;
        readonly VisualElement _staminaFill;
        readonly Label _hintLabel;
        readonly Label _toast;
        VisualElement _bottomHint;
        readonly VisualElement _ordersRoot;
        readonly OrderCardView[] _cards = new OrderCardView[2];

        readonly Label _gradeValue;
        readonly Label _scoreValue;
        readonly Label _reportDelivered;
        readonly Label _reportFailed;
        readonly Label _reportCombo;
        readonly Label _reportIncome;
        readonly Label _reportSummary;
        readonly Label _reportText;

        readonly List<FloatText> _floats = new List<FloatText>();

        readonly DeliveryRoute _route = new DeliveryRoute();
        readonly Label _routeTitle = Text("", "arcade-route");
        readonly Label _challenge = Text("", "arcade-goal");
        DeliveryOrder _tracked;
        bool _paused;
        int _cleanAt, _previousFailed;
        int _cleanStreak;
        int _bestClean;
        DeliveryGame _game;
        ArcadePhase _phase = ArcadePhase.Briefing;
        bool _open = true;
        bool _settledFired;
        bool _paintWarned;
        float _pulse;
        float _toastLife;
        string _lastToast = "";
        string _reportMessage = "";

        /// <summary>Root 从宿主树上移除时触发（Close 调用一次）。</summary>
        public event Action Closed;

        /// <summary>班次结束（跑完或提前收工）时同步触发一次；宿主应在事件里立刻发 ShiftCommand。</summary>
        public event Action<DeliveryResult> Settled;

        public DeliveryArcade(VisualElement host, bool paidDuty, ulong seed)
        {
            _paidDuty = paidDuty;
            _seed = seed;

            _root = new VisualElement();
            _root.AddToClassList("arcade-root");
            StyleSheet sheet = Resources.Load<StyleSheet>("Delivery");
            if (sheet != null)
                _root.styleSheets.Add(sheet);
            _root.pickingMode = PickingMode.Position;
            _root.style.position = UnityEngine.UIElements.Position.Absolute;
            _root.style.left = 0;
            _root.style.right = 0;
            _root.style.top = 0;
            _root.style.bottom = 0;

            _briefingLayer = BuildBriefing();
            _root.Add(_briefingLayer);

            _city = new DeliveryCanvas(this);
            _gameLayer = BuildGame(out _stage, out _effects, out _canvas, out _clock, out _shiftFill,
                out _incomeValue, out _deliveredValue, out _failedValue, out _comboValue,
                out _staminaFill, out _hintLabel, out _toast, out _ordersRoot);
            _root.Add(_gameLayer);

            _reportLayer = BuildReport(out _gradeValue, out _scoreValue, out _reportDelivered,
                out _reportFailed, out _reportCombo, out _reportIncome, out _reportSummary, out _reportText);
            _root.Add(_reportLayer);

            _gameLayer.style.display = DisplayStyle.None;
            _reportLayer.style.display = DisplayStyle.None;
            _briefingLayer.style.display = DisplayStyle.Flex;

            if (host != null)
                host.Add(_root);
            else
                _open = false;
        }

        // ------------------------------------------------------------------ 对外契约

        public VisualElement Root => _root;

        /// <summary>开始后非 null；测试/渲染用。</summary>
        public DeliveryGame Game => _game;

        /// <summary>Root 仍在宿主树里。</summary>
        public bool Open => _open && _root.parent != null;

        public bool Playing => _phase == ArcadePhase.Playing;

        /// <summary>宿主每帧调用：简报/结算状态不推进模拟。</summary>
        public void Tick(float deltaTime)
        {
            if (!_open || _phase == ArcadePhase.Closed)
                return;

            if (_phase == ArcadePhase.Briefing)
            {
                if (EscapePressed())
                    Close();
                return;
            }

            if (_phase == ArcadePhase.Report)
            {
                if (EscapePressed())
                    Close();
                return;
            }

            if (_game == null)
                return;

            bool escape;
            DeliveryInput input = ReadInput(out escape);
            if (escape)
            {
                FinishShiftNow();
                return;
            }

            if (Input.GetKeyDown(KeyCode.P)) TogglePause();
            if (_paused) return;
            if (Input.GetKeyDown(KeyCode.Tab)) SwitchRoute();
            input.Brake = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            AdvancePlaying(deltaTime, input);
        }

        /// <summary>
        /// 测试用：用给定输入推进一帧（语义与 Tick 的 Playing 分支一致，但不读键盘，
        /// 方便端到端自动化跑单）。简报/结算/关闭状态调用不做事。
        /// </summary>
        public void TickForTest(float deltaTime, DeliveryInput input)
        {
            if (!_open || _phase != ArcadePhase.Playing || _game == null)
                return;
            AdvancePlaying(deltaTime, input);
        }

        void AdvancePlaying(float deltaTime, DeliveryInput input)
        {
            if (_game == null || _paused || _phase != ArcadePhase.Playing)
                return;

            if (float.IsNaN(deltaTime) || deltaTime < 0f)
                deltaTime = 0f;
            // 宿主偶尔会给很大的 delta（卡帧/断点），截断避免穿模。
            if (deltaTime > 0.25f)
                deltaTime = 0.25f;

            long beforeIncome = _game.IncomeUnits;
            int beforeDelivered = _game.Delivered;
            int beforeCombo = _game.Combo;

            _game.Step(deltaTime, input);
            if (_cleanAt != _game.Collisions || _game.FailedCount != _previousFailed)
            {
                if (_game.Collisions > _cleanAt) SoundDesk.PlayAlert();
                _cleanStreak = 0;
                _cleanAt = _game.Collisions;
                _previousFailed = _game.FailedCount;
            }
            if (_game.Delivered > beforeDelivered)
            {
                SoundDesk.PlayDelivery();
                _cleanStreak++;
                _bestClean = Math.Max(_bestClean, _cleanStreak);
                if (_bestClean == 3 && _cleanStreak == 3)
                {
                    SoundDesk.PlayFanfare();
                    ShowToast("达成挑战    连续三单无碰撞");
                }
            }

            _pulse += deltaTime;
            Harvest(beforeDelivered, beforeCombo, beforeIncome);
            UpdateHud();
            UpdateEffects(deltaTime);

            if (_game.Finished)
            {
                EndShift();
                return;
            }

            _canvas.MarkDirtyRepaint();
        }

        /// <summary>宿主回填 ShiftCommand 的结算文案；结算前调用只记录，不抛异常。</summary>
        public void ShowReport(string text)
        {
            _reportMessage = text ?? "";
            if (_reportText != null)
                _reportText.text = ReportMessageText();
        }

        /// <summary>移除 Root 并触发一次 Closed（重复调用安全）。</summary>
        public void Close()
        {
            if (_phase == ArcadePhase.Closed)
                return;
            _phase = ArcadePhase.Closed;
            _open = false;
            if (_root.parent != null)
                _root.RemoveFromHierarchy();
            Action handler = Closed;
            Closed = null;
            if (handler != null)
                handler();
        }

        /// <summary>测试用：无输入推进模拟若干秒。</summary>
        public void FastForwardForTest(float seconds)
        {
            if (_game == null || _phase != ArcadePhase.Playing || float.IsNaN(seconds) || seconds <= 0f)
                return;
            // Advance = 连续固定 1/60 Step；结束后 Step/Advance 都是 no-op。
            _game.Advance(seconds, default(DeliveryInput));
            _pulse += seconds;
            UpdateHud();
            _canvas.MarkDirtyRepaint();
            if (_game.Finished)
                EndShift();
        }

        /// <summary>测试用：立即结束班次并同步结算（同步触发 Settled）。</summary>
        public void FinishShiftForTest()
        {
            if (_game == null || _phase != ArcadePhase.Playing)
                return;
            FinishShiftNow();
        }

        /// <summary>测试用：等同点击简报里的「开始跑单」；已在游戏中或已结算时不做事。</summary>
        public void StartShiftForTest()
        {
            if (!_open || _phase != ArcadePhase.Briefing)
                return;
            BeginShift();
        }

        // ------------------------------------------------------------------ 流程

        void BeginShift()
        {
            if (!_open || _phase == ArcadePhase.Playing)
                return;

            _game = new DeliveryGame(_seed);
            _city.MarkDirtyRepaint();
            _paused = false;
            _pauseButton.text = "暂停    P";
            _tracked = null;
            _bestClean = _cleanStreak = _cleanAt = _previousFailed = 0;
            _phase = ArcadePhase.Playing;
            _settledFired = false;
            _reportMessage = "";
            _pulse = 0f;
            _toastLife = 0f;
            _lastToast = "";
            ClearEffects();
            ShowToast(_game.Toast);

            _briefingLayer.style.display = DisplayStyle.None;
            _reportLayer.style.display = DisplayStyle.None;
            _gameLayer.style.display = DisplayStyle.Flex;

            LayoutStage();
            UpdateHud();
            UpdateEffects(0f);
            _canvas.MarkDirtyRepaint();
        }

        /// <summary>提前收工：用零输入把剩余班次推完，让 Core 产出完整 Result，再结算。</summary>
        void FinishShiftNow()
        {
            if (_game == null || _phase != ArcadePhase.Playing)
                return;
            if (!_game.Finished)
            {
                // Core 没有单独的“弃班”入口：把剩余时间一次推完，Finished 时一次性构建 Result。
                _game.Advance(_game.ShiftLeft + 0.1f, default(DeliveryInput));
            }
            EndShift();
        }

        void EndShift()
        {
            if (_phase != ArcadePhase.Playing)
                return;
            _phase = ArcadePhase.Report;

            DeliveryResult result = _game != null && _game.Finished ? _game.Result : null;
            // 先同步通知宿主（宿主会在事件里发 ShiftCommand 并调用 ShowReport）。
            if (!_settledFired && result != null)
            {
                _settledFired = true;
                Action<DeliveryResult> handler = Settled;
                if (handler != null)
                {
                    try
                    {
                        handler(result);
                    }
                    catch (Exception error)
                    {
                        Debug.LogException(error);
                    }
                }
            }

            PresentReport(result);
            _gameLayer.style.display = DisplayStyle.None;
            _reportLayer.style.display = DisplayStyle.Flex;
        }

        void PresentReport(DeliveryResult result)
        {
            if (result != null)
            {
                _gradeValue.text = string.IsNullOrEmpty(result.Grade) ? "—" : result.Grade;
                _scoreValue.text = "得分  " + result.Score + "    /    100";
                _reportDelivered.text = result.Delivered + " 单";
                _reportFailed.text = result.FailedOrders + " 单";
                _reportCombo.text = "x " + result.BestCombo;
                _reportIncome.text = Money.FromUnits(result.IncomeUnits).ToYuanString() + " 元";
                _reportSummary.text = result.Summary + "\n碰撞 " + _game.Collisions + " 次    /    最佳无碰撞连送 " + _bestClean + " 单    /    " +
                    (_bestClean >= 3 ? "挑战达成" : "距离三连送还差 " + (3 - _bestClean) + " 单");
                _reportSummary.style.display = DisplayStyle.Flex;
            }
            else
            {
                _gradeValue.text = "—";
                _scoreValue.text = "得分  —";
                _reportDelivered.text = "—";
                _reportFailed.text = "—";
                _reportCombo.text = "—";
                _reportIncome.text = "—";
                _reportSummary.style.display = DisplayStyle.None;
            }
            _reportText.text = ReportMessageText();
        }

        string ReportMessageText()
        {
            if (!string.IsNullOrEmpty(_reportMessage))
                return _reportMessage;
            // 练习模式没有 host 回填，直接给一句明确的说明。
            return _paidDuty ? "正在结算…" : "练习模式：本局成绩不计入生涯。";
        }

        // ------------------------------------------------------------------ 构建界面

        VisualElement BuildBriefing()
        {
            var layer = Box("arcade-layer");
            var panel = Box("arcade-panel");
            panel.Add(Text(_paidDuty ? "生涯副业  /  外卖骑手" : "小游戏  /  练习模式", "arcade-kicker"));
            panel.Add(Text("外卖骑手 · 跑单", "arcade-title"));
            // [任务 11] 简报中的颜色说明与实际地图一致。
            panel.Add(Text("先到琥珀色旗帜取餐，再送到绿色圆环。班次约两分钟，超时和差评会拉低评分。", "arcade-lead"));

            var keys = Box("arcade-key-row");
            keys.Add(KeyPill("WASD / 方向键", "骑车"));
            keys.Add(KeyPill("Shift", "冲刺（消耗体力）"));
            keys.Add(KeyPill("Ctrl", "刹车"));
            keys.Add(KeyPill("Tab", "换单"));
            keys.Add(KeyPill("P", "暂停"));
            keys.Add(KeyPill("空格 / E", "取餐 / 送达"));
            keys.Add(KeyPill("Esc", "收工"));
            panel.Add(keys);

            panel.Add(Text("点击订单可切换导航。路口提示灯随车流变化，黄灯表示有车接近，红灯表示路口有车。连续三单无碰撞、无超时即可完成挑战。",
                "arcade-lead"));
            panel.Add(Text(_paidDuty ? "本班次一天一次，得分计入满意度与奖金。" : "练习模式：成绩不计入生涯。",
                _paidDuty ? "arcade-note" : "arcade-practice"));

            var actions = Box("arcade-actions");
            actions.Add(Btn("开始跑单", BeginShift, "arcade-btn", "arcade-primary"));
            actions.Add(Btn("返回", Close, "arcade-btn", "arcade-ghost"));
            panel.Add(actions);
            layer.Add(panel);
            return layer;
        }

        VisualElement BuildGame(out VisualElement stage, out VisualElement effects, out DeliveryCanvas canvas,
            out Label clock, out VisualElement shiftFill, out Label income, out Label delivered, out Label failed,
            out Label combo, out VisualElement staminaFill, out Label hint, out Label toast, out VisualElement ordersRoot)
        {
            var layer = Box("arcade-game");

            stage = Box("arcade-stage");
            _city.AddToClassList("arcade-canvas");
            stage.Add(_city);
            canvas = new DeliveryCanvas(this);
            canvas.AddToClassList("arcade-canvas");
            stage.Add(canvas);
            effects = Box("arcade-effects");
            effects.pickingMode = PickingMode.Ignore;
            stage.Add(effects);
            layer.Add(stage);

            // ---- 顶部 HUD
            var hud = Box("arcade-hud");
            var row = Box("arcade-hud-row");
            row.Add(Text("外卖骑手 · 跑单", "arcade-hud-brand"));

            clock = new Label("02:00");
            clock.AddToClassList("arcade-hud-clock");
            row.Add(clock);

            var shift = Box("arcade-shift");
            var track = Box("arcade-track");
            shiftFill = Box("arcade-fill");
            track.Add(shiftFill);
            shift.Add(track);
            row.Add(shift);

            // [任务 11] [任务 03] 收入字段的单位移到标题，数字保持等宽。
            income = new Label("0.00");
            row.Add(Stat("收入（元）", income));
            delivered = new Label("0");
            row.Add(Stat("送达", delivered));
            failed = new Label("0");
            row.Add(Stat("差评", failed));
            combo = new Label("—");
            row.Add(Stat("连击", combo));
            hud.Add(row);

            var sub = Box("arcade-hud-sub");
            var stamina = Box("arcade-stamina");
            stamina.Add(Text("体力", "arcade-stamina-label"));
            var staminaTrack = Box("arcade-stamina-track");
            staminaFill = Box("arcade-stamina-fill");
            staminaTrack.Add(staminaFill);
            stamina.Add(staminaTrack);
            sub.Add(stamina);
            hint = Text("", "arcade-hud-hint");
            sub.Add(hint);
            hud.Add(sub);
            layer.Add(hud);

            // ---- 右侧订单卡片
            ordersRoot = Box("arcade-orders");
            ordersRoot.Add(_routeTitle);
            for (int i = 0; i < _cards.Length; i++)
            {
                _cards[i] = new OrderCardView();
                _cards[i].Root.name = "route-"+i;
                var card = _cards[i];
                card.Root.RegisterCallback<ClickEvent>(_ =>
                {
                    if (_paused || card.Order == null) return;
                    _tracked = card.Order;
                    UpdateHud();
                    _canvas.MarkDirtyRepaint();
                });
                ordersRoot.Add(card.Root);
            }
            ordersRoot.Add(_challenge);
            // [任务 11] 两个次要动作共用一行，保留订单区域高度。
            var controls = Box("arcade-controls");
            controls.Add(Btn("切换路线  Tab", SwitchRoute, "arcade-btn", "arcade-ghost"));
            _pauseButton = Btn("暂停    P", TogglePause, "arcade-btn", "arcade-ghost");
            _pauseButton.name = "pause-delivery";
            controls.Add(_pauseButton);
            ordersRoot.Add(controls);
            layer.Add(ordersRoot);

            // ---- 底部键位提示与收工
            var hintBar = Text("WASD / 方向键 骑车    ·    Shift 加速    ·    Ctrl 刹车    ·    空格 / E 取送    ·    Tab 换单    ·    P 暂停    ·    Esc 收工",
                "arcade-hint");
            hintBar.pickingMode = PickingMode.Ignore;
            _bottomHint = hintBar;
            layer.Add(hintBar);

            var quitWrap = Box("arcade-quit");
            quitWrap.Add(Btn("收工", FinishShiftNow, "arcade-btn", "arcade-quit-btn"));
            layer.Add(quitWrap);

            toast = new Label();
            toast.AddToClassList("arcade-toast");
            toast.pickingMode = PickingMode.Ignore;
            toast.style.opacity = 0f;
            layer.Add(toast);

            layer.RegisterCallback<GeometryChangedEvent>(_ => LayoutStage());
            return layer;
        }

        VisualElement BuildReport(out Label grade, out Label score, out Label delivered, out Label failed,
            out Label combo, out Label income, out Label summary, out Label reportText)
        {
            var layer = Box("arcade-layer");
            var panel = Box("arcade-panel");
            panel.AddToClassList("arcade-report-card");

            panel.Add(Text("班次结算", "arcade-kicker"));
            panel.Add(Text("跑单结束", "arcade-title"));

            var gradeRow = Box("arcade-grade-row");
            grade = new Label("—");
            grade.AddToClassList("arcade-grade");
            gradeRow.Add(grade);
            score = new Label("得分  —");
            score.AddToClassList("arcade-score");
            gradeRow.Add(score);
            panel.Add(gradeRow);

            var grid = Box("arcade-stat-grid");
            delivered = StatValue(grid, "送达单数", "0 单");
            failed = StatValue(grid, "差评", "0 单");
            combo = StatValue(grid, "最高连击", "x 0");
            income = StatValue(grid, "本班收入", "0.00 元");
            panel.Add(grid);

            summary = new Label();
            summary.AddToClassList("arcade-summary");
            panel.Add(summary);

            reportText = new Label("正在结算…");
            reportText.AddToClassList("arcade-report-text");
            panel.Add(reportText);

            var actions = Box("arcade-actions");
            if (!_paidDuty)
                actions.Add(Btn("再来一单", BeginShift, "arcade-btn", "arcade-primary"));
            actions.Add(Btn(_paidDuty ? "返回生涯" : "返回", Close, "arcade-btn",
                _paidDuty ? "arcade-primary" : "arcade-ghost"));
            panel.Add(actions);

            layer.Add(panel);
            return layer;
        }

        void LayoutStage()
        {
            if (_gameLayer == null || _stage == null)
                return;
            Rect host = _gameLayer.contentRect;
            if (host.width < 2f || host.height < 2f)
                return;
            // 宽屏时在右侧留出订单栏 gutter，舞台只占剩余区域并居中，避免取餐/送达点被卡片压住；
            float gutter = Mathf.Min(OrdersGutter, host.width * 0.25f);
            _ordersRoot.style.width = Mathf.Max(180, gutter - 24);
            _ordersRoot.style.top = 126;
            _ordersRoot.EnableInClassList("compact-route", host.height < 945);
            float availW = Mathf.Max(120f, host.width - SideInset * 2f - gutter);
            float availH = Mathf.Max(80f, host.height - TopInset - BottomInset);
            float scale = Mathf.Min(availW / 16f, availH / 9f);
            float width = scale * 16f;
            float height = scale * 9f;
            float left = SideInset + (availW - width) * 0.5f;
            _stage.style.width = width;
            _stage.style.height = height;
            _stage.style.left = left;
            _stage.style.top = TopInset + (availH - height) * 0.5f;

            // toast / 底部键位提示跟舞台同宽同中心，避免被右侧订单栏 gutter 带偏。
            if (_toast != null)
            {
                _toast.style.left = left;
                _toast.style.width = width;
                _toast.style.right = Mathf.Max(0f, host.width - left - width);
            }
            if (_bottomHint != null)
            {
                _bottomHint.style.left = left;
                _bottomHint.style.width = width;
                _bottomHint.style.right = Mathf.Max(0f, host.width - left - width);
            }
        }

        // ------------------------------------------------------------------ HUD 刷新

        Button _pauseButton;

        void TogglePause()
        {
            if (_phase != ArcadePhase.Playing) return;
            _paused = !_paused;
            _pauseButton.text = _paused ? "继续    P" : "暂停    P";
            if (_paused)
            {
                _toast.text = "已暂停    /    按 P 继续";
                _toast.style.opacity = 1f;
            }
            else _toast.style.opacity = 0f;
        }

        void SwitchRoute()
        {
            if (_paused || _game == null || _game.Orders.Count < 2) return;
            DirectionOrder(out var selected, out _);
            foreach (var order in _game.Orders)
                if (order != selected) { _tracked = order; break; }
            UpdateHud();
            _canvas.MarkDirtyRepaint();
        }

        void UpdateHud()
        {
            DeliveryGame game = _game;
            if (game == null)
                return;

            float shiftLeft = game.ShiftLeft;
            float shiftLength = game.ShiftLength > 1f ? game.ShiftLength : 120f;
            float ratio = Mathf.Clamp01(shiftLeft / shiftLength);
            _clock.text = ClockText(shiftLeft);
            _shiftFill.style.width = Length.Percent(ratio * 100f);
            _shiftFill.EnableInClassList("is-warn", ratio <= 0.5f && ratio > 0.2f);
            _shiftFill.EnableInClassList("is-low", ratio <= 0.2f);

            // [任务 11] [任务 03] 量化字段使用等宽数字。
            _incomeValue.text = Money.FromUnits(game.IncomeUnits).ToYuanString();
            _deliveredValue.text = game.Delivered.ToString();
            _failedValue.text = game.FailedCount.ToString();
            _comboValue.text = game.Combo >= 2 ? "x " + game.Combo : "-";
            _comboValue.EnableInClassList("is-amber", game.Combo >= 2);

            DeliveryRider rider = game.Rider;
            float stamina = rider != null ? Ratio01(rider.Stamina) : 0f;
            _staminaFill.style.width = Length.Percent(stamina * 100f);
            _staminaFill.EnableInClassList("is-low", stamina <= 0.25f);

            // 订单卡片：当前引导目标优先（与地图箭头一致），其余最多再显示一单。
            DeliveryOrder primary;
            DirectionOrder(out primary, out bool delivering);
            if (primary != null)
            {
                _route.Update(game.Roads, rider.Position, delivering ? primary.Drop : primary.Pickup);
                var point = delivering ? primary.Drop : primary.Pickup;
                bool arrived = Distance(rider.Position, point) < InteractHintRadius;
                _routeTitle.text = (delivering ? "送往 " + primary.Customer : "取餐 " + primary.Restaurant)
                    + (arrived ? "     已到达" : "     " + Mathf.CeilToInt(_route.Length) + " m");
            }
            _challenge.text = "无碰撞连送    " + _cleanStreak + " / 3" + (_bestClean >= 3 ? "    已达成" : "") +
                "\n最佳连送 " + _bestClean + "    碰撞 " + game.Collisions;
            int slot = 0;
            if (primary != null)
            {
                _cards[slot].Bind(primary, true);
                slot++;
            }
            IReadOnlyList<DeliveryOrder> orders = game.Orders;
            if (orders != null)
            {
                for (int i = 0; i < orders.Count && slot < _cards.Length; i++)
                {
                    DeliveryOrder order = orders[i];
                    if (order == null || order == primary)
                        continue;
                    if (order.Status != DeliveryOrderStatus.Waiting && order.Status != DeliveryOrderStatus.Carrying)
                        continue;
                    _cards[slot].Bind(order, false);
                    slot++;
                }
            }
            for (int i = slot; i < _cards.Length; i++)
                _cards[i].Hide();

            // 交互提示：优先级与 Core 一致——先送手上的单，再取新餐。
            DeliveryOrder actionOrder;
            bool actionCarrying;
            bool inRange;
            if (NearestAction(out actionOrder, out actionCarrying, out inRange))
            {
                string action = actionCarrying ? "空格 送达" : "空格 取餐";
                _hintLabel.text = inRange
                    ? "已到点  ·  " + action
                    : (actionCarrying ? "前往顾客地址" : "前往餐厅取餐");
            }
            else
            {
                _hintLabel.text = "等待新订单";
            }
        }

        /// <summary>按 Core 的交互优先级找最近的取餐/送达点：先送手上的，再取新餐。</summary>
        bool NearestAction(out DeliveryOrder order, out bool carrying, out bool inRange)
        {
            order = null;
            carrying = false;
            inRange = false;
            DeliveryGame game = _game;
            if (game == null || game.Rider == null)
                return false;
            IReadOnlyList<DeliveryOrder> orders = game.Orders;
            if (orders == null)
                return false;
            DeliveryRider rider = game.Rider;
            float limit = InteractHintRadius * InteractHintRadius;
            float best = float.MaxValue;
            for (int i = 0; i < orders.Count; i++)
            {
                DeliveryOrder candidate = orders[i];
                if (candidate == null || candidate.Status != DeliveryOrderStatus.Carrying)
                    continue;
                float squared = DistanceSquared(rider.Position, candidate.Drop);
                if (squared < best)
                {
                    best = squared;
                    order = candidate;
                    carrying = true;
                }
            }
            if (order != null && best < limit)
            {
                inRange = true;
                return true;
            }
            best = float.MaxValue;
            for (int i = 0; i < orders.Count; i++)
            {
                DeliveryOrder candidate = orders[i];
                if (candidate == null || candidate.Status != DeliveryOrderStatus.Waiting)
                    continue;
                float squared = DistanceSquared(rider.Position, candidate.Pickup);
                if (squared < best)
                {
                    best = squared;
                    order = candidate;
                    carrying = false;
                }
            }
            if (order != null && best < limit)
            {
                inRange = true;
                return true;
            }
            return DirectionOrder(out order, out carrying);
        }

        // ------------------------------------------------------------------ 飘字 / Toast

        void Harvest(int beforeDelivered, int beforeCombo, long beforeIncome)
        {
            DeliveryGame game = _game;
            if (game == null)
                return;
            Vector2 at = RiderWorld();
            int gained = game.Delivered - beforeDelivered;
            if (gained > 0)
            {
                SpawnFloat("送达  +" + gained + " 单", at + new Vector2(0f, -18f), ToneGreen);
                long income = game.IncomeUnits - beforeIncome;
                if (income > 0)
                    SpawnFloat("+" + Money.FromUnits(income).ToYuanString() + " 元", at + new Vector2(0f, -42f), ToneAmber);
            }
            if (game.Combo > beforeCombo && game.Combo >= 2)
                SpawnFloat("连击 x " + game.Combo, at + new Vector2(0f, -66f), ToneAmber);

            string toast = game.Toast;
            if (!string.IsNullOrEmpty(toast) && toast != _lastToast)
                ShowToast(toast);
            else if (string.IsNullOrEmpty(toast))
                _lastToast = "";
        }

        void ShowToast(string toast)
        {
            if (_toast == null || string.IsNullOrEmpty(toast))
                return;
            _lastToast = toast;
            _toast.text = toast;
            _toast.style.opacity = 1f;
            _toastLife = 2.4f;
        }

        void SpawnFloat(string text, Vector2 world, Color color)
        {
            var label = new Label(text);
            label.AddToClassList("arcade-float");
            label.pickingMode = PickingMode.Ignore;
            label.style.color = color;
            label.style.translate = new Translate(Length.Percent(-50f), Length.Percent(0f));
            _effects.Add(label);
            var item = new FloatText();
            item.Element = label;
            item.Life = 0f;
            item.Total = 1.5f;
            item.Rise = 34f;
            item.World = world;
            _floats.Add(item);
            UpdateFloat(item);
        }

        void UpdateEffects(float deltaTime)
        {
            if (_toastLife > 0f)
            {
                _toastLife -= deltaTime;
                _toast.style.opacity = _toastLife <= 0f ? 0f : Mathf.Clamp01(_toastLife / 0.6f);
            }
            for (int i = _floats.Count - 1; i >= 0; i--)
            {
                FloatText item = _floats[i];
                item.Life += deltaTime;
                if (item.Life >= item.Total || item.Element.parent == null)
                {
                    if (item.Element.parent != null)
                        item.Element.RemoveFromHierarchy();
                    _floats.RemoveAt(i);
                    continue;
                }
                UpdateFloat(item);
            }
        }

        void UpdateFloat(FloatText item)
        {
            float t = item.Total > 0f ? Mathf.Clamp01(item.Life / item.Total) : 1f;
            Vector2 pos = ToStage(item.World);
            item.Element.style.left = pos.x;
            item.Element.style.top = pos.y - 24f - t * item.Rise;
            item.Element.style.opacity = Mathf.Clamp01(1f - t * t);
        }

        void ClearEffects()
        {
            for (int i = 0; i < _floats.Count; i++)
            {
                if (_floats[i].Element.parent != null)
                    _floats[i].Element.RemoveFromHierarchy();
            }
            _floats.Clear();
            if (_toast != null)
            {
                _toast.text = "";
                _toast.style.opacity = 0f;
            }
            _toastLife = 0f;
            _lastToast = "";
        }

        Vector2 RiderWorld()
        {
            DeliveryGame game = _game;
            if (game == null || game.Rider == null)
                return new Vector2(game != null ? game.WorldWidth * 0.5f : 640f, game != null ? game.WorldHeight * 0.5f : 360f);
            return new Vector2(game.Rider.Position.X, game.Rider.Position.Y);
        }

        // ------------------------------------------------------------------ 键盘

        static DeliveryInput ReadInput(out bool escape)
        {
            escape = false;
            float x = 0f;
            float y = 0f;
            bool boost = false;
            bool interact = false;
            try
            {
                // 轮询而不是事件：面板不抢焦点也能玩；离开游戏状态后不再读取。
                if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) x -= 1f;
                if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) x += 1f;
                if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) y += 1f;
                if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) y -= 1f;
                boost = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                interact = Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.E);
                escape = Input.GetKeyDown(KeyCode.Escape);
            }
            catch (Exception)
            {
                x = 0f;
                y = 0f;
                boost = false;
                interact = false;
                escape = false;
            }
            var move = new Vector2(x, y);
            if (move.sqrMagnitude > 1f)
                move = move.normalized;
            return new DeliveryInput { X = move.x, Y = move.y, Boost = boost, Interact = interact };
        }

        static bool EscapePressed()
        {
            try
            {
                return Input.GetKeyDown(KeyCode.Escape);
            }
            catch (Exception)
            {
                return false;
            }
        }

        // ------------------------------------------------------------------ 世界 → 舞台坐标

        Vector2 ToStage(Vector2 world)
        {
            if (_stage == null)
                return Vector2.zero;
            Rect rect = _stage.contentRect;
            if (rect.width < 2f || rect.height < 2f)
                return Vector2.zero;
            float worldW = _game != null && _game.WorldWidth > 1f ? _game.WorldWidth : DefaultWorldWidth;
            float worldH = _game != null && _game.WorldHeight > 1f ? _game.WorldHeight : DefaultWorldHeight;
            float scale = Mathf.Min(rect.width / worldW, rect.height / worldH);
            float ox = (rect.width - worldW * scale) * 0.5f;
            float oy = (rect.height - worldH * scale) * 0.5f;
            // Core 的世界坐标 Y 轴向上，画到屏幕上要把 Y 翻过来。
            return new Vector2(ox + world.x * scale, oy + (worldH - world.y) * scale);
        }

        static float Distance(DeliveryPoint a, DeliveryPoint b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        static float DistanceSquared(DeliveryPoint a, DeliveryPoint b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            return dx * dx + dy * dy;
        }

        static float Ratio01(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return 0f;
            // 兼容 0..1 与 0..100 两种体力刻度。
            if (value > 1.0001f)
                return Mathf.Clamp01(value / 100f);
            return Mathf.Clamp01(value);
        }

        static string ClockText(float seconds)
        {
            int total = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return (total / 60).ToString("00") + ":" + (total % 60).ToString("00");
        }

        // ------------------------------------------------------------------ 城市绘制（Painter2D）

        void PaintScene(MeshGenerationContext ctx, VisualElement canvas)
        {
            DeliveryGame game = _game;
            if (game == null)
                return;
            Rect rect = canvas.contentRect;
            if (rect.width < 48f || rect.height < 27f)
                return;
            try
            {
                PaintSceneInner(game, ctx, rect, canvas == _city);
            }
            catch (Exception error)
            {
                if (!_paintWarned)
                {
                    _paintWarned = true;
                    Debug.LogWarning("DeliveryArcade 绘制异常：" + error.Message);
                }
            }
        }

        void PaintSceneInner(DeliveryGame game, MeshGenerationContext ctx, Rect rect, bool background)
        {
            float worldW = game.WorldWidth > 1f ? game.WorldWidth : DefaultWorldWidth;
            float worldH = game.WorldHeight > 1f ? game.WorldHeight : DefaultWorldHeight;
            float scale = Mathf.Min(rect.width / worldW, rect.height / worldH);
            float ox = rect.xMin + (rect.width - worldW * scale) * 0.5f;
            float oy = rect.yMin + (rect.height - worldH * scale) * 0.5f;
            Painter2D painter = ctx.painter2D;

            Vector2 M(float x, float y)
            {
                // 世界坐标 Y 向上；屏幕 Y 向下，所以反向映射。
                return new Vector2(ox + x * scale, oy + (worldH - y) * scale);
            }
            float S(float value)
            {
                return value * scale;
            }

            if (!background)
            {
                // [任务 11] 车流灯在游戏暂停时保持原状态，按当前模拟位置绘制。
                DrawTrafficLights(painter, game, M, S);
                DrawCars(painter, game, M, S);
                DrawTargetPath(painter, game, M, S);
                DrawOrderMarkers(painter, game, M, S);
                DrawRider(painter, game, M, S);
                return;
            }

            // [任务 11] 行人通道比柏油路更浅，建筑边沿留出可通行的路面。
            Brush.FillRect(painter, rect.xMin, rect.yMin, rect.width, rect.height, new Color32(16, 24, 35, 255));
            float worldX = ox;
            float worldY = oy;
            float worldPixelW = worldW * scale;
            float worldPixelH = worldH * scale;
            Brush.FillRect(painter, worldX, worldY, worldPixelW, worldPixelH, new Color32(52, 68, 81, 255));

            DrawRoads(painter, game, M, S);
            DrawCrosswalks(painter, game, M, S);
            DrawBlocks(painter, game, M, S);

            // 舞台内框
            Brush.StrokeRect(painter, new Rect(worldX, worldY, worldPixelW, worldPixelH),
                new Color32(55, 75, 94, 230), 1f);
        }

        void DrawRoads(Painter2D painter, DeliveryGame game, Func<float, float, Vector2> map, Func<float, float> size)
        {
            IReadOnlyList<DeliveryRoad> roads = game.Roads;
            if (roads == null)
                return;
            for (int i = 0; i < roads.Count; i++)
            {
                DeliveryRoad road = roads[i];
                if (road == null)
                    continue;
                // map 里 Y 已翻转：取「世界左下角 + 高度」得到屏幕左上角。
                Vector2 at = map(road.X, road.Y + road.H);
                float w = size(road.W);
                float h = size(road.H);
                if (w <= 1f || h <= 1f)
                    continue;
                Brush.FillRect(painter, at.x, at.y, w, h, ToneAsphalt);
                // 车道虚线
                painter.strokeColor = new Color(ToneLane.r, ToneLane.g, ToneLane.b, 0.55f);
                painter.lineWidth = Mathf.Max(1f, size(1.6f));
                if (road.W >= road.H)
                {
                    float centerY = at.y + h * 0.5f;
                    for (float x = at.x + size(12f); x < at.x + w - size(8f); x += size(32f))
                    {
                        float end = Mathf.Min(x + size(14f), at.x + w);
                        painter.BeginPath();
                        painter.MoveTo(new Vector2(x, centerY));
                        painter.LineTo(new Vector2(end, centerY));
                        painter.Stroke();
                    }
                }
                else
                {
                    float centerX = at.x + w * 0.5f;
                    for (float y = at.y + size(12f); y < at.y + h - size(8f); y += size(32f))
                    {
                        float end = Mathf.Min(y + size(14f), at.y + h);
                        painter.BeginPath();
                        painter.MoveTo(new Vector2(centerX, y));
                        painter.LineTo(new Vector2(centerX, end));
                        painter.Stroke();
                    }
                }
                Brush.StrokeRect(painter, new Rect(at.x, at.y, w, h), new Color(ToneAsphaltEdge.r, ToneAsphaltEdge.g, ToneAsphaltEdge.b, 0.5f), 1f);
            }
        }

        static void DrawCrosswalks(Painter2D p, DeliveryGame game, Func<float,float,Vector2> map, Func<float,float> size)
        {
            var paint = new Color(1,1,1,.22f);
            foreach (var x in game.Roads)
            {
                if (x.W > x.H) continue;
                foreach (var y in game.Roads)
                {
                    if (y.H > y.W) continue;
                    var center = map(x.X+x.W/2,y.Y+y.H/2);
                    for (int i = -3; i <= 3; i++)
                        for (int j = -1; j <= 1; j += 2)
                        {
                            Brush.FillRect(p,center.x+size(i*7-2),center.y+size(j*40-5),size(4),size(10),paint);
                            Brush.FillRect(p,center.x+size(j*40-5),center.y+size(i*7-2),size(10),size(4),paint);
                        }
                }
            }
        }

        // [任务 11] 红灯与黄灯反映当前路口的占用与接近状态，不改动车辆的行驶逻辑。
        // 车身长 48 个世界单位，轮廓进入路口即提示占用，黄灯提前半秒亮起。
        static void DrawTrafficLights(Painter2D p, DeliveryGame game, Func<float,float,Vector2> map, Func<float,float> size)
        {
            var roads = game.Roads;
            for (int i = 0; i < roads.Count; i++)
            {
                var x = roads[i];
                if (x.W > x.H) continue;
                for (int j = 0; j < roads.Count; j++)
                {
                    var y = roads[j];
                    if (y.H > y.W) continue;
                    float cx = x.X + x.W * .5f, cy = y.Y + y.H * .5f;
                    int active = 2;
                    for (int k = 0; k < game.Cars.Count; k++)
                    {
                        var car = game.Cars[k];
                        bool vertical = Mathf.Abs(car.Angle) == 90f;
                        float dx = car.Position.X - cx, dy = car.Position.Y - cy;
                        float lateral = vertical ? Mathf.Abs(dx) : Mathf.Abs(dy);
                        if (lateral > (vertical ? x.W : y.H) * .5f) continue;
                        float along = vertical ? dy : dx;
                        float distance = Mathf.Abs(along) - (vertical ? y.H : x.W) * .5f - 24f;
                        if (distance <= 0) { active = 0; break; }
                        bool forward = car.Angle == 0 || car.Angle == 90f;
                        if ((forward ? along < 0 : along > 0) && distance <= car.Speed * .5f) active = 1;
                    }
                    Vector2 anchor = map(cx + x.W * .5f + 10, cy + y.H * .5f + 9);
                    Brush.FillRect(p, anchor.x-size(15), anchor.y-size(6), size(30), size(12), new Color32(10,18,27,255));
                    for (int lens = 0; lens < 3; lens++)
                    {
                        var point = anchor + Vector2.right * size((lens-1)*9);
                        Color color = lens == 0 ? ToneRed : lens == 1 ? ToneAmber : ToneGreen;
                        if (lens == active)
                            Brush.Dot(p, point, size(6), new Color(color.r, color.g, color.b, .20f));
                        Brush.Dot(p, point, size(3.15f), lens == active ? color : ToneAsphaltEdge);
                    }
                }
            }
        }

        // [任务 11] 静态街区只绘制一次。暖色灯箱、窗光和树荫区分店面与住宅。
        static void DrawBlocks(Painter2D p, DeliveryGame game, Func<float, float, Vector2> map, Func<float,float> size)
        {
            static Color Steel(byte r, byte g, byte b) => new Color32(r, g, b, 255);
            for (int i = 0; i < game.Blocks.Count; i++)
            {
                var block = game.Blocks[i];
                Vector2 at = map(block.X, block.Y + block.H);
                float w = size(block.W), h = size(block.H);
                float scale = Mathf.Min(w, h);
                Vector2 At(float x, float y) => at + new Vector2(w * x, h * y);
                void Fill(float x, float y, float width, float height, Color c) =>
                    Brush.FillRect(p, at.x + w*x, at.y + h*y, w*width, h*height, c);
                void Frame(float x, float y, float width, float height, Color c) =>
                    Brush.StrokeRect(p, new Rect(At(x,y),new Vector2(w*width,h*height)),c,size(1.4f));
                void Tree(float x, float y, float r)
                {
                    var c = At(x,y);
                    Brush.Dot(p, c + new Vector2(2,3), r*scale, Steel(9, 13, 20));
                    Brush.Dot(p, c, r*scale, Steel(16, 62, 56));
                    Brush.Dot(p, c - new Vector2(1,2)*scale*r*.13f, r*scale*.78f, Steel(22, 95, 82));
                }
                void Roof(float x,float y,float width,float height)
                {
                    Fill(x+.012f,y+.03f,width,height,Steel(8, 12, 18));
                    Fill(x,y,width,height,Steel(24, 34, 50));
                    Frame(x,y,width,height,Steel(48, 66, 92));
                    Fill(x,y,width,.022f,Steel(83, 129, 155));
                    Fill(x,y+height-.12f,width,.12f,Steel(16, 23, 34));
                    for (int n=0;n<5;n++)
                        Fill(x+width*(.04f+.19f*n),y+height-.087f,width*.114f,.045f,
                            (n+i)%3==0 ? Steel(245, 158, 11) : Steel(38, 52, 74));
                }

                Fill(.012f,.028f,1,1,Steel(6, 9, 14));
                Fill(0,0,1,1,Steel(16, 22, 32));
                Frame(0,0,1,1,Steel(34, 48, 68));
                int kind = i % 8;
                if (kind == 1) // Rooftop basketball court
                {
                    Fill(.07f,.1f,.86f,.8f,Steel(20, 42, 62));
                    Frame(.07f,.1f,.86f,.8f,Steel(56, 189, 248));
                    Brush.Line(p,At(.5f,.1f),At(.5f,.9f),Steel(56, 189, 248),size(1.5f));
                    Brush.Ring(p,At(.5f,.5f),.12f*scale,Steel(56, 189, 248),size(1.6f));
                    for (int end=0;end<2;end++)
                    {
                        Frame(.07f+.70f*end,.33f,.16f,.34f,Steel(52, 82, 112));
                        Brush.Ring(p,At(.23f+.54f*end,.5f),.085f*scale,Steel(52, 82, 112),size(1.3f));
                        Fill(.088f+.81f*end,.439f,.014f,.122f,Steel(245, 158, 11));
                    }
                }
                else if (kind == 7) // Transit plaza
                {
                    for (int n=0;n<6;n++)
                    {
                        Tree(.085f+n*.163f,.14f,.073f);
                        Tree(.085f+n*.163f,.85f,.066f);
                    }
                    for (int n=-1;n<=1;n+=2)
                    {
                        Fill(.46f+n*.33f,.37f,.08f,.035f,Steel(64, 90, 124));
                        Fill(.46f+n*.33f,.59f,.08f,.035f,Steel(64, 90, 124));
                    }
                    Brush.Ring(p,At(.5f,.5f),scale*.215f,Steel(36, 54, 78),size(4));
                    Brush.Dot(p,At(.5f,.5f),scale*.17f,Steel(26, 40, 60));
                    Brush.Ring(p,At(.5f,.5f),scale*.086f,Steel(56, 189, 248),size(1.8f));
                    Brush.Dot(p,At(.5f,.5f),scale*.03f,Steel(125, 211, 252));
                }
                else if (kind == 3 || kind == 6) // Storefronts and striped awnings
                {
                    // [任务 11] 两种遮阳篷与店门的暖色照明。
                    for(int shop=0;shop<2;shop++)
                    {
                        float x = .05f + .47f*shop;
                        Roof(x,.08f,.42f,.64f);
                        Color awning = shop == 0 ? Steel(176, 97, 84) : Steel(53, 135, 152);
                        for(int stripe=0;stripe<9;stripe++)
                            Fill(x+stripe*.046f,.5f,.046f,.106f, stripe%2==0 ? awning : Steel(44, 57, 75));
                        Fill(x+.245f,.185f,.124f,.135f,awning);
                        Fill(x+.257f,.222f,.094f,.045f,Steel(231, 187, 125));
                        Brush.Dot(p, At(x+.27f,.71f), scale*.16f, new Color32(255, 182, 80, 33));
                        Brush.Dot(p, At(x+.27f,.71f), scale*.038f, Steel(239, 184, 113));
                        Frame(x+.042f,.15f,.19f,.242f,Steel(48, 68, 96));
                        Brush.Ring(p,At(x+.137f,.271f),scale*.063f,Steel(56, 189, 248),size(2));
                    }
                    for(int n=0;n<5;n++) Tree(.09f+.205f*n,.87f,.065f);
                }
                else if (block.Kind == 1 || kind == 5) // Parking deck
                {
                    for (int n=1;n<7;n++)
                    {
                        float x = n / 7f;
                        Fill(x,.09f,.007f,.24f,Steel(46, 64, 88));
                        Fill(x,.67f,.007f,.24f,Steel(46, 64, 88));
                        if (n%3==0) Fill(x-.098f,.09f,.06f,.20f,Steel(56, 189, 248));
                        if (n%3==1) Fill(x-.098f,.7f,.06f,.20f,Steel(71, 85, 105));
                    }
                    Brush.Line(p,At(.38f,.5f),At(.61f,.5f),Steel(56, 189, 248),size(2));
                    Brush.Triangle(p,At(.63f,.5f),Vector2.right,size(9),Steel(56, 189, 248));
                }
                else // Apartment blocks, skylights and rooftop solar arrays
                {
                    Roof(.055f,.08f,.89f,.365f);
                    Roof(.055f,.54f,.66f,.37f);
                    for (int n=0;n<7;n++)
                        Fill(.116f+n*.107f,.14f,.077f,.127f, (n+i)%4==1 ? Steel(245, 158, 11) : Steel(34, 52, 78));
                    for(int n=0;n<3;n++) Frame(.11f+n*.191f,.595f,.145f,.13f,Steel(56, 189, 248));
                    Tree(.843f,.622f,.077f);
                    Tree(.843f,.82f,.072f);
                }
            }
        }

        void DrawCars(Painter2D painter, DeliveryGame game, Func<float, float, Vector2> map, Func<float, float> size)
        {
            IReadOnlyList<DeliveryCar> cars = game.Cars;
            if (cars == null)
                return;
            for (int i = 0; i < cars.Count; i++)
            {
                DeliveryCar car = cars[i];
                if (car == null)
                    continue;
                // Angle 是「度」：0°=+X，90°=+Y（世界向上），屏幕 Y 向下所以要取负。
                float radians = car.Angle * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(radians), -Mathf.Sin(radians));
                Vector2 side = new Vector2(-dir.y, dir.x);
                Vector2 center = map(car.Position.X, car.Position.Y);
                // [任务 11] 与模拟的 48 × 24 车身一致，前后灯区分来向。
                float halfLength = Mathf.Max(4f, size(24f));
                float halfWidth = Mathf.Max(2.5f, size(12f));

                Brush.FillPoly(painter,
                    center + dir * halfLength + side * halfWidth,
                    center - dir * halfLength + side * halfWidth,
                    center - dir * halfLength - side * halfWidth,
                    center + dir * halfLength - side * halfWidth,
                    VehiclePaint[i % VehiclePaint.Length]);

                // 挡风玻璃
                Vector2 ws = center + dir * size(9f);
                Brush.FillPoly(painter,
                    ws + dir * size(3f) + side * halfWidth * 0.82f,
                    ws + dir * size(3f) - side * halfWidth * 0.82f,
                    ws - dir * size(4f) - side * halfWidth * 0.82f,
                    ws - dir * size(4f) + side * halfWidth * 0.82f,
                    new Color32(30, 54, 75, 255));
                var rear = center - dir * size(12f);
                Brush.Line(painter, rear - side * size(9), rear + side * size(9), new Color32(43, 66, 86, 255), size(6));

                Vector2 tail = center - dir * size(22);
                Brush.Dot(painter, tail - side * size(8), size(2.4f), ToneRed);
                Brush.Dot(painter, tail + side * size(8), size(2.4f), ToneRed);
                // 车灯
                Vector2 front = center + dir * halfLength;
                Brush.FillPoly(painter, front - side * size(9), front + side * size(9),
                    front + dir * size(22) + side * size(15), front + dir * size(22) - side * size(15),
                    new Color32(251, 203, 135, 25));
                Brush.Dot(painter, front + side * halfWidth * 0.6f, Mathf.Max(1.2f, size(1.6f)),
                    new Color(ToneAmber.r, ToneAmber.g, ToneAmber.b, 0.9f));
                Brush.Dot(painter, front - side * halfWidth * 0.6f, Mathf.Max(1.2f, size(1.6f)),
                    new Color(ToneAmber.r, ToneAmber.g, ToneAmber.b, 0.9f));
            }
        }

        void DrawOrderMarkers(Painter2D painter, DeliveryGame game, Func<float, float, Vector2> map, Func<float, float> size)
        {
            IReadOnlyList<DeliveryOrder> orders = game.Orders;
            if (orders == null)
                return;
            DeliveryOrder primaryOrder;
            DirectionOrder(out primaryOrder, out _);
            float pulse = Mathf.Sin(_pulse * 4f) * 0.5f + 0.5f;
            for (int i = 0; i < orders.Count; i++)
            {
                DeliveryOrder order = orders[i];
                if (order == null)
                    continue;
                if (order.Status == DeliveryOrderStatus.Done || order.Status == DeliveryOrderStatus.Failed)
                    continue;
                bool carrying = order.Status == DeliveryOrderStatus.Carrying;
                bool isTarget = order == primaryOrder;

                // 取餐点使用旗帜，送达点使用圆环。
                if (!carrying)
                {
                    Vector2 pickup = map(order.Pickup.X, order.Pickup.Y);
                    DrawFlag(painter, pickup, size(1f), isTarget ? 1f : 0.65f);
                }


                Vector2 drop = map(order.Drop.X, order.Drop.Y);
                float alpha = carrying ? 0.95f : 0.4f;
                Color ringColor = new Color(ToneGreen.r, ToneGreen.g, ToneGreen.b, alpha);
                float radius = Mathf.Max(4f, size(carrying ? 17f : 13f));
                Brush.Ring(painter, drop, radius, ringColor, Mathf.Max(1.6f, size(carrying ? 2.6f : 1.8f)));
                if (carrying)
                {
                    Brush.Dot(painter, drop, Mathf.Max(2f, size(3f)), new Color(ToneGreen.r, ToneGreen.g, ToneGreen.b, 0.8f));
                    Brush.Ring(painter, drop, radius + size(4f) + pulse * size(3f),
                        new Color(ToneGreen.r, ToneGreen.g, ToneGreen.b, 0.22f + 0.18f * pulse), Mathf.Max(1f, size(1.2f)));
                }
            }
        }

        void DrawTargetPath(Painter2D painter, DeliveryGame game, Func<float, float, Vector2> map, Func<float, float> size)
        {
            DeliveryOrder target;
            bool carrying;
            if (!DirectionOrder(out target, out carrying) || game.Rider == null)
                return;
            DeliveryRider rider = game.Rider;
            DeliveryPoint point = carrying ? target.Drop : target.Pickup;
            Vector2 to = map(point.X, point.Y);
            float distance = Distance(rider.Position, point);
            // [任务 11] 路线颜色区分取餐和送达阶段。
            Color tone = carrying ? ToneGreen : ToneBlue;
            for (int i = 1; i < _route.Nodes.Count; i++)
            {
                var a = _route.Nodes[i-1];
                var b = _route.Nodes[i];
                var first = map(a.X,a.Y);
                var last = map(b.X,b.Y);
                Vector2 delta = last - first;
                if (delta.sqrMagnitude < 1) continue;
                Brush.Line(painter, first, last, new Color(0,0,0,.72f), size(6f));
                Brush.Line(painter, first, last, new Color(tone.r, tone.g, tone.b, .85f), size(2.6f));
                var unit = delta.normalized;
                float hop = Mathf.Max(8, size(82));
                for (float t = (_pulse * size(68)) % hop; t < delta.magnitude; t += hop)
                    Brush.Triangle(painter, first + unit * t, unit, size(6), Color.white);
            }

            // 交互范围提示：半径与 Core 的 InteractRadius 相同。
            bool near = distance <= InteractHintRadius;
            float ringRadius = Mathf.Max(5f, size(InteractHintRadius)) + (near ? Mathf.Sin(_pulse * 6f) * size(2.5f) : 0f);
            Brush.Ring(painter, to, ringRadius, new Color(tone.r, tone.g, tone.b, near ? 0.85f : 0.28f),
                Mathf.Max(1.2f, size(near ? 3f : 1.6f)));
        }

        /// <summary>
        /// 地图上引导玩家去的那一单：优先玩家指定的导航单，其次手上还没送的单（和 Core 的交互优先级一致），
        /// 没有在送的单再指向剩余时间最短的等待单。
        /// </summary>
        bool DirectionOrder(out DeliveryOrder order, out bool carrying)
        {
            order = null;
            carrying = false;
            DeliveryGame game = _game;
            if (game == null)
                return false;
            IReadOnlyList<DeliveryOrder> orders = game.Orders;
            if (_tracked != null && (_tracked.Status == DeliveryOrderStatus.Carrying || _tracked.Status == DeliveryOrderStatus.Waiting))
            {
                order = _tracked;
                carrying = order.Status == DeliveryOrderStatus.Carrying;
                return true;
            }
            if (orders != null)
            {
                for (int i = 0; i < orders.Count; i++)
                {
                    DeliveryOrder candidate = orders[i];
                    if (candidate == null || candidate.Status != DeliveryOrderStatus.Carrying)
                        continue;
                    if (order == null || candidate.Remaining < order.Remaining)
                    {
                        order = candidate;
                        carrying = true;
                    }
                }
            }
            if (order != null)
                return true;
            order = game.Target;
            carrying = false;
            return order != null;
        }

        void DrawRider(Painter2D painter, DeliveryGame game, Func<float, float, Vector2> map, Func<float, float> size)
        {
            DeliveryRider rider = game.Rider;
            if (rider == null)
                return;
            Vector2 center = map(rider.Position.X, rider.Position.Y);
            // Heading 是弧度（Core 用 Atan2(y,x)），0=+X，π/2=+Y（世界向上）；屏幕 Y 向下取负。
            float radians = rider.Heading;
            Vector2 dir = new Vector2(Mathf.Cos(radians), -Mathf.Sin(radians));
            if (dir.sqrMagnitude < 0.0001f)
                dir = new Vector2(1f, 0f);
            dir = dir.normalized;
            Vector2 side = new Vector2(-dir.y, dir.x);
            bool stunned = rider.Stun > 0f;
            float breath = Mathf.Sin(_pulse * 3.4f) * 0.5f + 0.5f;

            void Body(float halfLength, float halfWidth, Color color)
            {
                Brush.FillPoly(painter,
                    center + dir * halfLength + side * halfWidth,
                    center - dir * halfLength + side * halfWidth,
                    center - dir * halfLength - side * halfWidth,
                    center + dir * halfLength - side * halfWidth,
                    color);
            }

            // 世界缩放后骑手只有 ~9px，这里整体按约 1.3 倍画（碰撞仍按 Core 的半径）。
            float glowRadius = Mathf.Max(9f, size(19f));
            // 自身标记：轻微脉冲圆环
            Brush.Ring(painter, center, glowRadius + size(3f) + size(2.5f) * breath,
                new Color(ToneBlue.r, ToneBlue.g, ToneBlue.b, 0.14f + 0.12f * breath), Mathf.Max(1f, size(1.6f)));
            // 外发光
            Brush.Dot(painter, center, Mathf.Max(7f, size(15f)), new Color(ToneBlue.r, ToneBlue.g, ToneBlue.b, 0.18f));
            // 影子
            Brush.Dot(painter, center + new Vector2(0f, size(3f)), Mathf.Max(5f, size(14f)),
                new Color(0f, 0f, 0f, 0.34f));

            // 冲刺拖尾（Core 的 Rider.Boost 是 0..1 的渐变值）
            if (rider.Boost > 0.4f)
            {
                for (int i = 1; i <= 3; i++)
                {
                    Vector2 trail = center - dir * size(8f) * i;
                    Brush.Dot(painter, trail, Mathf.Max(1.5f, size(10f - i * 2.5f)),
                        new Color(ToneBlue.r, ToneBlue.g, ToneBlue.b, 0.3f - i * 0.07f));
                }
            }

            // 目标方向小箭头：贴在自身标记环外侧，指向当前要去的地方。
            DeliveryOrder targetOrder;
            bool carrying;
            if (DirectionOrder(out targetOrder, out carrying))
            {
                DeliveryPoint point = carrying ? targetOrder.Drop : targetOrder.Pickup;
                Vector2 target = map(point.X, point.Y);
                Vector2 delta = target - center;
                if (delta.sqrMagnitude > 1f)
                {
                    Vector2 unit = delta.normalized;
                    Color tone = carrying ? ToneGreen : ToneAmber;
                    Vector2 tip = center + unit * (glowRadius + size(9f));
                    Brush.Triangle(painter, tip, unit, Mathf.Max(4f, size(8f)),
                        new Color(tone.r, tone.g, tone.b, 0.95f));
                }
            }

            // [任务 11] 骑手保温箱、头盔和车把随方向旋转。
            var black = new Color32(13, 24, 36, 255);
            Body(size(15),size(4),ToneInk);
            Body(size(14),size(3),black);
            Vector2 box = center - dir * size(11);
            Brush.Line(painter,box-side*size(7),box+side*size(7),black,size(11));
            Brush.Line(painter,box-side*size(5.8f),box+side*size(5.8f),ToneBlue,size(8));
            Brush.Line(painter,box-side*size(3),box+side*size(3),ToneInk,size(1.5f));
            Vector2 handle = center + dir * size(10);
            Brush.Line(painter,handle-side*size(9),handle+side*size(9),ToneMuted,size(2.4f));
            for(int sign=-1;sign<=1;sign+=2)
            {
                Vector2 grip = handle + side * size(7)*sign;
                Brush.Line(painter,center + side * size(4)*sign,grip,Color.white,size(3.4f));
                Brush.Dot(painter,grip,size(2.2f),ToneInk);
            }
            Vector2 head = center + dir*size(1.2f);
            Brush.Dot(painter,head,size(7.6f),black);
            Brush.Dot(painter,head,size(6.2f),ToneAmber);
            Vector2 visor = head + dir * size(3.4f);
            Brush.Line(painter,visor - side * size(3.7f),visor + side * size(3.7f),black,size(2));
            Brush.Triangle(painter,center+dir*size(21),dir,size(5),Color.white);

            if (stunned)
            {
                float flash = Mathf.Sin(_pulse * 14f) * 0.5f + 0.5f;
                Brush.Ring(painter, center, Mathf.Max(6f, size(18f)),
                    new Color(ToneRed.r, ToneRed.g, ToneRed.b, 0.45f + 0.4f * flash), Mathf.Max(1.5f, size(2.4f)));
            }
        }

        void DrawFlag(Painter2D painter, Vector2 basePos, float scale, float alpha)
        {
            float poleHeight = Mathf.Max(8f, 26f * scale);
            float poleWidth = Mathf.Max(1.2f, 1.8f * scale);
            Color amber = new Color(ToneAmber.r, ToneAmber.g, ToneAmber.b, 0.95f * alpha);
            Brush.Line(painter, basePos, basePos + new Vector2(0f, -poleHeight), new Color(0.784f, 0.784f, 0.784f, 0.9f * alpha), poleWidth);
            Vector2 top = basePos + new Vector2(0f, -poleHeight);
            Brush.FillPoly(painter,
                top,
                top + new Vector2(14f * scale, 5f * scale),
                top + new Vector2(0f, 10f * scale),
                top + new Vector2(0f, 0f),
                amber);
            Brush.Dot(painter, basePos, Mathf.Max(2.5f, 5f * scale), new Color(ToneAmber.r, ToneAmber.g, ToneAmber.b, alpha));
            Brush.Ring(painter, basePos, Mathf.Max(4f, 9f * scale),
                new Color(ToneAmber.r, ToneAmber.g, ToneAmber.b, 0.28f * alpha), Mathf.Max(1f, 1.4f * scale));
        }

        // ------------------------------------------------------------------ 小工具

        static VisualElement Box(params string[] classes)
        {
            var element = new VisualElement();
            for (int i = 0; i < classes.Length; i++)
                element.AddToClassList(classes[i]);
            return element;
        }

        static Label Text(string text, string css)
        {
            var label = new Label(text);
            if (!string.IsNullOrEmpty(css))
                label.AddToClassList(css);
            return label;
        }

        static Button Btn(string text, Action clicked, params string[] classes)
        {
            var button = new Button(clicked) { text = text };
            for (int i = 0; i < classes.Length; i++)
                button.AddToClassList(classes[i]);
            return button;
        }

        static VisualElement KeyPill(string key, string description)
        {
            var pill = Box("arcade-key");
            pill.Add(Text(key, "arcade-key-cap"));
            pill.Add(Text(description, "arcade-key-desc"));
            return pill;
        }

        static VisualElement Stat(string key, Label value)
        {
            var stat = Box("arcade-hud-stat");
            stat.Add(Text(key, "arcade-hud-k"));
            value.AddToClassList("arcade-hud-v");
            stat.Add(value);
            return stat;
        }

        static Label StatValue(VisualElement grid, string key, string value)
        {
            var row = Box("arcade-stat");
            row.Add(Text(key, "arcade-stat-k"));
            var label = Text(value, "arcade-stat-v");
            row.Add(label);
            grid.Add(row);
            return label;
        }

        // ------------------------------------------------------------------ 内部类型

        /// <summary>Painter2D 绘制城市。挂在 16:9 舞台上，画面比例与世界坐标系统保持一致。</summary>
        sealed class DeliveryCanvas : VisualElement
        {
            readonly DeliveryArcade _owner;

            public DeliveryCanvas(DeliveryArcade owner)
            {
                _owner = owner;
                pickingMode = PickingMode.Ignore;
                generateVisualContent += OnGenerate;
            }

            void OnGenerate(MeshGenerationContext ctx)
            {
                _owner.PaintScene(ctx, this);
            }
        }

        sealed class FloatText
        {
            public Label Element;
            public float Life;
            public float Total;
            public float Rise;
            public Vector2 World;
        }

        /// <summary>右侧订单卡片：取餐/送达标签、店名、菜品、顾客、地址、剩余时间条、配送费。</summary>
        sealed class OrderCardView
        {
            public readonly VisualElement Root;
            public DeliveryOrder Order { get; private set; }
            readonly Label _tag;
            readonly Label _title;
            readonly Label _address;
            readonly VisualElement _timeFill;
            readonly Label _secs;
            readonly Label _fee;
            readonly Label _dishValue;
            readonly Label _customerValue;

            public OrderCardView()
            {
                Root = Box("arcade-order");
                Root.style.display = DisplayStyle.None;

                var head = Box("arcade-order-head");
                _tag = Text("取餐", "arcade-order-tag");
                _title = Text("", "arcade-order-title");
                head.Add(_tag);
                head.Add(_title);
                Root.Add(head);

                VisualElement dishRow = Line("菜品", out Label dishValue);
                _dishValue = dishValue;
                Root.Add(dishRow);

                VisualElement customerRow = Line("顾客", out Label customerValue);
                _customerValue = customerValue;
                Root.Add(customerRow);

                _address = Text("", "arcade-order-addr");
                Root.Add(_address);

                var timeRow = Box("arcade-order-time");
                var track = Box("arcade-order-time-track");
                _timeFill = Box("arcade-order-time-fill");
                track.Add(_timeFill);
                timeRow.Add(track);
                _secs = Text("", "arcade-order-secs");
                timeRow.Add(_secs);
                Root.Add(timeRow);

                var feeRow = Box("arcade-order-line");
                feeRow.Add(Text("配送费", "arcade-order-k"));
                _fee = Text("", "arcade-order-v");
                feeRow.Add(_fee);
                Root.Add(feeRow);
            }

            public void Bind(DeliveryOrder order, bool isTarget)
            {
                if (order == null)
                {
                    Hide();
                    return;
                }
                Root.style.display = DisplayStyle.Flex;
                Order = order;
                Root.EnableInClassList("is-target", isTarget);
                bool carrying = order.Status == DeliveryOrderStatus.Carrying;
                _tag.text = (isTarget ? "导航 · " : "") + (carrying ? "送达" : "取餐");
                _tag.EnableInClassList("is-drop", carrying);
                _title.text = string.IsNullOrEmpty(order.Restaurant) ? "餐厅" : order.Restaurant;
                _dishValue.text = string.IsNullOrEmpty(order.Dish) ? "—" : order.Dish;
                _customerValue.text = string.IsNullOrEmpty(order.Customer) ? "顾客" : order.Customer;
                _address.text = "地址  " + (string.IsNullOrEmpty(order.Address) ? "—" : order.Address);

                float limit = order.Limit > 0.5f ? order.Limit : 1f;
                float remain = Mathf.Clamp(order.Remaining, 0f, limit);
                float ratio = Mathf.Clamp01(remain / limit);
                _timeFill.style.width = Length.Percent(ratio * 100f);
                _timeFill.EnableInClassList("is-warn", ratio <= 0.5f && ratio > 0.22f);
                _timeFill.EnableInClassList("is-low", ratio <= 0.22f);
                _secs.text = Mathf.CeilToInt(remain) + "s";
                _fee.text = Money.FromUnits(order.FeeUnits).ToYuanString() + " 元";
            }

            public void Hide()
            {
                Root.style.display = DisplayStyle.None;
            }

            static VisualElement Line(string key, out Label value)
            {
                var row = Box("arcade-order-line");
                row.Add(Text(key, "arcade-order-k"));
                value = Text("", "arcade-order-v");
                row.Add(value);
                return row;
            }
        }

        /// <summary>Painter2D 基础图元。世界坐标已由调用方换算成像素坐标。</summary>
        static class Brush
        {
            public static void FillRect(Painter2D painter, float x, float y, float w, float h, Color color)
            {
                if (w <= 0f || h <= 0f)
                    return;
                painter.fillColor = color;
                painter.BeginPath();
                painter.MoveTo(new Vector2(x, y));
                painter.LineTo(new Vector2(x, y + h));
                painter.LineTo(new Vector2(x + w, y + h));
                painter.LineTo(new Vector2(x + w, y));
                painter.ClosePath();
                painter.Fill(FillRule.NonZero);
            }

            public static void StrokeRect(Painter2D painter, Rect rect, Color color, float width)
            {
                painter.strokeColor = color;
                painter.lineWidth = Mathf.Max(1f, width);
                painter.BeginPath();
                painter.MoveTo(new Vector2(rect.xMin, rect.yMin));
                painter.LineTo(new Vector2(rect.xMin, rect.yMax));
                painter.LineTo(new Vector2(rect.xMax, rect.yMax));
                painter.LineTo(new Vector2(rect.xMax, rect.yMin));
                painter.ClosePath();
                painter.Stroke();
            }

            public static void Line(Painter2D painter, Vector2 a, Vector2 b, Color color, float width)
            {
                painter.strokeColor = color;
                painter.lineWidth = Mathf.Max(1f, width);
                painter.BeginPath();
                painter.MoveTo(a);
                painter.LineTo(b);
                painter.Stroke();
            }

            public static void Dot(Painter2D painter, Vector2 center, float radius, Color color)
            {
                if (radius <= 0f)
                    return;
                painter.fillColor = color;
                painter.BeginPath();
                painter.Arc(center, radius, Angle.Degrees(0f), Angle.Degrees(360f));
                painter.Fill();
            }

            public static void Ring(Painter2D painter, Vector2 center, float radius, Color color, float width)
            {
                if (radius <= 0f)
                    return;
                painter.strokeColor = color;
                painter.lineWidth = Mathf.Max(1f, width);
                painter.BeginPath();
                painter.Arc(center, radius, Angle.Degrees(0f), Angle.Degrees(360f));
                painter.Stroke();
            }

            public static void DashedLine(Painter2D painter, Vector2 a, Vector2 b, Color color, float width,
                float dash, float gap)
            {
                Vector2 delta = b - a;
                float length = delta.magnitude;
                if (length <= 1f)
                    return;
                Vector2 unit = delta / length;
                painter.strokeColor = color;
                painter.lineWidth = Mathf.Max(1f, width);
                float step = Mathf.Max(1f, dash + gap);
                for (float t = 0f; t < length; t += step)
                {
                    float end = Mathf.Min(t + dash, length);
                    painter.BeginPath();
                    painter.MoveTo(a + unit * t);
                    painter.LineTo(a + unit * end);
                    painter.Stroke();
                }
            }

            public static void Triangle(Painter2D painter, Vector2 tip, Vector2 dir, float size, Color color)
            {
                if (size <= 0f)
                    return;
                Vector2 unit = dir.sqrMagnitude > 0.0001f ? dir.normalized : new Vector2(1f, 0f);
                Vector2 side = new Vector2(-unit.y, unit.x);
                Vector2 back = tip - unit * size;
                painter.fillColor = color;
                painter.BeginPath();
                painter.MoveTo(tip);
                painter.LineTo(back + side * size * 0.62f);
                painter.LineTo(back - side * size * 0.62f);
                painter.ClosePath();
                painter.Fill(FillRule.NonZero);
            }

            public static void FillPoly(Painter2D painter, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
            {
                painter.fillColor = color;
                painter.BeginPath();
                painter.MoveTo(a);
                painter.LineTo(b);
                painter.LineTo(c);
                painter.LineTo(d);
                painter.ClosePath();
                painter.Fill(FillRule.NonZero);
            }
        }
    }
}
