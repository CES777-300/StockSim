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
        static readonly Texture2D[] Sheets = new Texture2D[3];
        public static Color Accent(string id)
        {
            int i = Array.IndexOf(Ids,id);
            int rgb = i < 0 ? 0x20242a : Ink[i];
            return new Color32((byte)(rgb >> 16),(byte)(rgb >> 8),(byte)rgb,255);
        }

        public static VisualElement Wordmark(string id, float width)
        {
            int i = Array.IndexOf(Ids,id);
            if (i < 0) return Desk.Text(id);
            int n = i/10;
            if (!Sheets[n]) Sheets[n] = Resources.Load<Texture2D>("BankMarks"+n);
            float x0 = i%2 == 0 ? 4f : 562f;
            float y = MidY[i];
            var logo = new Image {
                name = "brand-" + id, image = Sheets[n], scaleMode = ScaleMode.ScaleToFit,
                uv = new Rect(x0/1122f, 1-(y+102)/1402f, 555f/1122f, 204f/1402f),
                pickingMode = PickingMode.Ignore
            };
            logo.style.width = width;
            logo.style.height = width/2.72f;
            logo.style.flexShrink = 0;
            logo.style.backgroundColor = Color.white;
            return logo;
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
