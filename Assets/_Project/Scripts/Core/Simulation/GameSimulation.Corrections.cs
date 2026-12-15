using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed partial class GameSimulation
    {
        readonly Queue<EditorialCorrection> _corrections = new Queue<EditorialCorrection>();
        int _lastCorrectionTicket;
        string _editorFeedback = "";
        public int EditorialTrust { get; private set; } = 70;
        public int CorrectionsPending => _corrections.Count;
        public EditorialCorrection NextCorrection => _corrections.Count == 0 ? null : _corrections.Peek();
        public string EditorFeedback => _editorFeedback;
        public int EditorBonusPenalty => Math.Min(50, 10 * CorrectionsPending);

        static bool ValidProofs(string jobId, int score, int[] misprints)
        {
            if (misprints == null || misprints.Length == 0) return true;
            if (jobId != "editor" || misprints.Length > 5 || score != 100 - misprints.Length * 20)
                return false;
            var seen = new HashSet<int>();
            foreach (int code in misprints)
                if (!EditorialCorrection.IsError(code) || !seen.Add(code / 16)) return false;
            return true;
        }

        string PublishCorrections(int score, int[] misprints)
        {
            _editorFeedback = "";
            if (score == 100)
            {
                EditorialTrust = Math.Min(100, EditorialTrust + 5);
                return "整班通过，报社来源信誉 " + EditorialTrust + " / 100。";
            }
            // 兼容只传成绩的旧版交班接口。没有源材料时只记缺失引文，不代造玩家的错误选项。
            if (misprints == null || misprints.Length == 0)
            {
                _corrections.Enqueue(new EditorialCorrection(++_lastCorrectionTicket, _date.ToString(), -1));
                EditorialTrust = Math.Max(0, EditorialTrust - 6);
            }
            else
            {
                foreach (int code in misprints)
                {
                    var issue = new EditorialCorrection(++_lastCorrectionTicket, _date.ToString(), code);
                    _corrections.Enqueue(issue);
                    EditorialTrust = Math.Max(0, EditorialTrust - 6);
                    LogCareer("临江财经报 #" + issue.Ticket + " 待勘误    " + issue.Printed);
                }
            }
            return "报社来源信誉 " + EditorialTrust + " / 100。待勘误 " + CorrectionsPending + " 版，请在生涯页补发更正。";
        }

        CommandResult CorrectProof(int ticket, int choice)
        {
            var issue = NextCorrection;
            if (issue == null || ticket != issue.Ticket || choice < 0 || choice > 15 || choice / 4 == choice % 4)
                return CommandResult.Fail("请从当前校样中选两条不同的材料。");

            if (choice != 1)
            {
                _editorFeedback = "主编退回了校样。再对照「" + issue.Brief.Lead + "」和「" + issue.Brief.Detail + "」的先后顺序和日期。";
                LogCareer("勘误 #" + issue.Ticket + " 退回，所选来源为 " + issue.Brief.Source(choice / 4) + "、" + issue.Brief.Source(choice % 4) + "。");
                return CommandResult.Success(_editorFeedback);
            }
            _corrections.Dequeue();
            EditorialTrust = Math.Min(100, EditorialTrust + 5);
            _editorFeedback = "临江财经报已刊发更正 #" + issue.Ticket + "（原刊 " + issue.PrintedOn + "）    " + issue.Corrected
                + " 来源信誉 " + EditorialTrust + " / 100。";
            LogCareer(_editorFeedback);
            return CommandResult.Success(_editorFeedback);
        }
    }
}
