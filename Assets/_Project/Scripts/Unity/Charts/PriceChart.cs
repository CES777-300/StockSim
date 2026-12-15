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
    }

    public sealed class PriceChart : VisualElement
    {
        public event Action<string> HoverChanged;

        readonly List<Candle> _candles = new List<Candle>();
        readonly List<ChartMarker> _markers = new List<ChartMarker>();
        readonly List<Rect> _slots = new List<Rect>();
        readonly Label[] _axis = new Label[5];
        readonly Label _lastLabel = new Label();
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
        long _previousCloseUnits;
        long _lastUnits;
        const float AxisWidth = 92f;
        readonly Label[] _times = new Label[5];
        int _hover = -1;

        public PriceChart()
        {
            generateVisualContent += Paint;
            pickingMode = PickingMode.Position;
            RegisterCallback<PointerMoveEvent>(OnMove);
            RegisterCallback<PointerLeaveEvent>(_ => Hover(-1));
            for (int i = 0; i < _times.Length; i++)
            {
                _times[i] = AxisLabel();
                Add(_times[i]);
            }
            RegisterCallback<GeometryChangedEvent>(_ => ScheduleLabels());
            for (int i = 0; i < _axis.Length; i++)
            {
                _axis[i] = AxisLabel();
                Add(_axis[i]);
            }
            _lastLabel.pickingMode = PickingMode.Ignore;
            _lastLabel.style.position = UnityEngine.UIElements.Position.Absolute;
            _lastLabel.style.fontSize = 12;
            Add(_lastLabel);
        }

        public void SetSeries(IReadOnlyList<Candle> candles, IReadOnlyList<ChartMarker> markers, bool minuteMode, long previousCloseUnits, long lastUnits)
        {
            _slots.Clear();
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
            if (_minuteMode != minuteMode) _hover = -1;
            _minuteMode = minuteMode;
            _hasQuote = true;
            _previousCloseUnits = previousCloseUnits;
            _lastUnits = lastUnits;
            ComputeWindow();
            if (_hover < 0 || _hover >= _visible) Hover(-1);
            MarkDirtyRepaint();
            ScheduleLabels();
        }

        public void SetWindow(int capacity, bool showPreviousClose)
        {
            if (capacity < 1)
                capacity = 1;
            _window = capacity;
            _showPreviousClose = showPreviousClose;
            ComputeWindow();
            MarkDirtyRepaint();
            ScheduleLabels();
        }

        void ComputeWindow()
        {
            int capacity = _window < 1 ? 1 : _window;
            int count = _candles.Count;
            _windowStart = count > capacity ? count - capacity : 0;
            _visible = count - _windowStart;
        }

        void OnMove(PointerMoveEvent evt)
        {
            Vector2 local = evt.localPosition;
            for (int i = 0; i < _slots.Count; i++)
            {
                if (!_slots[i].Contains(local))
                    continue;
                if (i >= _visible) break;
                Hover(i);
                Candle candle = _candles[_windowStart + i];
                foreach (ChartMarker marker in _markers)
                {
                    if (marker.Headline != null && marker.Key == (candle.IsDaily ? candle.TradingDayIndex : candle.MinuteOfDay))
                    {
                        HoverChanged?.Invoke("新闻   " + marker.Headline);
                        return;
                    }
                }
                HoverChanged?.Invoke(Describe(candle));
                return;
            }
            Hover(-1);
        }

        static string Describe(Candle candle)
        {
                string when = candle.IsDaily
                    ? ("第 " + (candle.TradingDayIndex + 1) + " 日")
                    : MinuteText(candle.MinuteOfDay);
                return when
                    + "  开 " + candle.Open.ToYuanString()
                    + "  高 " + candle.High.ToYuanString()
                    + "  低 " + candle.Low.ToYuanString()
                    + "  收 " + candle.Close.ToYuanString()
                    + "  量 " + candle.Volume.ToString("N0");
        }

        void Hover(int index)
        {
            _hover = index;
            if (index < 0) HoverChanged?.Invoke(DefaultHover());
            MarkDirtyRepaint();
        }

        string DefaultHover()
        {
            if (_visible > 0) return Describe(_candles[_windowStart + _visible - 1]);
            return "等待首笔行情    /    滚轮缩放    ·    空心圆标记新闻";
        }

        void Paint(MeshGenerationContext ctx)
        {
            _slots.Clear();
            Rect rect = contentRect;
            if (rect.width < 8f || rect.height < 8f)
                return;

            ComputeWindow();
            Plot(rect, out float left, out float right, out float bottom, out float top, out float volBottom);
            float height = PlotHeight(top, bottom);
            float width = Mathf.Max(1f, right - left);
            Range(out long min, out long max);
            var painter = ctx.painter2D;

            painter.strokeColor = new Color(0.145f, 0.204f, 0.302f, 0.65f);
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

            if (_minuteMode && _showPreviousClose && _hasQuote && _previousCloseUnits > 0)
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
                _slots.Add(new Rect(x, rect.yMin, slot, rect.height));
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

            if (BollingerBands)
            {
                const int period = 20;
                int start = Math.Max(_windowStart, period - 1);
                if (start < _candles.Count - 1)
                {
                    var upperPts = new List<Vector2>();
                    var lowerPts = new List<Vector2>();
                    for (int i = start; i < _candles.Count; i++)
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
                    if (start >= _candles.Count - 1) return;
                    painter.lineWidth = 1.7f;
                    painter.strokeColor = stroke;
                    painter.BeginPath();
                    for (int i = start; i < _candles.Count; i++)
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

            for (int i = 0; i < _markers.Count; i++)
            {
                int index = IndexOf(_markers[i].Key);
                if (index < _windowStart)
                    continue;
                float x = left + slot * (index - _windowStart) + slot * 0.5f;
                if (_markers[i].Headline != null)
                {
                    float cy = Y(_candles[index].Close.Units, min, max, bottom, height);
                    Dot(painter, new Vector2(x, cy), 7, Desk.Amber);
                    Dot(painter, new Vector2(x, cy), 3.8f, Desk.Background);
                    continue;
                }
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
                float x = left + slot * (_hover + 0.5f);
                float y = Y(_candles[_windowStart + _hover].Close.Units, min, max, bottom, height);
                painter.strokeColor = new Color(0.56f, 0.78f, 0.96f, 0.55f);
                painter.lineWidth = 1;
                Line(painter, x, top, x, volBottom);
                Line(painter, left, y, right, y);
                Dot(painter, new Vector2(x, y), 4.5f, Desk.Accent);
            }
        }

        static void Dot(Painter2D painter, Vector2 center, float radius, Color color)
        {
            painter.fillColor = color;
            painter.BeginPath();
            painter.Arc(center, radius, Angle.Degrees(0), Angle.Degrees(360));
            painter.Fill();
        }

        void ScheduleLabels()
        {
            if (_labelJob != null)
                _labelJob.Pause();
            _labelJob = schedule.Execute(PlaceLabels);
        }

        void PlaceLabels()
        {
            Rect rect = contentRect;
            if (rect.width < 8f)
                return;
            Plot(rect, out float left, out float right, out float bottom, out float top, out float volBottom);
            for (int i = 0; i < _times.Length; i++)
            {
                int k = Mathf.RoundToInt((_visible - 1) * i / 4f);
                if (_visible == 0 || (_visible < 5 && i > 0))
                {
                    _times[i].text = "";
                    continue;
                }
                var bar = _candles[_windowStart + k];
                _times[i].text = _minuteMode ? MinuteText(bar.MinuteOfDay) : "第 " + (bar.TradingDayIndex + 1) + " 日";
                _times[i].style.top = volBottom + 3;
                _times[i].style.left = Mathf.Max(0f, left + (right - left) * (k + .5f) / _window - (_minuteMode ? 20 : 28));
            }
            float height = PlotHeight(top, bottom);
            Range(out long min, out long max);
            for (int i = 0; i < 5; i++)
            {
                long units = min + (max - min) * i / 4;
                float y = bottom + height * i / 4f;
                _axis[i].style.display = _hasQuote && Mathf.Abs(y - Y(_lastUnits, min, max, bottom, height)) < 19
                    ? DisplayStyle.None : DisplayStyle.Flex;
                _axis[i].text = Money.FromUnits(units).ToYuanString();
                _axis[i].style.left = right + 4f;
                _axis[i].style.top = y - 8f;
            }

            if (_hasQuote)
            {
                float yLast = Y(_lastUnits, min, max, bottom, height);
                _lastLabel.text = Money.FromUnits(_lastUnits).ToYuanString();
                long delta = _lastUnits - _previousCloseUnits;
                _lastLabel.style.color = delta == 0 ? Desk.Background : Color.white;
                _lastLabel.style.backgroundColor = delta == 0 ? Desk.Accent : QuoteColors.ForChange(delta);
                _lastLabel.style.borderTopLeftRadius = _lastLabel.style.borderTopRightRadius =
                    _lastLabel.style.borderBottomLeftRadius = _lastLabel.style.borderBottomRightRadius = 3;
                _lastLabel.style.paddingLeft = _lastLabel.style.paddingRight = 6;
                _lastLabel.style.fontSize = 13;
                _lastLabel.style.left = right + 4f;
                _lastLabel.style.top = yLast - 9f;
                _lastLabel.style.display = DisplayStyle.Flex;
            }
            else
            {
                _lastLabel.style.display = DisplayStyle.None;
            }
        }

        static void Plot(Rect rect, out float left, out float right, out float bottom, out float top, out float volBottom)
        {
            left = rect.xMin + 8f;
            right = rect.xMax - AxisWidth;
            // UI Toolkit y grows downward: the lowest price sits above the volume strip at the bottom.
            bottom = rect.yMax - rect.height * 0.24f;
            top = rect.yMin + 15f;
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
                if (_showPreviousClose && _hasQuote && _previousCloseUnits > 0)
                {
                    if (_previousCloseUnits < min)
                        min = _previousCloseUnits;
                    if (_previousCloseUnits > max)
                        max = _previousCloseUnits;
                }
                if (_hasQuote)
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

        static Label AxisLabel()
        {
            var label = new Label();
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

        int IndexOf(int key)
        {
            for (int i = 0; i < _candles.Count; i++)
            {
                int candleKey = _minuteMode ? _candles[i].MinuteOfDay : _candles[i].TradingDayIndex;
                if (candleKey == key)
                    return i;
            }
            return -1;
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
