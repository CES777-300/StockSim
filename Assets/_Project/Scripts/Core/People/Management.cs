using System.Collections.Generic;

namespace StockSim.Core
{
    /// <summary>
    /// 按种子给上市公司生成管理层：董事长、总经理、财务总监。
    /// 大约一成的总经理诚信度低于造假线，他们会把季报做得好看，迟早爆雷。
    /// </summary>
    public static class Management
    {
        public const string Chairman = "董事长";
        public const string Chief = "总经理";
        public const string Finance = "财务总监";

        static readonly string[] Surnames = { "秦", "沈", "陆", "顾", "韩", "霍", "温", "苏", "林", "许", "程", "邵", "闻", "宋", "江", "叶", "梁", "方", "褚", "柏", "裴", "钟", "卫", "岑" };
        static readonly string[] Given = { "望舒", "承川", "知远", "砚秋", "晚晴", "怀瑾", "照野", "清越", "疏桐", "鸣岐", "临渊", "若谷", "听澜", "见山", "守拙", "雨眠", "长庚", "季白", "曼青", "思齐", "既明", "南乔", "北辰", "亦舟" };

        public static List<Executive> Seat(string company, ulong seed)
        {
            var random = new PcgRandom(seed ^ 0x51ED270B27A3F1C5UL);
            var people = new List<Executive>
            {
                new Executive(Name(ref random), Chairman, Integrity(ref random), company),
                new Executive(Name(ref random), Chief, Integrity(ref random), company),
                new Executive(Name(ref random), Finance, Integrity(ref random), company)
            };
            return people;
        }

        /// <summary>爆雷之后换上来的新总经理，诚信度高。</summary>
        public static Executive Replacement(string company, ulong seed)
        {
            var random = new PcgRandom(seed ^ 0x2545F4914F6CDD1DUL);
            return new Executive(Name(ref random), Chief, 75 + random.Range(0, 21), company);
        }

        public static Executive Chief0(List<Executive> people)
        {
            if (people == null)
                return null;
            for (int i = 0; i < people.Count; i++)
            {
                if (people[i].Position == Chief)
                    return people[i];
            }
            return null;
        }

        static string Name(ref PcgRandom random)
        {
            return Surnames[random.Range(0, Surnames.Length)] + Given[random.Range(0, Given.Length)];
        }

        static int Integrity(ref PcgRandom random)
        {
            int roll = random.Range(0, 100);
            if (roll < 10)
                return 10 + random.Range(0, Executive.FraudThreshold - 10);
            if (roll < 30)
                return Executive.FraudThreshold + random.Range(0, 15);
            return 55 + random.Range(0, 41);
        }
    }
}
