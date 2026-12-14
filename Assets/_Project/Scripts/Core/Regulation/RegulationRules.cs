using System;
using System.Numerics;

namespace StockSim.Core
{
    /// <summary>
    /// 东方交易所监管参数。数字来自 regulation.json，不在代码里写死。
    /// </summary>
    public sealed class RegulationRules
    {
        public string Id = "";
        public string Name = "";
        public int MinAttention;
        public int MaxAttention;
        public int WindowGuidanceAttention;
        public int InquiryAttention;
        public int ShortRestrictedAttention;
        public int InvestigationAttention;
        public int TransferDelayDays;
        public int CountdownDays;
        public int LargeShortBps;
        public int ShortQuotaNumerator;
        public int ShortQuotaDenominator;
        public int FreezeNumerator;
        public int FreezeDenominator;
        public int ScoreExemptBps;
        public int ScoreNumerator;
        public int ScoreDenominator;
        public int SupportMultiplier;
        public int SupportDivisor = 1;
        public int CalmDecay;

        public static RegulationRules FromJson(JsonValue json)
        {
            if (json == null || json.Kind != JsonKind.Object || json.Object == null)
                throw new FormatException("监管配置必须是 JSON 对象");

            var rules = new RegulationRules();
            rules.Id = json.Has("id") ? json.Require("id").AsString() : "";
            rules.Name = json.Has("name") ? json.Require("name").AsString() : "";
            rules.MinAttention = json.Has("minAttention") ? json.Require("minAttention").AsInt() : 0;
            rules.MaxAttention = json.Require("maxAttention").AsInt();
            rules.WindowGuidanceAttention = json.Require("windowGuidanceAttention").AsInt();
            rules.InquiryAttention = json.Require("inquiryAttention").AsInt();
            rules.ShortRestrictedAttention = json.Require("shortRestrictedAttention").AsInt();
            rules.InvestigationAttention = json.Require("investigationAttention").AsInt();
            rules.TransferDelayDays = json.Require("transferDelayDays").AsInt();
            rules.CountdownDays = json.Require("countdownDays").AsInt();
            long largeShortBps = json.Require("largeShortBps").AsLong();
            if (largeShortBps > int.MaxValue)
                throw new FormatException("largeShortBps 过大");
            rules.LargeShortBps = (int)largeShortBps;
            rules.ShortQuotaNumerator = json.Require("shortQuotaNumerator").AsInt();
            rules.ShortQuotaDenominator = json.Require("shortQuotaDenominator").AsInt();
            rules.FreezeNumerator = json.Require("freezeNumerator").AsInt();
            rules.FreezeDenominator = json.Require("freezeDenominator").AsInt();
            rules.ScoreExemptBps = json.Require("scoreExemptBps").AsInt();
            rules.ScoreNumerator = json.Require("scoreNumerator").AsInt();
            rules.ScoreDenominator = json.Require("scoreDenominator").AsInt();
            rules.SupportMultiplier = json.Require("supportMultiplier").AsInt();
            rules.SupportDivisor = json.Has("supportDivisor") ? json.Require("supportDivisor").AsInt() : 1;
            rules.CalmDecay = json.Require("calmDecay").AsInt();
            rules.Validate();
            return rules;
        }

        internal void Validate()
        {
            if (MinAttention < 0)
                throw new ArgumentException("关注度下限不能为负");
            if (MinAttention >= WindowGuidanceAttention
                || WindowGuidanceAttention >= InquiryAttention
                || InquiryAttention >= ShortRestrictedAttention
                || ShortRestrictedAttention >= InvestigationAttention
                || InvestigationAttention > MaxAttention)
                throw new ArgumentException("关注度阶段必须递增");
            if (TransferDelayDays < 0)
                throw new ArgumentException("跨境划转延迟不能为负");
            if (CountdownDays < 1)
                throw new ArgumentException("立案倒计时至少 1 个交易日");
            if (LargeShortBps < 0 || ScoreExemptBps < 0 || CalmDecay < 0)
                throw new ArgumentException("监管比例和回落不能为负");
            if (ShortQuotaNumerator < 0 || FreezeNumerator < 0 || ScoreNumerator < 0)
                throw new ArgumentException("监管分子不能为负");
            if (ShortQuotaDenominator < 1 || FreezeDenominator < 1 || ScoreDenominator < 1 || SupportDivisor < 1)
                throw new ArgumentException("监管分母必须大于 0");
            if (SupportMultiplier < 1)
                throw new ArgumentException("护盘做空倍率至少为 1");
        }

        internal static long MulDivFloor(long a, long b, long divisor)
        {
            if (a <= 0 || b <= 0)
                return 0;
            if (divisor <= 0)
                throw new DivideByZeroException();
            if (a <= long.MaxValue / b)
                return a * b / divisor;

            BigInteger value = (BigInteger)a * b / divisor;
            if (value > long.MaxValue)
                return long.MaxValue;
            return (long)value;
        }
    }
}
