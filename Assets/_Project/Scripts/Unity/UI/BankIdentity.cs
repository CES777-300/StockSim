using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace StockSim.Unity
{
    public static class BankIdentity
    {
        static readonly string[] Ids = {
            "jiangzuo", "linchuan", "qingpu", "yunxiu", "bailu", "beian", "fengwan", "dengta", "yinwan", "changdao",
            "lanwan", "weigang", "chenggang", "xinggang", "qigang", "xizhou", "xianglin", "xuesong", "gaodi", "maitian",
            "wuyu", "maodian", "yehang", "yanli", "zhichuan", "huisheng", "qianceng", "shalou", "lianshang", "guanhai"
        };
        static readonly int[] Ink = {
            0x831e25,0x065747,0x164861,0x133879,0x0d4d76,0x082f5b,0x7a1428,0x193259,0x1d365d,0x10534c,
            0x084356,0x373765,0x813414,0x48216c,0x11453e,0x123871,0x35471b,0x194828,0x51265d,0x614317,
            0x36495e,0x42311c,0x141d3e,0x0d4566,0x7b1e2a,0x49267a,0x743521,0x102941,0x0b4731,0x143450
        };
        // Pixel bounds of each full bilingual signature in the three 1122 x 1402 artboards.
        static readonly int[] MidY = { 198,198,461,461,714,714,968,975,1250,1248,
            181,175,457,456,723,725,993,993,1261,1257,
            194,196,463,461,735,735,999,1002,1266,1266 };
        // [任务 07 / 08] 行徽在原图集内的像素范围。按图形裁切 UV，中文与英文由终端字体排版。
        // 图集坐标从左上开始，行名、行序与 Ids 一致。
        static readonly Rect[] Badges = {
            new Rect(41,138,195,130),new Rect(591,120,158,157),
            new Rect(40,373,177,177),new Rect(557,393,211,134),
            new Rect(56,628,131,172),new Rect(570,636,156,152),
            new Rect(29,882,192,169),new Rect(571,883,183,184),
            new Rect(39,1167,189,168),new Rect(570,1172,197,150),

            new Rect(27,101,158,163),new Rect(580,92,179,161),
            new Rect(17,402,189,114),new Rect(578,375,184,160),
            new Rect(22,630,177,186),new Rect(584,655,143,144),
            new Rect(30,895,166,198),new Rect(561,906,201,173),
            new Rect(19,1195,184,135),new Rect(586,1162,148,191),

            new Rect(18,123,205,148),new Rect(601,111,160,170),
            new Rect(28,371,178,184),new Rect(604,370,159,179),
            new Rect(25,664,195,139),new Rect(584,661,196,146),
            new Rect(30,907,174,184),new Rect(598,912,158,187),
            new Rect(38,1170,157,193),new Rect(562,1205,210,135)
        };
        static readonly string[] Titles = {
            "JIANGZUO BANK","LINCHUAN SAVINGS","QINGPU TRUST","YUNXIU BANK","BAILU CLEARING",
            "NORTHSHORE NATIONAL","MAPLE BAY TRUST","BEACON CREDIT","SILVER BAY SAVINGS","LONG ISLE CLEARING",
            "LANWAN BANK","VICTORIA HARBOUR","CHENGGANG EXCHANGE","STARPORT FINANCE","QIGANG TRUST",
            "WESTLAND UNION","OAK GROVE CREDIT","CEDAR SAVINGS","HIGHLAND EXCHANGE","WHEATFIELD VAULT",
            "MIST CLEARING","ANCHOR GOLD","NIGHTFALL PRIVATE","SALT CLEARING","PAPERBOAT CUSTODY",
            "ECHO EXCHANGE","STRATA VAULT","SANDGLASS CREDIT","CHAIN CUSTODY","OCEANVIEW PRIVATE"
        };
        static readonly Color32 Paper = new Color32(185,205,219,255);
        static readonly Texture2D[] Sheets = new Texture2D[3];
        public static Color Accent(string id)
        {
            int i = Array.IndexOf(Ids,id);
            int rgb = i < 0 ? 0x20242a : Ink[i];
            return new Color32((byte)(rgb >> 16),(byte)(rgb >> 8),(byte)rgb,255);
        }

        // [任务 07 / 08] 同一张纹理可同时用于行徽和卡包内的完整中英文字标，不额外解码。
        static Image Logo(int i, Rect source, float width)
        {
            int n = i / 10;
            if (!Sheets[n]) Sheets[n] = Resources.Load<Texture2D>("BankMarks" + n);
            var logo = new Image {
                name = "brand-" + Ids[i], image = Sheets[n], scaleMode = ScaleMode.StretchToFill,
                uv = new Rect(source.x / 1122f, 1 - source.yMax / 1402f, source.width / 1122f, source.height / 1402f),
                tintColor = Paper,
                pickingMode = PickingMode.Ignore
            };
            logo.style.width = width;
            logo.style.height = width * source.height / source.width;
            logo.style.flexShrink = 0;
            return logo;
        }

        public static VisualElement Badge(string id, string title)
        {
            int i = Array.IndexOf(Ids, id);
            if (i < 0) return Desk.Text(title);
            var identity = Desk.Box("bn-identity");
            var mark = Desk.Box("bn-mark");
            mark.style.backgroundColor = (Color)Paper; // [任务 07] Color32 显式转换为 UI Toolkit 颜色。
            var rect = Badges[i];
            mark.Add(Logo(i, rect, 38 * Mathf.Min(1, rect.width / rect.height)));
            identity.Add(mark);
            var names = Desk.Box("bn-names");
            names.Add(Desk.Text(title, "bn-name"));
            names.Add(Desk.Text(Titles[i], "bn-name-en"));
            identity.Add(names);
            return identity;
        }

        public static VisualElement Wordmark(string id, float width)
        {
            int i = Array.IndexOf(Ids,id);
            if (i < 0) return Desk.Text(id);
            float x = i % 2 == 0 ? 4 : 562;
            return Logo(i, new Rect(x, MidY[i] - 102, 555, 204), width);
        }

        public static Image Emblem(int size)
        {
            var logo = new Image { image = Resources.Load<Texture2D>("ExchangeMark"), pickingMode = PickingMode.Ignore };
            logo.style.width = logo.style.height = size;
            logo.style.marginRight = size/4;
            return logo;
        }
    }
}
