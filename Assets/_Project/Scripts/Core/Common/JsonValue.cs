using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace StockSim.Core
{
    public enum JsonKind
    {
        Null,
        Bool,
        Number,
        String,
        Array,
        Object
    }

    public sealed class JsonValue
    {
        public JsonKind Kind;
        public bool Bool;
        public long Number;
        public string String;
        public List<JsonValue> Array;
        public Dictionary<string, JsonValue> Object;

        public static JsonValue Parse(string json)
        {
            return new JsonParser(json).Parse();
        }

        public static JsonValue ReadFile(string path)
        {
            return Parse(File.ReadAllText(path, Encoding.UTF8));
        }

        public bool Has(string key)
        {
            return Object != null && Object.ContainsKey(key);
        }

        public JsonValue Require(string key)
        {
            JsonValue value;
            if (Object == null || !Object.TryGetValue(key, out value))
                throw new FormatException("缺少字段 " + key);
            return value;
        }

        public long AsLong()
        {
            if (Kind != JsonKind.Number)
                throw new FormatException("需要数字");
            return Number;
        }

        public int AsInt()
        {
            return (int)AsLong();
        }

        public string AsString()
        {
            if (Kind != JsonKind.String)
                throw new FormatException("需要字符串");
            return String;
        }

        public bool AsBool()
        {
            if (Kind != JsonKind.Bool)
                throw new FormatException("需要布尔值");
            return Bool;
        }
    }

    sealed class JsonParser
    {
        readonly string _text;
        int _index;

        public JsonParser(string text)
        {
            _text = text ?? "";
        }

        public JsonValue Parse()
        {
            JsonValue value = ParseValue();
            Skip();
            if (_index != _text.Length)
                throw new FormatException("JSON 末尾有多余内容");
            return value;
        }

        JsonValue ParseValue()
        {
            Skip();
            if (_index >= _text.Length)
                throw new FormatException("JSON 意外结束");

            char c = _text[_index];
            if (c == '{')
                return ParseObject();
            if (c == '[')
                return ParseArray();
            if (c == '"')
                return new JsonValue { Kind = JsonKind.String, String = ParseString() };
            if (c == 't')
            {
                Expect("true");
                return new JsonValue { Kind = JsonKind.Bool, Bool = true };
            }
            if (c == 'f')
            {
                Expect("false");
                return new JsonValue { Kind = JsonKind.Bool, Bool = false };
            }
            if (c == 'n')
            {
                Expect("null");
                return new JsonValue { Kind = JsonKind.Null };
            }
            return ParseNumber();
        }

        JsonValue ParseObject()
        {
            Expect("{");
            var map = new Dictionary<string, JsonValue>();
            Skip();
            if (Peek('}'))
            {
                _index++;
                return new JsonValue { Kind = JsonKind.Object, Object = map };
            }

            while (true)
            {
                Skip();
                string key = ParseString();
                Skip();
                Expect(":");
                map[key] = ParseValue();
                Skip();
                if (Peek('}'))
                {
                    _index++;
                    break;
                }
                Expect(",");
            }

            return new JsonValue { Kind = JsonKind.Object, Object = map };
        }

        JsonValue ParseArray()
        {
            Expect("[");
            var list = new List<JsonValue>();
            Skip();
            if (Peek(']'))
            {
                _index++;
                return new JsonValue { Kind = JsonKind.Array, Array = list };
            }

            while (true)
            {
                list.Add(ParseValue());
                Skip();
                if (Peek(']'))
                {
                    _index++;
                    break;
                }
                Expect(",");
            }

            return new JsonValue { Kind = JsonKind.Array, Array = list };
        }

        JsonValue ParseNumber()
        {
            int start = _index;
            if (Peek('-'))
                _index++;
            if (_index >= _text.Length || !char.IsDigit(_text[_index]))
                throw new FormatException("非法数字");
            while (_index < _text.Length && char.IsDigit(_text[_index]))
                _index++;
            string slice = _text.Substring(start, _index - start);
            long number = long.Parse(slice, CultureInfo.InvariantCulture);
            return new JsonValue { Kind = JsonKind.Number, Number = number };
        }

        string ParseString()
        {
            Expect("\"");
            var builder = new StringBuilder();
            while (_index < _text.Length)
            {
                char c = _text[_index++];
                if (c == '"')
                    return builder.ToString();
                if (c != '\\')
                {
                    builder.Append(c);
                    continue;
                }
                if (_index >= _text.Length)
                    throw new FormatException("字符串转义未结束");
                char esc = _text[_index++];
                switch (esc)
                {
                    case '"':
                    case '\\':
                    case '/':
                        builder.Append(esc);
                        break;
                    case 'n':
                        builder.Append('\n');
                        break;
                    case 'r':
                        builder.Append('\r');
                        break;
                    case 't':
                        builder.Append('\t');
                        break;
                    case 'u':
                        if (_index + 4 > _text.Length)
                            throw new FormatException("unicode 转义不完整");
                        string hex = _text.Substring(_index, 4);
                        _index += 4;
                        builder.Append((char)int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        break;
                    default:
                        throw new FormatException("未知转义");
                }
            }
            throw new FormatException("字符串没有结束");
        }

        void Skip()
        {
            while (_index < _text.Length && char.IsWhiteSpace(_text[_index]))
                _index++;
        }

        bool Peek(char c)
        {
            return _index < _text.Length && _text[_index] == c;
        }

        void Expect(string token)
        {
            Skip();
            for (int i = 0; i < token.Length; i++)
            {
                if (_index >= _text.Length || _text[_index] != token[i])
                    throw new FormatException("期望 " + token);
                _index++;
            }
        }
    }
}
