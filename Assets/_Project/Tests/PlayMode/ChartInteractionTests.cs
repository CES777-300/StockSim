using System.Collections;
using NUnit.Framework;
using StockSim.Core;
using StockSim.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace StockSim.Tests
{
    // [任务 03/06a/06b/06c] 验证日期和坐标命中，按钮点击必须经过屏幕拾取。
    public class ChartInteractionTests
    {
        GameObject _host;
        PanelSettings _settings;
        PriceChart _chart;
        Candle[] _bars;
        string _quote;

        [SetUp]
        public void AttachChart()
        {
            _host = new GameObject("ChartInteraction");
            _settings = Object.Instantiate(Resources.Load<PanelSettings>("StockSimPanel"));
            _settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            _settings.screenMatchMode = PanelScreenMatchMode.Expand;
            _settings.referenceResolution = new Vector2Int(1920, 1080);
            var document = _host.AddComponent<UIDocument>();
            document.panelSettings = _settings;
            _chart = new PriceChart();
            _chart.style.width = 800;
            _chart.style.height = 420;
            _chart.HoverChanged += text => _quote = text;
            document.rootVisualElement.Add(_chart);
            _bars = new Candle[7];
            for (int i = 0; i < _bars.Length; i++)
                _bars[i] = new Candle {
                    IsDaily = true, TradingDayIndex = i,
                    Open = Money.FromYuan(10), High = Money.FromYuan(19),
                    Low = Money.FromYuan(9), Close = Money.FromYuan(11 + i), Volume = 5000 + i
                };
            _chart.SetReferenceClock(6, new CivilDate(2026, 5, 11));
            _chart.SetWindow(3, false);
        }

        [TearDown]
        public void DetachChart()
        {
            Object.DestroyImmediate(_host);
            Object.DestroyImmediate(_settings);
        }

        void Move(VisualElement target, Vector2 point)
        {
            using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = point }))
            {
                move.target = target;
                target.SendEvent(move);
            }
        }

        // [任务 06a] 跨周、拖到数据起点和缩小到超出历史长度三种情况。
        [UnityTest]
        public IEnumerator TradingDates_SkipWeekendsAndStayAlignedWhenPannedAndZoomed()
        {
            _chart.SetSeries(_bars, null, false, _bars[5].Close.Units, _bars[6].Close.Units);
            yield return null;
            yield return null;
            string Tick(int n) => _chart.Q<Label>("chart-time-" + n).text;
            Assert.AreEqual("05-07", Tick(0));
            Assert.AreEqual("05-08", Tick(1));
            Assert.AreEqual("05-11", Tick(2));
            _chart.Pan(100);
            yield return null;
            yield return null;
            Assert.IsFalse(_chart.Tracking);
            Assert.AreEqual("05-01", Tick(0));
            Assert.AreEqual("05-05", Tick(2));
            Assert.AreEqual(DisplayStyle.None, _chart.Q("chart-last").style.display.value);
            _chart.SetWindow(9, false);
            yield return null;
            yield return null;
            Assert.IsTrue(_chart.Tracking);
            Assert.AreEqual("05-01", Tick(0));
            Assert.AreEqual("05-11", Tick(4));
        }

        // [任务 06b/06c] 同一根蜡烛的两个报道可分别打开，新闻预览不覆盖 OHLCV。
        [UnityTest]
        public IEnumerator News_TwoArticlesOnOneCandleHaveDistinctHitsAndKeepTheQuote()
        {
            var first = new NewsEvent { TradingDayIndex = 5, MinuteOfDay = 600, Headline = "首份公告" };
            var second = new NewsEvent { TradingDayIndex = 5, MinuteOfDay = 690, Headline = "后续报道" };
            _chart.SetSeries(_bars, new[] {
                new ChartMarker { Key = 5, Story = first, Headline = first.Headline },
                new ChartMarker { Key = 5, Story = second, Headline = second.Headline }
            }, false, _bars[5].Close.Units, _bars[6].Close.Units);
            yield return null;
            yield return null;

            NewsEvent opened = null;
            _chart.StoryClicked += story => opened = story;
            foreach (var story in new[] { first, second })
            {
                var button = _chart.Q<Button>(story == first ? "chart-news-pin-0" : "chart-news-pin-1");
                var center = button.worldBound.center;
                var hit = _chart.panel.Pick(center);
                Assert.AreSame(button, hit);
                Move(hit, center);
                Assert.AreEqual(story.Headline, _chart.Q<Label>("chart-news-headline").text);
                StringAssert.Contains("2026-05-08", _quote);
                StringAssert.Contains("收 16.00", _quote);
                StringAssert.Contains("量 ", _quote);
                StringAssert.DoesNotContain(story.Headline, _quote);
                var mouse = new Event { type = EventType.MouseDown, mousePosition = center, button = 0, clickCount = 1 };
                using (var down = PointerDownEvent.GetPooled(mouse))
                {
                    down.target = hit;
                    hit.SendEvent(down);
                }
                mouse.type = EventType.MouseUp;
                using (var up = PointerUpEvent.GetPooled(mouse))
                {
                    up.target = hit;
                    hit.SendEvent(up);
                }
                Assert.AreSame(story, opened);
            }
            _chart.Pan(2);
            Assert.AreEqual(DisplayStyle.None, _chart.Q("chart-news-preview").style.display.value);
            Assert.AreEqual(DisplayStyle.None, _chart.Q("chart-news-pin-0").style.display.value);
        }
    }
}
