using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed class StoryLine
    {
        public readonly string Speaker;
        public readonly string Text;

        public StoryLine(string speaker, string text)
        {
            Speaker = speaker;
            Text = text;
        }
    }

    /// <summary>
    /// 一段失败剧情。Trigger 是触发条件，Lines 至少两句对白。
    /// </summary>
    public sealed class StorySegment
    {
        public string Id;
        public string Trigger;
        public string Title;
        public readonly List<StoryLine> Lines = new List<StoryLine>();
    }

    /// <summary>
    /// 从 JSON 文本读取剧情。不读文件，调用方把文本传给 Load。
    /// </summary>
    public sealed class StoryCatalog
    {
        public readonly List<StorySegment> Segments = new List<StorySegment>();

        public static StoryCatalog Load(string json)
        {
            if (json == null)
                throw new ArgumentNullException("json");

            JsonValue root = JsonValue.Parse(json);
            JsonValue stories = root.Require("stories");
            if (stories.Kind != JsonKind.Array || stories.Array == null)
                throw new FormatException("stories 需要数组");

            var catalog = new StoryCatalog();
            for (int i = 0; i < stories.Array.Count; i++)
                catalog.Add(ReadSegment(stories.Array[i]));
            return catalog;
        }

        public StorySegment FindByTrigger(string trigger)
        {
            if (trigger == null)
                return null;

            for (int i = 0; i < Segments.Count; i++)
            {
                if (Segments[i].Trigger == trigger)
                    return Segments[i];
            }

            return null;
        }

        public IReadOnlyList<StoryLine> Dialogue(string trigger)
        {
            StorySegment segment = FindByTrigger(trigger);
            if (segment == null)
                throw new KeyNotFoundException("没有触发条件 " + trigger);
            return segment.Lines;
        }

        void Add(StorySegment segment)
        {
            if (FindByTrigger(segment.Trigger) != null)
                throw new FormatException("触发条件重复 " + segment.Trigger);
            Segments.Add(segment);
        }

        static StorySegment ReadSegment(JsonValue node)
        {
            var segment = new StorySegment();
            segment.Id = RequiredText(node, "id");
            segment.Trigger = RequiredText(node, "trigger");
            segment.Title = RequiredText(node, "title");

            JsonValue lines = node.Require("lines");
            if (lines.Kind != JsonKind.Array || lines.Array == null || lines.Array.Count < 2)
                throw new FormatException("剧情对白至少两句");

            for (int i = 0; i < lines.Array.Count; i++)
            {
                JsonValue line = lines.Array[i];
                string speaker = RequiredText(line, "speaker");
                string text = RequiredText(line, "text");
                segment.Lines.Add(new StoryLine(speaker, text));
            }

            return segment;
        }

        static string RequiredText(JsonValue node, string key)
        {
            string text = node.Require(key).AsString();
            if (string.IsNullOrEmpty(text))
                throw new FormatException("字段为空 " + key);
            return text;
        }
    }
}
