using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    /// <summary>
    /// 失败后留下的教训。只有标识和一句提示，不改手续费、强平线或涨跌停。
    /// </summary>
    public sealed class Lesson
    {
        public readonly string Id;
        public readonly string Text;

        public Lesson(string id, string text)
        {
            if (string.IsNullOrEmpty(id))
                throw new ArgumentException("教训缺少 id", "id");
            if (string.IsNullOrEmpty(text))
                throw new ArgumentException("教训缺少提示", "text");
            Id = id;
            Text = text;
        }
    }

    /// <summary>
    /// 内置教训。每条都是提示文本。
    /// </summary>
    public static class LessonBook
    {
        public static readonly Lesson EarlierStopLoss = new Lesson(
            "earlier_stop_loss",
            "更早看到止损提醒。");

        public static readonly Lesson LeaveBeforeBan = new Lesson(
            "leave_before_ban",
            "看到立案倒计时就收手，别把仓位留到禁入。");

        static readonly Lesson[] Entries =
        {
            EarlierStopLoss,
            LeaveBeforeBan
        };

        public static IReadOnlyList<Lesson> All
        {
            get { return Entries; }
        }
    }
}
