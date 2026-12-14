using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    /// <summary>
    /// 按代码或名字找股票。排序：代码完全一样 > 代码开头一样 > 名字开头一样 > 代码或名字里包含。
    /// 代码不分大小写。
    /// </summary>
    public static class StockSearch
    {
        public static List<Book> Find(IReadOnlyList<Book> books, string query, int max)
        {
            var hits = new List<Book>();
            string q = (query ?? "").Trim();
            if (q.Length == 0 || books == null)
                return hits;
            var ranked = new List<KeyValuePair<int, Book>>();
            for (int i = 0; i < books.Count; i++)
            {
                int rank = Rank(books[i], q);
                if (rank >= 0)
                    ranked.Add(new KeyValuePair<int, Book>(rank * 100000 + i, books[i]));
            }
            ranked.Sort((a, b) => a.Key.CompareTo(b.Key));
            for (int i = 0; i < ranked.Count && hits.Count < max; i++)
                hits.Add(ranked[i].Value);
            return hits;
        }

        static int Rank(Book book, string q)
        {
            if (string.Equals(book.Ticker, q, StringComparison.OrdinalIgnoreCase))
                return 0;
            if (book.Ticker.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                return 1;
            if (book.Name.StartsWith(q, StringComparison.Ordinal))
                return 2;
            if (book.Ticker.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || book.Name.IndexOf(q, StringComparison.Ordinal) >= 0)
                return 3;
            return -1;
        }
    }
}
