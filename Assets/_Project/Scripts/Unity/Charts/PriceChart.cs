using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    public struct ChartMarker
    {
        public int Key;
        public long PriceUnits;
        public bool Buy;
        public string Headline;
        // [任务 06c] 保留原始报道，避免聚合到同根 K 线的消息跳转到别的文章。
        public NewsEvent Story;
    }

    public sealed class PriceChart : VisualElement
    {
        public event Action<string> HoverChanged;
        // [任务 06b/06c] 图表只负责选择已发布的报道，阅读页由会话打开。
        public event Action<NewsEvent> StoryClicked;

        readonly List<Candle> _candles = new List<Candle>();
        readonly List<ChartMarker> _markers = new List<ChartMarker>();
        // [任务 06c] 只为当前可见窗口定位标记。引线、按钮与十字线使用相同的坐标。
        readonly Dictionary<int, int> _indices = new Dictionary<int, int>();
        readonly List<int> _stories = new List<int>();
        readonly List<NewsPin> _pins = new List<NewsPin>();
        readonly VisualElement _preview = new VisualElement { name = "chart-news-preview", pickingMode = PickingMode.Ignore };
        readonly Label _stamp = new Label { name = "chart-news-stamp", pickingMode = PickingMode.Ignore };
        readonly Label _headline = new Label { name = "chart-news-headline", pickingMode = PickingMode.Ignore };
        int _pinCount;
        int _hotStory = -1;
        const float PinPitch = 28f;
        const float PinHeight = 22f;
        static readonly Color Bulletin = new Color32(128, 200, 237, 255);
        readonly Label[] _axis = new Label[5];
        readonly Label _lastLabel = new Label();
        // [任务 06b] 右轴实时鼠标游标读数标签
        readonly Label _cursorLabel = new Label();
        IVisualElementScheduledItem _labelJob;

        public bool IntradayCandles { get; set; }
        public bool MovingAverages { get; set; }
        public bool BollingerBands { get; set; }
        public long CostBasisUnits { get; set; }
        public long StopLossUnits { get; set; }
        public long TakeProfitUnits { get; set; }
        bool _minuteMode = true;
        bool LineMode => _minuteMode && !IntradayCandles;

        public static string RsiText(IReadOnlyList<Candle> bars, int period = 14)
        {
            if (bars == null || bars.Count <= period) return "—";
            double gains = 0, losses = 0;
            int start = bars.Count - period;
            for (int i = start; i < bars.Count; i++)
            {
                long diff = bars[i].Close.Units - bars[i - 1].Close.Units;
                if (diff > 0) gains += diff;
                else if (diff < 0) losses -= diff;
            }
            if (losses <= 0.0001) return "100.0";
            double rs = gains / losses;
            double rsi = 100.0 - 100.0 / (1.0 + rs);
            return rsi.ToString("0.0");
        }

        static long Average(IReadOnlyList<Candle> bars, int end, int count)
        {
            long sum = 0;
            for (int i = end - count + 1; i <= end; i++) sum += bars[i].Close.Units;
            return (sum + count / 2) / count;
        }

        public static string AverageText(IReadOnlyList<Candle> bars, int count)
        {
            return bars.Count < count ? "—" : Money.FromUnits(Average(bars, bars.Count - 1, count)).ToYuanString();
        }
        bool _hasQuote;
        bool _showPreviousClose = true;
        int _window = 240;
        int _windowStart;
        int _visible;
        // 拖拽回看：0 表示跟踪最新；>0 表示窗口右端回退多少根 K 线。
        int _backOffset;
        bool _dragging;
        float _downX;
        int _downOffset;
        long _previousCloseUnits;
        long _lastUnits;
        const float AxisWidth = 92f;
        readonly Label[] _times = new Label[5];
        int _hover = -1;
        // [任务 06a] [任务 06b] 真实鼠标坐标与日历推算锚点
        Vector2 _pointer = new Vector2(-1, -1);
        float _mouseY => _pointer.y;
        bool _hasRefDate;
        int _refTradingDay;
        CivilDate _refDate;

        public bool Tracking => _backOffset == 0;

        public PriceChart()
        {
            generateVisualContent += Paint;
            pickingMode = PickingMode.Position;
            RegisterCallback<PointerDownEvent>(OnDown);
            RegisterCallback<PointerUpEvent>(OnUp);
            RegisterCallback<PointerMoveEvent>(OnMove);
            // [任务 06b] 缩放、布局变化后按当前鼠标坐标重算所指的 K 线。
            RegisterCallback<PointerLeaveEvent>(_ => LeavePlot());
            RegisterCallback<GeometryChangedEvent>(_ => RefreshWindow());
            // [任务 03] 坐标轴只排 ASCII 数字和符号。混排中文的行情栏继承屏幕字体。
            Font mono = Resources.Load<Font>("TerminalMono");
            for (int i = 0; i < _times.Length; i++)
            {
                _times[i] = AxisLabel(mono, "chart-time-" + i);
                Add(_times[i]);
            }
            for (int i = 0; i < _axis.Length; i++)
            {
                _axis[i] = AxisLabel(mono, "chart-price-" + i);
                Add(_axis[i]);
            }
            if (mono != null)
                _lastLabel.style.unityFontDefinition = _cursorLabel.style.unityFontDefinition = FontDefinition.FromFont(mono);
            _lastLabel.name = "chart-last";
            _cursorLabel.name = "chart-cursor";
            _lastLabel.pickingMode = PickingMode.Ignore;
            _lastLabel.style.position = UnityEngine.UIElements.Position.Absolute;
            _lastLabel.style.fontSize = 12;
            Add(_lastLabel);
            // [任务 06b] 右轴十字光标动态价位气泡
            _cursorLabel.pickingMode = PickingMode.Ignore;
            _cursorLabel.style.position = UnityEngine.UIElements.Position.Absolute;
            _cursorLabel.style.fontSize = 12;
            _cursorLabel.style.color = Color.white;
            _cursorLabel.style.backgroundColor = (Color)new Color32(30, 41, 59, 245);
            _cursorLabel.style.borderTopWidth = _cursorLabel.style.borderBottomWidth =
                _cursorLabel.style.borderLeftWidth = _cursorLabel.style.borderRightWidth = 1;
            _cursorLabel.style.borderTopColor = _cursorLabel.style.borderBottomColor =
                _cursorLabel.style.borderLeftColor = _cursorLabel.style.borderRightColor = Desk.Accent;
            _cursorLabel.style.borderTopLeftRadius = _cursorLabel.style.borderTopRightRadius =
                _cursorLabel.style.borderBottomLeftRadius = _cursorLabel.style.borderBottomRightRadius = 3;
            _cursorLabel.style.paddingLeft = _cursorLabel.style.paddingRight = 6;
            _cursorLabel.style.display = DisplayStyle.None;
            Add(_cursorLabel);
            // [任务 06c] 预览卡独立于 OHLC 行，所有子项都允许鼠标穿透。
            _preview.style.position = UnityEngine.UIElements.Position.Absolute;
            _preview.style.display = DisplayStyle.None;
            _preview.style.backgroundColor = (Color)new Color32(23, 35, 48, 248);
            _preview.style.borderLeftColor = Bulletin;
            _preview.style.borderLeftWidth = 2;
            _preview.style.paddingLeft = _preview.style.paddingRight = 12;
            _preview.style.paddingTop = _preview.style.paddingBottom = 8;
            _preview.style.borderTopRightRadius = _preview.style.borderBottomRightRadius = 6;
            _preview.style.overflow = Overflow.Hidden;
            _stamp.style.color = Bulletin;
            _stamp.style.fontSize = 13;
            _headline.style.fontSize = 15;
            _headline.style.color = Desk.Ink;
            _headline.style.marginTop = 3;
            _headline.style.whiteSpace = WhiteSpace.Normal;
            _preview.Add(_stamp);
            _preview.Add(_headline);
            Add(_preview);
        }

        // [任务 06a] 传入当前交易日历，用于将日 K 横轴格式化为真实公历日期
        public void SetReferenceClock(int tradingDayIndex, CivilDate date)
        {
            if (_hasRefDate && tradingDayIndex == _refTradingDay && date.Equals(_refDate)) return;
            _hasRefDate = true;
            _refTradingDay = tradingDayIndex;
            _refDate = date;
            RefreshPointer();
        }

        public void SetSeries(IReadOnlyList<Candle> candles, IReadOnlyList<ChartMarker> markers, bool minuteMode, long previousCloseUnits, long lastUnits)
        {
            _candles.Clear();
            _markers.Clear();
            if (candles != null)
            {
                for (int i = 0; i < candles.Count; i++)
                    _candles.Add(candles[i]);
            }
            if (markers != null)
            {
                for (int i = 0; i < markers.Count; i++)
                    _markers.Add(markers[i]);
            }
            // [任务 06a] 不沿用另一个周期的偏移或光标读数。
            if (_minuteMode != minuteMode)
            {
                _backOffset = 0;
                _pointer = new Vector2(-1, -1);
            }
            _minuteMode = minuteMode;
            _hasQuote = true;
            _previousCloseUnits = previousCloseUnits;
            _lastUnits = lastUnits;
            RefreshWindow();
        }

        public void SetWindow(int capacity, bool showPreviousClose)
        {
            if (capacity < 1)
                capacity = 1;
            // [任务 06a] 在历史窗口内缩放时保持鼠标下的交易日。
            if (capacity == _window && _showPreviousClose == showPreviousClose) return;
            if (_backOffset > 0 && _hover >= 0)
                _backOffset += Mathf.FloorToInt((_hover + .5f) * capacity / _window) - _hover + _window - capacity;
            _window = capacity;
            _showPreviousClose = showPreviousClose;
            RefreshWindow();
        }

        // [任务 06a/06b] 约束回看范围，历史不足一屏时不再把窗口拖空。
        void RefreshWindow()
        {
            int count = _candles.Count;
            _visible = Math.Min(count, _window);
            _backOffset = Mathf.Clamp(_backOffset, 0, count - _visible);
            _windowStart = count - _visible - _backOffset;
            LayoutMarkers();
            RefreshPointer();
        }

        /// <summary>回到最新一根，恢复实时跟踪。</summary>
        public void ResetPan()
        {
            SetOffset(0);
        }

        /// <summary>平移窗口：正数向历史回看，负数向最新前进；回到 0 自动恢复跟踪。</summary>
        public void Pan(int slots)
        {
            SetOffset(_backOffset + slots);
        }

        void SetOffset(int offset)
        {
            offset = Mathf.Clamp(offset, 0, _candles.Count - _visible);
            if (offset == _backOffset) return;
            _backOffset = offset;
            RefreshWindow();
        }

        float SlotWidth()
        {
            Rect rect = contentRect;
            float width = rect.xMax - AxisWidth - (rect.xMin + 8f);
            return width / (_window < 1 ? 1 : _window);
        }

        void OnDown(PointerDownEvent evt)
        {
            // [任务 06c] 新闻按钮拥有自己的点击手势，不能被图表拖拽夺走指针。
            if (evt.button != 0 || evt.target != this) return;
            _dragging = true;
            _downX = evt.localPosition.x;
            _downOffset = _backOffset;
            this.CapturePointer(evt.pointerId);
            evt.StopPropagation();
        }

        void OnUp(PointerUpEvent evt)
        {
            if (!_dragging) return;
            _dragging = false;
            if (this.HasPointerCapture(evt.pointerId))
                this.ReleasePointer(evt.pointerId);
            _pointer = evt.localPosition;
            RefreshPointer();
        }

        // [任务 06b] 直接从绘图区域计算命中列，不依赖上次重绘时缓存的矩形。
        void OnMove(PointerMoveEvent evt)
        {
            _pointer = evt.localPosition;
            if (_dragging)
            {
                float slot = SlotWidth();
                if (slot > 0.5f)
                    SetOffset(_downOffset + Mathf.RoundToInt((_pointer.x - _downX) / slot));
            }
            else RefreshPointer();
        }

        void LeavePlot()
        {
            _pointer = new Vector2(-1, -1);
            RefreshPointer();
        }

        // [任务 06a] 主图按交易日历标注。夜班纯练习序列没有日期，使用题面编号。
        string Describe(Candle candle)
        {
            string when = _minuteMode ? MinuteText(candle.MinuteOfDay) : FormatTradingDay(candle.TradingDayIndex, true);
            return when
                + "  开 " + candle.Open.ToYuanString()
                + "  高 " + candle.High.ToYuanString()
                + "  低 " + candle.Low.ToYuanString()
                + "  收 " + candle.Close.ToYuanString()
                + "  量 " + candle.Volume.ToString("N0");
        }

        string FormatTradingDay(int dayIndex, bool fullYear)
        {
            if (!_hasRefDate) return "#" + (dayIndex + 1).ToString("00");
            // 与 TradingSession.NextWeekday 一致。先跳过完整五日周，避免每次悬停遍历全部历史。
            int delta = dayIndex - _refTradingDay;
            var d = _refDate;
            if (d.DayOfWeek != DayOfWeek.Saturday && d.DayOfWeek != DayOfWeek.Sunday)
            {
                d = d.AddDays(delta / 5 * 7);
                delta %= 5;
            }
            while (delta > 0)
            {
                d = TradingSession.NextWeekday(d);
                delta--;
            }
            while (delta < 0)
            {
                d = d.AddDays(-1);
                if (d.DayOfWeek != DayOfWeek.Saturday && d.DayOfWeek != DayOfWeek.Sunday) delta++;
            }
            return fullYear ? d.ToString() : d.Month.ToString("00") + "-" + d.Day.ToString("00");
        }

        // [任务 06c] 按钮复用。相邻报道错开显示，密集到超出可用宽度时可点击展开整组。
        sealed class NewsPin
        {
            public readonly Button Button = new Button();
            public int First, End;
            public float X;
        }

        NewsPin CreatePin()
        {
            var pin = new NewsPin();
            var b = pin.Button;
            b.name = "chart-news-pin-" + _pins.Count;
            b.style.position = UnityEngine.UIElements.Position.Absolute;
            b.style.width = PinPitch - 2;
            b.style.height = PinHeight;
            b.style.marginTop = b.style.marginBottom = b.style.marginLeft = b.style.marginRight = 0;
            b.style.paddingTop = b.style.paddingBottom = b.style.paddingLeft = b.style.paddingRight = 0;
            b.style.borderTopWidth = b.style.borderBottomWidth = b.style.borderLeftWidth = b.style.borderRightWidth = 0;
            b.style.fontSize = 13;
            b.style.color = Bulletin;
            b.generateVisualContent += ctx =>
            {
                if (pin.End - pin.First > 1) return;
                var brush = ctx.painter2D;
                // [任务 06c] 报纸图标与折页，不依赖字体中的图标字符。
                brush.strokeColor = Bulletin;
                brush.lineWidth = 1.2f;
                Line(brush, 6, 5, 18, 5);
                Line(brush, 6, 5, 6, 17);
                Line(brush, 6, 17, 20, 17);
                Line(brush, 18, 5, 18, 17);
                Line(brush, 20, 9, 20, 17);
                Line(brush, 9, 9, 15, 9);
                Line(brush, 9, 13, 15, 13);
            };
            b.RegisterCallback<PointerEnterEvent>(_ =>
            {
                _pointer = new Vector2(pin.X, contentRect.yMin + PinHeight * .5f);
                RefreshPointer();
            });
            b.clicked += () => OpenNews(pin);
            _pins.Add(pin);
            Add(b);
            return pin;
        }

        void OpenNews(NewsPin pin)
        {
            if (pin.End > _stories.Count) return;
            if (pin.End - pin.First == 1)
            {
                var article = _markers[_stories[pin.First]].Story;
                if (article != null) StoryClicked?.Invoke(article);
                return;
            }
            Desk.Modal(this, close =>
            {
                var box = Desk.Box("dialog");
                box.style.width = 640;
                box.Add(Desk.Text("选择报道", "headline"));
                var list = new ScrollView();
                list.style.maxHeight = 360;
                box.Add(list);
                for (int i = pin.End - 1; i >= pin.First; i--)
                {
                    var marker = _markers[_stories[i]];
                    var article = marker.Story;
                    if (article == null) continue;
                    var item = Desk.Action(NewsPage.Stamp(article) + "    " + marker.Headline,
                        () => { close(); StoryClicked?.Invoke(article); });
                    item.style.whiteSpace = WhiteSpace.Normal;
                    item.style.unityTextAlign = TextAnchor.MiddleLeft;
                    list.Add(item);
                }
                var back = Desk.Action("返回图表", close);
                back.style.alignSelf = Align.FlexEnd;
                box.Add(back);
                return box;
            });
        }

        // [任务 06a/06c] 按蜡烛实际 key 过滤、排序，回看时右侧未显示的数据不会侵入价格轴。
        void LayoutMarkers()
        {
            _indices.Clear();
            _stories.Clear();
            for (int i = 0; i < _visible; i++)
            {
                var candle = _candles[_windowStart + i];
                _indices[_minuteMode ? candle.MinuteOfDay : candle.TradingDayIndex] = i;
            }
            for (int i = 0; i < _markers.Count; i++)
                if (_markers[i].Headline != null && _indices.ContainsKey(_markers[i].Key)) _stories.Add(i);
            _stories.Sort((a, b) =>
            {
                int time = _markers[a].Key.CompareTo(_markers[b].Key);
                return time == 0 ? a.CompareTo(b) : time;
            });
            var rect = contentRect;
            float left = rect.xMin + 8f, right = rect.xMax - AxisWidth;
            float slot = SlotWidth();
            _pinCount = rect.height >= 140f ? Mathf.Clamp(Mathf.FloorToInt((right - left) / PinPitch), 0, _stories.Count) : 0;
            float next = left + PinPitch / 2;
            for (int i = 0; i < _pinCount; i++)
            {
                var pin = i < _pins.Count ? _pins[i] : CreatePin();
                pin.First = i * _stories.Count / _pinCount;
                pin.End = (i + 1) * _stories.Count / _pinCount;
                int bar = _indices[_markers[_stories[pin.End - 1]].Key];
                float x = left + (bar + .5f) * slot;
                pin.X = Mathf.Clamp(x, next, right - (_pinCount - i - .5f) * PinPitch);
                next = pin.X + PinPitch;
                pin.Button.text = pin.End > pin.First + 1 ? (pin.End - pin.First).ToString() : "";
                pin.Button.style.left = pin.X - (PinPitch - 2) * .5f;
                pin.Button.style.top = rect.yMin + 2;
                pin.Button.style.display = DisplayStyle.Flex;
            }
            for (int i = _pinCount; i < _pins.Count; i++) _pins[i].Button.style.display = DisplayStyle.None;
        }

        // [任务 06b/06c] 十字线和开高低收始终指向同一根 K 线，报道只在独立卡片里显示。
        void RefreshPointer()
        {
            Rect rect = contentRect;
            _hover = _hotStory = -1;
            Plot(rect, out float left, out float right, out float bottom, out float top, out float volBottom);
            if (rect.Contains(_pointer) && _pointer.x >= left && _pointer.x < right && _pointer.y <= volBottom)
            {
                int bar = Mathf.FloorToInt((_pointer.x - left) / SlotWidth());
                if (bar >= 0 && bar < _visible) _hover = bar;
                if (_pointer.y <= rect.yMin + PinHeight + 3)
                {
                    for (int i = 0; i < _pinCount; i++)
                    {
                        var pin = _pins[i];
                        if (Mathf.Abs(_pointer.x - pin.X) > PinPitch * .5f) continue;
                        _hotStory = pin.End - 1;
                        _hover = _indices[_markers[_stories[_hotStory]].Key];
                        break;
                    }
                }
                if (_hotStory < 0 && _hover >= 0)
                {
                    for (int i = _stories.Count - 1; i >= 0; i--)
                        if (_indices[_markers[_stories[i]].Key] == _hover) { _hotStory = i; break; }
                }
            }
            for (int i = 0; i < _pinCount; i++)
            {
                var pin = _pins[i];
                pin.Button.style.backgroundColor = _hotStory >= pin.First && _hotStory < pin.End
                    ? (Color)new Color32(41, 77, 102, 255) : (Color)new Color32(23, 45, 63, 255);
            }
            if (_hotStory >= 0 && right - left >= 280)
            {
                var item = _markers[_stories[_hotStory]];
                var candle = _candles[_windowStart + _hover];
                string time = !_minuteMode ? FormatTradingDay(candle.TradingDayIndex, true) : "";
                if (item.Story != null) time += "  " + MinuteText(item.Story.MinuteOfDay);
                else if (_minuteMode) time = MinuteText(candle.MinuteOfDay);
                _stamp.text = time.Trim() + "    /    " + (item.Story?.Major == true ? "要闻" : "快讯");
                _headline.text = item.Headline;
                // 卡片位于焦点的另一侧，受限于价格区，不覆盖关注的蜡烛、量柱或右轴。
                float width = Mathf.Min(360f, (right - left) * .5f - 8f);
                float focus = left + (_hover + .5f) * SlotWidth();
                _preview.style.width = width;
                _preview.style.maxHeight = Mathf.Max(0, bottom - top - 6);
                _preview.style.left = focus < (left + right) * .5f ? right - width : left;
                _preview.style.top = top + 2;
                _preview.style.display = DisplayStyle.Flex;
            }
            else _preview.style.display = DisplayStyle.None;

            int index = _hover < 0 ? _visible - 1 : _hover;
            string text = _visible == 0 ? "等待首笔行情    /    滚轮缩放    ·    左右拖拽回看" : Describe(_candles[_windowStart + index]);
            if (_hover < 0 && _backOffset > 0) text += "    ·    回看 " + _backOffset + " 根";
            HoverChanged?.Invoke(text);
            MarkDirtyRepaint();
            ScheduleLabels();
        }

        void Paint(MeshGenerationContext ctx)
        {
            Rect rect = contentRect;
            // [任务 06b] 布局切换期间若只剩价轴宽度，等待下一次有效几何尺寸。
            if (rect.width < AxisWidth + 9f || rect.height < 8f)
                return;
            Plot(rect, out float left, out float right, out float bottom, out float top, out float volBottom);
            float height = PlotHeight(top, bottom);
            float width = Mathf.Max(1f, right - left);
            Range(out long min, out long max);
            var painter = ctx.painter2D;

            // [任务 01/06b] 低对比度参考网格。十字线独立使用更亮的蓝灰色。
            painter.strokeColor = new Color32(56, 78, 97, 105);
            painter.lineWidth = 1f;
            for (int g = 0; g < 5; g++)
            {
                float y = bottom + height * g / 4f;
                Line(painter, left, y, right, y);
            }

            for (int i = 1; i < 5; i++)
            {
                float x = left + width * i / 5f;
                Line(painter, x, top, x, volBottom);
            }

            if (_minuteMode && _backOffset == 0 && _showPreviousClose && _hasQuote && _previousCloseUnits > 0)
            {
                float yPrev = Y(_previousCloseUnits, min, max, bottom, height);
                painter.strokeColor = new Color(0.58f, 0.64f, 0.72f, 0.75f);
                painter.lineWidth = 1.2f;
                for (float x = left; x < right; x += 10f)
                    Line(painter, x, yPrev, Mathf.Min(x + 5f, right), yPrev);
            }

            // 持仓成本线 / 止损线 / 止盈线可视化
            void DrawGuideLine(long units, Color col)
            {
                if (units <= 0 || units < min || units > max) return;
                float yGuide = Y(units, min, max, bottom, height);
                painter.strokeColor = col;
                painter.lineWidth = 1.3f;
                for (float x = left; x < right; x += 12f)
                    Line(painter, x, yGuide, Mathf.Min(x + 7f, right), yGuide);
            }
            DrawGuideLine(CostBasisUnits, new Color(0.98f, 0.75f, 0.14f, 0.80f));
            DrawGuideLine(StopLossUnits, new Color(0.96f, 0.34f, 0.42f, 0.88f));
            DrawGuideLine(TakeProfitUnits, new Color(0.13f, 0.83f, 0.52f, 0.88f));

            int capacity = _window < 1 ? 1 : _window;
            float slot = width / capacity;
            if (_visible <= 0)
            {
                if (_hasQuote)
                {
                    float y = Y(_lastUnits, min, max, bottom, height);
                    FillRect(painter, left, y - 1f, 8f, 2f, QuoteColors.ForChange(_lastUnits - _previousCloseUnits));
                }
                return;
            }

            if (LineMode)
            {
                Vector2 Point(int i) => new Vector2(left + slot * (i + 0.5f),
                    Y(_candles[_windowStart + i].Close.Units, min, max, bottom, height));
                Vector2 last = Point(_visible - 1);
                painter.fillColor = new Color(0.22f, 0.74f, 0.97f, 0.14f);
                painter.BeginPath();
                painter.MoveTo(new Vector2(Point(0).x, bottom));
                for (int i = 0; i < _visible; i++) painter.LineTo(Point(i));
                painter.LineTo(new Vector2(last.x, bottom));
                painter.ClosePath();
                painter.Fill();
                painter.strokeColor = Desk.Accent;
                painter.lineWidth = 2.2f;
                painter.BeginPath();
                painter.MoveTo(Point(0));
                for (int i = 1; i < _visible; i++) painter.LineTo(Point(i));
                if (_visible > 1) painter.Stroke();
                Dot(painter, last, 8, new Color(0.22f, 0.74f, 0.97f, 0.28f));
                Dot(painter, last, 4, Desk.Accent);

                // [任务 06b] VWAP 从开盘累计，但只画到窗口末端。
                double cumValue = 0;
                long cumVol = 0;
                painter.strokeColor = new Color(0.96f, 0.62f, 0.04f, 0.85f);
                painter.lineWidth = 1.4f;
                painter.BeginPath();
                bool vwapStarted = false;
                for (int i = 0; i < _windowStart + _visible; i++)
                {
                    Candle bar = _candles[i];
                    long vol = Math.Max(0L, bar.Volume);
                    cumValue += (double)bar.Close.Units * vol;
                    cumVol += vol;
                    if (i < _windowStart || cumVol == 0) continue;
                    long vwapUnits = Math.Max(min, Math.Min(max, (long)(cumValue / cumVol)));
                    var pt = new Vector2(left + slot * (i - _windowStart + 0.5f), Y(vwapUnits, min, max, bottom, height));
                    if (!vwapStarted) { painter.MoveTo(pt); vwapStarted = true; }
                    else painter.LineTo(pt);
                }
                if (vwapStarted && _visible > 1) painter.Stroke();
            }

            long maxVol = 1;
            for (int i = 0; i < _visible; i++)
            {
                if (_candles[_windowStart + i].Volume > maxVol)
                    maxVol = _candles[_windowStart + i].Volume;
            }
            float volHeight = Mathf.Max(1f, volBottom - bottom - 8f);

            for (int i = 0; i < _visible; i++)
            {
                Candle candle = _candles[_windowStart + i];
                float x = left + slot * i;
                Color color = QuoteColors.ForChange(candle.Close.Units - candle.Open.Units);
                float yHigh = Y(candle.High.Units, min, max, bottom, height);
                float yLow = Y(candle.Low.Units, min, max, bottom, height);
                float yOpen = Y(candle.Open.Units, min, max, bottom, height);
                float yClose = Y(candle.Close.Units, min, max, bottom, height);
                float center = x + slot * 0.5f;
                painter.strokeColor = color;
                painter.lineWidth = 1.6f;
                if (!LineMode) Line(painter, center, yLow, center, yHigh);
                float bodyW = Mathf.Clamp(slot * 0.68f, 1f, 36f);
                float bodyBottom = Mathf.Min(yOpen, yClose);
                float bodyTop = Mathf.Max(yOpen, yClose);
                if (Mathf.Abs(bodyTop - bodyBottom) < 1f)
                    bodyTop = bodyBottom + 1f;
                if (!LineMode)
                {
                    FillRect(painter, center - bodyW * 0.5f, bodyBottom, bodyW, bodyTop - bodyBottom, color);
                    const float edge = 1.8f;
                    if (candle.Close.Units > candle.Open.Units && bodyW >= 5 && bodyTop - bodyBottom > 5)
                        FillRect(painter, center - bodyW * 0.5f + edge, bodyBottom + edge,
                            bodyW - 2 * edge, bodyTop - bodyBottom - 2 * edge, Desk.Background);
                }
                float volH = volHeight * (candle.Volume / (float)maxVol);
                Color vol = color;
                vol.a = 0.68f;
                FillRect(painter, center - bodyW * 0.5f, volBottom - Mathf.Max(1f, volH), bodyW, Mathf.Max(1f, volH), vol);
            }

            // [任务 06a/06b] 同一个可见窗口裁切布林带、均线、成交与新闻。
            int windowEnd = _windowStart + _visible;
            if (BollingerBands)
            {
                const int period = 20;
                int start = Math.Max(_windowStart, period - 1);
                if (start < windowEnd - 1)
                {
                    var upperPts = new List<Vector2>();
                    var lowerPts = new List<Vector2>();
                    for (int i = start; i < windowEnd; i++)
                    {
                        long mean = Average(_candles, i, period);
                        double sq = 0;
                        for (int k = i - period + 1; k <= i; k++)
                        {
                            double d = _candles[k].Close.Units - mean;
                            sq += d * d;
                        }
                        long std = (long)Math.Sqrt(sq / period);
                        long up = Math.Max(min, Math.Min(max, mean + std * 2));
                        long lo = Math.Max(min, Math.Min(max, mean - std * 2));
                        float px = left + slot * (i - _windowStart + 0.5f);
                        upperPts.Add(new Vector2(px, Y(up, min, max, bottom, height)));
                        lowerPts.Add(new Vector2(px, Y(lo, min, max, bottom, height)));
                    }
                    painter.fillColor = new Color(0.22f, 0.74f, 0.97f, 0.08f);
                    painter.BeginPath();
                    painter.MoveTo(upperPts[0]);
                    for (int i = 1; i < upperPts.Count; i++) painter.LineTo(upperPts[i]);
                    for (int i = lowerPts.Count - 1; i >= 0; i--) painter.LineTo(lowerPts[i]);
                    painter.ClosePath();
                    painter.Fill();
                    painter.strokeColor = new Color(0.22f, 0.74f, 0.97f, 0.50f);
                    painter.lineWidth = 1.2f;
                    painter.BeginPath();
                    painter.MoveTo(upperPts[0]);
                    for (int i = 1; i < upperPts.Count; i++) painter.LineTo(upperPts[i]);
                    painter.Stroke();
                    painter.BeginPath();
                    painter.MoveTo(lowerPts[0]);
                    for (int i = 1; i < lowerPts.Count; i++) painter.LineTo(lowerPts[i]);
                    painter.Stroke();
                }
            }

            if (MovingAverages)
            {
                void DrawAverage(int count, Color stroke)
                {
                    int start = Math.Max(_windowStart, count-1);
                    if (start >= windowEnd - 1) return;
                    painter.lineWidth = 1.7f;
                    painter.strokeColor = stroke;
                    painter.BeginPath();
                    for (int i = start; i < windowEnd; i++)
                    {
                        long mean = Math.Max(min, Math.Min(max, Average(_candles, i, count)));
                        var point = new Vector2(left + slot * (i - _windowStart + 0.5f), Y(mean, min, max, bottom, height));
                        if (i == start) painter.MoveTo(point);
                        else painter.LineTo(point);
                    }
                    painter.Stroke();
                }
                DrawAverage(5, Desk.Amber);
                DrawAverage(20, Desk.Accent);
                DrawAverage(60, Desk.Violet);
            }

            // [任务 06c] 引线终点保留在蜡烛上影线或分时线之上。错位只发生在图顶标记带。
            for (int i = 0; i < _pinCount; i++)
            {
                var pin = _pins[i];
                for (int j = pin.First; j < pin.End; j++)
                {
                    int bar = _indices[_markers[_stories[j]].Key];
                    float anchor = left + slot * (bar + .5f);
                    var candle = _candles[_windowStart + bar];
                    float stop = Y(LineMode ? candle.Close.Units : candle.High.Units, min, max, bottom, height) - 7;
                    painter.strokeColor = _hotStory == j ? Bulletin : (Color)new Color32(128, 200, 237, 130);
                    painter.lineWidth = 1.2f;
                    Line(painter, pin.X, rect.yMin + PinHeight + 2, anchor, top - 8);
                    for (float y = top - 8; y < stop; y += 7f)
                        Line(painter, anchor, y, anchor, Mathf.Min(y + 3f, stop));
                    Line(painter, Mathf.Max(left, anchor - 3), stop, Mathf.Min(right, anchor + 3), stop);
                }
            }
            for (int i = 0; i < _markers.Count; i++)
            {
                if (_markers[i].Headline != null || !_indices.TryGetValue(_markers[i].Key, out int index)) continue;
                float x = left + slot * (index + .5f);
                float y = Y(_markers[i].PriceUnits, min, max, bottom, height);
                Color mark = _markers[i].Buy ? QuoteColors.Up : QuoteColors.Down;
                painter.fillColor = mark;
                painter.BeginPath();
                if (_markers[i].Buy)
                {
                    painter.MoveTo(new Vector2(x, y + 3f));
                    painter.LineTo(new Vector2(x - 5.5f, y + 12f));
                    painter.LineTo(new Vector2(x + 5.5f, y + 12f));
                }
                else
                {
                    painter.MoveTo(new Vector2(x, y - 3f));
                    painter.LineTo(new Vector2(x - 5.5f, y - 12f));
                    painter.LineTo(new Vector2(x + 5.5f, y - 12f));
                }
                painter.ClosePath();
                painter.Fill();
            }
            if (_hover >= 0 && _hover < _visible)
            {
                // [任务 06b] 真十字光标：横线跟随鼠标真实 Y 位置（在价格区内），并标记收盘点位
                float x = left + slot * (_hover + 0.5f);
                float cy = Y(_candles[_windowStart + _hover].Close.Units, min, max, bottom, height);
                float cursorY = _mouseY >= top && _mouseY <= bottom ? _mouseY : cy;
                painter.strokeColor = new Color(0.56f, 0.78f, 0.96f, 0.50f);
                painter.lineWidth = 1;
                Line(painter, x, top, x, volBottom);
                Line(painter, left, cursorY, right, cursorY);
                if (LineMode) Dot(painter, new Vector2(x, cy), 3f, Bulletin);
            }
        }

        static void Dot(Painter2D painter, Vector2 center, float radius, Color color)
        {
            painter.fillColor = color;
            painter.BeginPath();
            painter.Arc(center, radius, Angle.Degrees(0), Angle.Degrees(360));
            painter.Fill();
        }

        // [任务 03/06b] 同一帧的多次行情与鼠标事件只安排一次标签重排。
        void ScheduleLabels()
        {
            if (_labelJob == null) _labelJob = schedule.Execute(PlaceLabels);
        }

        void PlaceLabels()
        {
            _labelJob = null;
            Rect rect = contentRect;
            if (rect.width < AxisWidth + 9f || rect.height < 8f) return;
            Plot(rect, out float left, out float right, out float bottom, out float top, out float volBottom);
            float slot = SlotWidth();
            // [任务 06a] 以实际可见区宽度限制刻度数，放大到几根线也保留首尾真实日期。
            int labels = Mathf.Min(_times.Length, Mathf.Min(_visible, 1 + Mathf.FloorToInt(slot * (_visible - 1) / 67f)));
            for (int i = 0; i < _times.Length; i++)
            {
                var label = _times[i];
                if (i >= labels)
                {
                    label.text = "";
                    continue;
                }
                int k = labels == 1 ? 0 : Mathf.RoundToInt((_visible - 1) * i / (float)(labels - 1));
                var bar = _candles[_windowStart + k];
                label.text = _minuteMode ? MinuteText(bar.MinuteOfDay) : FormatTradingDay(bar.TradingDayIndex, false);
                label.style.top = volBottom + 4f;
                label.style.left = Mathf.Max(0, left + slot * (k + .5f) - 25);
                label.style.width = 50;
                label.style.unityTextAlign = TextAnchor.MiddleCenter;
            }
            float height = PlotHeight(top, bottom);
            Range(out long min, out long max);
            // [任务 06b] 最新价和游标紧邻时留出一行间距，背景刻度自动让位。
            bool latest = _hasQuote && _backOffset == 0;
            float lastY = latest ? Y(_lastUnits, min, max, bottom, height) : float.NegativeInfinity;
            _lastLabel.style.display = latest ? DisplayStyle.Flex : DisplayStyle.None;
            if (latest)
            {
                _lastLabel.text = Money.FromUnits(_lastUnits).ToYuanString();
                long delta = _lastUnits - _previousCloseUnits;
                _lastLabel.style.color = Desk.Background;
                _lastLabel.style.backgroundColor = delta == 0 ? Bulletin : QuoteColors.ForChange(delta);
                _lastLabel.style.borderTopLeftRadius = _lastLabel.style.borderTopRightRadius =
                    _lastLabel.style.borderBottomLeftRadius = _lastLabel.style.borderBottomRightRadius = 3;
                _lastLabel.style.fontSize = 13;
                PlaceValue(_lastLabel, right, lastY);
            }
            float cursorY = float.NegativeInfinity;
            bool cursor = _hover >= 0 && _hover < _visible && height < -1;
            if (cursor)
            {
                long units = _candles[_windowStart + _hover].Close.Units;
                cursorY = Y(units, min, max, bottom, height);
                if (_mouseY >= top && _mouseY <= bottom)
                {
                    cursorY = _mouseY;
                    units = min + (long)((max - min) * (double)((cursorY - bottom) / height));
                }
                _cursorLabel.text = Money.FromUnits(units).ToYuanString();
                if (Mathf.Abs(cursorY - lastY) < 22)
                {
                    if (_cursorLabel.text == _lastLabel.text) cursor = false;
                    cursorY = lastY + (lastY < (top + bottom) * .5f ? 23 : -23);
                }
                PlaceValue(_cursorLabel, right, cursorY);
            }
            _cursorLabel.style.display = cursor ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _axis.Length; i++)
            {
                long units = min + (max - min) * i / 4;
                float y = bottom + height * i / 4f;
                bool hide = Mathf.Abs(y - lastY) < 21 || (cursor && Mathf.Abs(y - cursorY) < 21)
                    || (height > -100 && i % 2 != 0);
                _axis[i].style.display = hide ? DisplayStyle.None : DisplayStyle.Flex;
                _axis[i].text = Money.FromUnits(units).ToYuanString();
                PlaceValue(_axis[i], right, y);
            }
        }

        // [任务 03] 同一宽度、相同内边距和末位对齐使价格标签共享小数点列。
        static void PlaceValue(Label label, float right, float y)
        {
            label.style.left = right + 4;
            label.style.top = y - 10;
            label.style.height = 20;
            label.style.width = AxisWidth - 8;
            label.style.paddingLeft = label.style.paddingRight = 4;
            label.style.unityTextAlign = TextAnchor.MiddleRight;
            label.style.fontSize = label.text.Length > 9 ? 11 : 13;
        }

        // [任务 06c] 仅在可见区有报道时保留标记带。夜班题目和无报道时维持原图边距。
        void Plot(Rect rect, out float left, out float right, out float bottom, out float top, out float volBottom)
        {
            left = rect.xMin + 8f;
            right = rect.xMax - AxisWidth;
            // UI Toolkit y grows downward: the lowest price sits above the volume strip at the bottom.
            bottom = rect.yMax - rect.height * 0.24f;
            top = rect.yMin + (_pinCount == 0 ? 15f : PinHeight + 18);
            volBottom = rect.yMax - 32f;
        }

        static float PlotHeight(float top, float bottom)
        {
            float height = top - bottom;
            return height > -1f ? -1f : height;
        }

        void Range(out long min, out long max)
        {
            if (_visible > 0)
            {
                min = _candles[_windowStart].Low.Units;
                max = _candles[_windowStart].High.Units;
                for (int i = 1; i < _visible; i++)
                {
                    Candle candle = _candles[_windowStart + i];
                    if (candle.Low.Units < min)
                        min = candle.Low.Units;
                    if (candle.High.Units > max)
                        max = candle.High.Units;
                }
                // 回看历史时不把现价和昨收拉进值域，否则远古窗口会被现价压扁。
                if (_backOffset == 0 && _showPreviousClose && _hasQuote && _previousCloseUnits > 0)
                {
                    if (_previousCloseUnits < min)
                        min = _previousCloseUnits;
                    if (_previousCloseUnits > max)
                        max = _previousCloseUnits;
                }
                if (_backOffset == 0 && _hasQuote)
                {
                    if (_lastUnits < min)
                        min = _lastUnits;
                    if (_lastUnits > max)
                        max = _lastUnits;
                }
            }
            else if (_hasQuote)
            {
                long mid = _lastUnits != 0 ? _lastUnits : _previousCloseUnits;
                long pad = Math.Max(100L, Math.Abs(mid) / 50L);
                min = Math.Min(_previousCloseUnits, _lastUnits) - pad;
                max = Math.Max(_previousCloseUnits, _lastUnits) + pad;
            }
            else
            {
                min = 0;
                max = 100000;
            }
            if (max <= min)
                max = min + 100;
        }

        // [任务 03] 右轴、时间轴使用同一等宽字面，支持放大与夜班共用。
        static Label AxisLabel(Font mono, string id)
        {
            var label = new Label { name = id };
            if (mono != null) label.style.unityFontDefinition = FontDefinition.FromFont(mono);
            label.pickingMode = PickingMode.Ignore;
            label.style.position = UnityEngine.UIElements.Position.Absolute;
            label.style.fontSize = 14;
            label.style.color = Desk.Muted;
            return label;
        }

        static void Line(Painter2D painter, float x0, float y0, float x1, float y1)
        {
            painter.BeginPath();
            painter.MoveTo(new Vector2(x0, y0));
            painter.LineTo(new Vector2(x1, y1));
            painter.Stroke();
        }

        static void FillRect(Painter2D painter, float x, float y, float w, float h, Color color)
        {
            painter.fillColor = color;
            painter.BeginPath();
            painter.MoveTo(new Vector2(x, y));
            painter.LineTo(new Vector2(x, y + h));
            painter.LineTo(new Vector2(x + w, y + h));
            painter.LineTo(new Vector2(x + w, y));
            painter.ClosePath();
            painter.Fill(FillRule.NonZero);
        }

        static float Y(long units, long min, long max, float bottom, float height)
        {
            float t = (units - min) / (float)(max - min);
            return bottom + t * height;
        }

        static string MinuteText(int minute)
        {
            return (minute / 60).ToString("00") + ":" + (minute % 60).ToString("00");
        }
    }
}
