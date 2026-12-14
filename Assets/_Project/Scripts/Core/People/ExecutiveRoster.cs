using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    /// <summary>
    /// 一家公司的高管名单。从 JsonValue 读取，不引用 Unity。
    /// </summary>
    public sealed class ExecutiveRoster
    {
        public readonly string CompanyName;
        public readonly string Ticker;
        public readonly List<Executive> Executives;

        ExecutiveRoster(string companyName, string ticker, List<Executive> executives)
        {
            CompanyName = companyName;
            Ticker = ticker;
            Executives = executives;
        }

        public static ExecutiveRoster Parse(JsonValue json)
        {
            if (json == null)
                throw new ArgumentNullException(nameof(json));

            string company = json.Require("company").AsString();
            if (string.IsNullOrEmpty(company))
                throw new FormatException("公司名称不能为空");

            string ticker = json.Has("ticker") ? json.Require("ticker").AsString() : "";
            JsonValue people = json.Require("people");
            if (people.Kind != JsonKind.Array || people.Array == null)
                throw new FormatException("people 必须是数组");

            var executives = new List<Executive>();
            for (int i = 0; i < people.Array.Count; i++)
            {
                JsonValue item = people.Array[i];
                executives.Add(new Executive(
                    item.Require("name").AsString(),
                    item.Require("position").AsString(),
                    item.Require("integrity").AsInt(),
                    company));
            }

            return new ExecutiveRoster(company, ticker, executives);
        }

        public static ExecutiveRoster ReadFile(string path)
        {
            return Parse(JsonValue.ReadFile(path));
        }
    }
}
