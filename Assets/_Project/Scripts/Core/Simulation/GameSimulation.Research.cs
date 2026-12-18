using System;
using System.Text;

namespace StockSim.Core
{
    /// <summary>
    /// 买方尽调报告：不再直接剧透“合理价高几成”的透视挂，而是提供草根经营指标、
    /// 主力筹码动向、空头拥挤度、平准基金重仓痕迹、财务排雷与产业链信号，供玩家交叉核对。
    /// </summary>
    public sealed class ResearchNote
    {
        public int Day;
        /// <summary>内部估算的下一份季报相对一致预期偏差（供统计/兼容测试）。</summary>
        public int EarningsSurpriseBps;
        /// <summary>内部估算的合理价相对现价偏差（供统计/兼容测试）。</summary>
        public int FairGapBps;
        public int ErrorBps;
        public bool BooksLookOff;
        public bool HasEarnings;
        public string ChannelCheck = "";
        public string ChipStructure = "";
        public string MacroSignal = "";
        public string GovernanceClue = "";
        public string CaseLead = "";
    }

    public sealed partial class GameSimulation
    {
        public const int ResearchCooldownDays = 5;

        public CommandResult Research(string ticker)
        {
            Note(new ResearchCommand(ticker));
            Book book = _books.Find(ticker);
            if (book == null)
                return CommandResult.Fail("没有这只股票");
            if (Imprisoned)
                return CommandResult.Fail("服刑期间不能调研");
            if (_day - book.ResearchDay < EffectiveResearchCooldown)
                return CommandResult.Fail("刚调研过，" + (EffectiveResearchCooldown - (_day - book.ResearchDay)) + " 个交易日后再去");
            Money fee = ResearchFee;
            if (TradableSpendable.Units < fee.Units)
                return CommandResult.Fail("调研费不够（" + fee.ToYuanString() + " 元）");

            Account.Cash -= fee;
            _researchPaidUnits += fee.Units;
            book.ResearchDay = _day;
            var random = new PcgRandom(book.Seed ^ (ulong)(_day + 3) * 0x94D049BB133111EBUL);
            int error = ResearchErrorBps;
            var note = new ResearchNote { Day = _day, ErrorBps = error };

            long last = book.Engine.Prices.Last.Units;
            long fairGap = last <= 0 ? 0 : (book.Engine.Prices.Fair.Units - last) * 10000L / last;
            note.FairGapBps = (int)fairGap + random.Range(-error, error + 1);

            if (book.Operations != null)
            {
                note.HasEarnings = true;
                int surprise = EarningsCalendar.SurpriseBps(book.Operations.Profit, book.ConsensusProfit);
                note.EarningsSurpriseBps = surprise + random.Range(-error, error + 1);
                for (int i = 0; i < book.People.Count; i++)
                    book.People[i].Reveal();
                Executive chief = Management.Chief0(book.People);
                bool crooked = book.FraudInflated || (chief != null && chief.TryGetIntegrity(out int integrity) && integrity < Executive.FraudThreshold);
                note.BooksLookOff = crooked && random.Range(0, 100) < 60 + _researchLevel * 13;

                // 1) 草根经营核查（由真实 OperatingModel 状态反推，带误差噪声）
                var op = book.Operations;
                long utilPct = op.Capacity > 0 ? Math.Min(100, op.Volume * 100L / op.Capacity) : 80;
                long baseRev = Math.Max(1L, op.BaseVolume * op.BaseUnitPrice.Units);
                int revChgBps = (int)((op.Revenue.Units - baseRev) * 10000L / baseRev) + random.Range(-error / 2, error / 2 + 1);
                long baseSpend = Math.Max(1L, op.BaseCost.Units + op.BaseExpense.Units);
                int costChgBps = (int)((op.Cost.Units + op.Expense.Units - baseSpend) * 10000L / baseSpend);
                string revTone = revChgBps > 250 ? "终端出货明显提速" : revChgBps < -250 ? "渠道动销偏弱、库存抬头" : "出货节奏总体平稳";
                string costTone = costChgBps > 250 ? "，但成本端压力正在侵蚀毛利" : costChgBps < -250 ? "，且单位成本管控见效" : "";
                note.ChannelCheck = "草根核查：" + BusinessCopy.Metric("开工率", book.Sector) + "约 " + utilPct + "%，" + revTone + costTone + "。";

                // 2) 公司治理与排雷
                if (note.BooksLookOff)
                    note.GovernanceClue = "财务预警：渠道回款周期与现金流明显背离，疑似存在账目粉饰风险！";
                else if (chief != null)
                    note.GovernanceClue = "治理观察：管理层（" + chief.Name + "）近期口径一致，暂未发现重大财务异常。";
            }
            else
            {
                note.ChannelCheck = book.Board == "coin"
                    ? "链上核查：活跃地址数与大户转账频次" + (note.FairGapBps > 200 ? "持续攀升，资金呈净流入。" : note.FairGapBps < -200 ? "显著回落，交易所充币抛压抬头。" : "维持中性区间。")
                    : "供需核查：主产区库存与现货升贴水" + (note.FairGapBps > 200 ? "偏紧，近月合约支撑较强。" : note.FairGapBps < -200 ? "累库明显，现货端承压。" : "处于季节性均衡。");
            }

            // 3) 筹码结构、空头拥挤度与平准基金痕迹
            if (book.Drivers != null)
            {
                string flow = book.Drivers.InstFlowScore >= 25 ? "机构资金持续净吸筹"
                    : book.Drivers.InstFlowScore <= -25 ? "大资金呈派发减持迹象"
                    : "机构筹码处于多空平衡";
                string crowding = book.Drivers.ShortCrowdingBps >= 1000
                    ? "，空头拥挤度偏高（存在逼空火药桶风险）"
                    : book.Drivers.ShortCrowdingBps >= 450 ? "，场内已有一定空头潜伏" : "";
                string team = book.IsNationalTeamCore ? "；另据券商席位监测，该股疑似属于东方平准基金核心权重池。" : "。";
                note.ChipStructure = "筹码动向：" + flow + crowding + team;
                note.MacroSignal = "核心驱动：" + book.Drivers.ExposureText + "（当前周期："
                    + (string.IsNullOrEmpty(book.Drivers.RegimeTag) ? "常规震荡" : book.Drivers.RegimeTag) + "）。";
            }

            // 调研只提供核验路径。旧存档保留当时的采访记录。
            if (Investigation && !string.IsNullOrEmpty(CaseCompany) && book.Name == CaseCompany && Clues.Count >= 1 && Clues.Count < 4)
            {
                // 花了钱的暗访要有牙齿：70% + 等级加成的概率给出真实的方向暗示，章节战役与生涯线同等待遇。
                bool accurate = random.Range(0, 100) < 70 + _researchLevel * (CampaignV3 ? 13 : 9);
                bool hintTrue = accurate ? _trueBid : !_trueBid;
                string lead = hintTrue
                    ? "【独家暗访】知情中介透露：相关正式文本已进入签章复核流程，真实落地概率偏高。"
                    : "【独家暗访】知情中介透露：传闻关键附件存在拼接痕迹，实质签约推进停滞。";
                note.CaseLead = CampaignV3 ? "【" + CaseTitle + "】" + CaseGuide + "\n" + lead : lead;
            }

            book.Research = note;
            return CommandResult.Success("尽调完成：" + book.Name + "（已生成草根与筹码报告）");
        }

        public Money ResearchFee => Money.FromUnits(_researchFee.Units * (4 - _researchLevel) / 4);

        public int ResearchErrorBps => Math.Max(100, _researchErrorBps * (10 - 3 * _researchLevel) / 10);

        public static string Describe(Book book)
        {
            ResearchNote note = book == null ? null : book.Research;
            if (note == null)
                return "尚未开展买方尽调。点击「调研」获取草根经营、主力筹码与财务排雷线索。";
            var text = new StringBuilder();
            if (!string.IsNullOrEmpty(note.ChannelCheck))
                text.Append(note.ChannelCheck);
            if (!string.IsNullOrEmpty(note.ChipStructure))
                text.Append('\n').Append(note.ChipStructure);
            if (!string.IsNullOrEmpty(note.MacroSignal))
                text.Append('\n').Append(note.MacroSignal);
            if (!string.IsNullOrEmpty(note.GovernanceClue))
                text.Append('\n').Append(note.GovernanceClue);
            if (!string.IsNullOrEmpty(note.CaseLead))
                text.Append('\n').Append(note.CaseLead);
            return text.ToString();
        }
    }
}
