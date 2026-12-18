using System;
using System.Globalization;
using System.Text;

namespace StockSim.Core
{
    /// <summary>
    /// 命令日志和 JSON 互转。存档只存种子和这份日志，读档时重放出同一局。
    /// 新增 ICommand 时必须在这里登记，否则存档会丢掉这一步（测试会报出来）。
    /// </summary>
    public static class CommandCodec
    {
        public static string Encode(RecordedCommand entry)
        {
            var json = new StringBuilder();
            json.Append("{\"d\":").Append(entry.Day.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"m\":").Append(entry.Minute.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"c\":").Append(entry.Completed ? "true" : "false");
            json.Append(",\"t\":");
            Str(json, Kind(entry.Command));
            json.Append(",\"a\":[");
            string[] args = Args(entry.Command);
            for (int i = 0; i < args.Length; i++)
            {
                if (i > 0)
                    json.Append(',');
                Str(json, args[i]);
            }
            json.Append("]}");
            return json.ToString();
        }

        public static RecordedCommand Decode(JsonValue item)
        {
            var args = item.Require("a").Array;
            string Arg(int i) => args[i].AsString();
            ICommand command;
            switch (item.Require("t").AsString())
            {
                case "order":
                    command = new PlaceOrderCommand(
                        (Side)int.Parse(Arg(0), CultureInfo.InvariantCulture),
                        (OrderType)int.Parse(Arg(1), CultureInfo.InvariantCulture),
                        int.Parse(Arg(2), CultureInfo.InvariantCulture),
                        long.Parse(Arg(3), CultureInfo.InvariantCulture));
                    break;
                case "cancel":
                    command = new CancelOrderCommand(int.Parse(Arg(0), CultureInfo.InvariantCulture));
                    break;
                case "switch":
                    command = new SwitchStockCommand(Arg(0));
                    break;
                case "roll":
                    command = new RollContractCommand();
                    break;
                case "leverage":
                    command = new SetLeverageCommand(int.Parse(Arg(0), CultureInfo.InvariantCulture));
                    break;
                case "buy_asset":
                    command = new BuyAssetCommand(Arg(0));
                    break;
                case "sell_asset":
                    command = new SellAssetCommand(Arg(0));
                    break;
                case "vault":
                    command = new VaultCommand(Arg(0), (VaultAction)int.Parse(Arg(1), CultureInfo.InvariantCulture),
                        long.Parse(Arg(2), CultureInfo.InvariantCulture), Arg(3));
                    break;
                case "open_card":
                    command = new OpenBankCardCommand(Arg(0), Arg(1));
                    break;
                case "use_card":
                    command = new UseBankCardCommand(Arg(0), Arg(1));
                    break;
                case "emigrate":
                    command = new EmigrateCommand();
                    break;
                case "waive_case":
                    command = new WaiveCaseCommand();
                    break;
                case "verdict":
                    command = new VerdictCommand(Arg(0) == "1");
                    break;
                case "stance":
                    command = new StoryStanceCommand(Arg(0), int.Parse(Arg(1), CultureInfo.InvariantCulture));
                    break;
                case "era_decision":
                    command = new EraDecisionCommand(int.Parse(Arg(0), CultureInfo.InvariantCulture),
                        int.Parse(Arg(1), CultureInfo.InvariantCulture));
                    break;
                case "finish_early":
                    command = new FinishEarlyCommand();
                    break;
                case "shift":
                    // 新版第三个参数是 "i" + 跑单实收；旧存档没有这一段，向后兼容。
                    int skip = 2;
                    long shiftIncome = 0;
                    if (args.Count > 2 && Arg(2).StartsWith("i", StringComparison.Ordinal))
                    {
                        shiftIncome = long.Parse(Arg(2).Substring(1), CultureInfo.InvariantCulture);
                        skip = 3;
                    }
                    var proofs = new int[args.Count - skip];
                    for (int i = 0; i < proofs.Length; i++)
                        proofs[i] = int.Parse(Arg(i + skip), CultureInfo.InvariantCulture);
                    command = new ShiftCommand(Arg(0), int.Parse(Arg(1), CultureInfo.InvariantCulture), shiftIncome, proofs);
                    break;
                case "career":
                    command = new CareerActionCommand((CareerAction)int.Parse(Arg(0), CultureInfo.InvariantCulture),
                        int.Parse(Arg(1), CultureInfo.InvariantCulture), int.Parse(Arg(2), CultureInfo.InvariantCulture), Arg(3));
                    break;
                case "take_job":
                    command = new TakeJobCommand(Arg(0));
                    break;
                case "quit_job":
                    command = new QuitJobCommand();
                    break;
                case "challenge":
                    command = new StartChallengeCommand(Arg(0));
                    break;
                case "borrow":
                    command = new BorrowCommand(long.Parse(Arg(0), CultureInfo.InvariantCulture));
                    break;
                case "repay":
                    command = new RepayLoanCommand();
                    break;
                case "contest":
                    command = new JoinContestCommand();
                    break;
                case "serve":
                    command = new ServeSentenceCommand();
                    break;
                case "research":
                    command = new ResearchCommand(Arg(0));
                    break;
                default:
                    throw new FormatException("存档里有不认识的命令：" + item.Require("t").AsString());
            }
            return new RecordedCommand
            {
                Day = item.Require("d").AsInt(),
                Minute = item.Require("m").AsInt(),
                Completed = item.Has("c") && item.Require("c").AsBool(),
                Command = command
            };
        }

        static string Kind(ICommand command)
        {
            switch (command)
            {
                case PlaceOrderCommand _: return "order";
                case CancelOrderCommand _: return "cancel";
                case SwitchStockCommand _: return "switch";
                case RollContractCommand _: return "roll";
                case SetLeverageCommand _: return "leverage";
                case BuyAssetCommand _: return "buy_asset";
                case SellAssetCommand _: return "sell_asset";
                case VaultCommand _: return "vault";
                case OpenBankCardCommand _: return "open_card";
                case UseBankCardCommand _: return "use_card";
                case EmigrateCommand _: return "emigrate";
                case WaiveCaseCommand _: return "waive_case";
                case VerdictCommand _: return "verdict";
                case StoryStanceCommand _: return "stance";
                case EraDecisionCommand _: return "era_decision";
                case FinishEarlyCommand _: return "finish_early";
                case ShiftCommand _: return "shift";
                case CareerActionCommand _: return "career";
                case TakeJobCommand _: return "take_job";
                case QuitJobCommand _: return "quit_job";
                case StartChallengeCommand _: return "challenge";
                case BorrowCommand _: return "borrow";
                case RepayLoanCommand _: return "repay";
                case JoinContestCommand _: return "contest";
                case ServeSentenceCommand _: return "serve";
                case ResearchCommand _: return "research";
                default:
                    throw new NotSupportedException("CommandCodec 还没登记 " + command.GetType().Name);
            }
        }

        static string[] Args(ICommand command)
        {
            switch (command)
            {
                case PlaceOrderCommand order:
                    return new[] { Int((int)order.Side), Int((int)order.Type), Int(order.Quantity), order.LimitPriceUnits.ToString(CultureInfo.InvariantCulture) };
                case CancelOrderCommand cancel:
                    return new[] { Int(cancel.OrderId) };
                case SwitchStockCommand sw:
                    return new[] { sw.Ticker };
                case VaultCommand vault:
                    return new[] { vault.BankId, Int((int)vault.Action), vault.AmountUnits.ToString(CultureInfo.InvariantCulture), vault.TargetId };
                case OpenBankCardCommand open:
                    return new[] { open.BankId, open.Kind };
                case UseBankCardCommand use:
                    return new[] { use.BankId, use.Kind };
                case VerdictCommand vote: return new[] { vote.Confirmed ? "1" : "0" };
                case StoryStanceCommand stance: return new[] { stance.ArchetypeId, Int(stance.Stance) };
                case EraDecisionCommand pick: return new[] { Int(pick.Stage), Int(pick.Option) };
                case ShiftCommand shift:
                    // 旧存档里 shift 只有 jobId/score/校样；跑单实收用 "iN" 段插在校样之前，解码端靠前缀识别。
                    int incomeSlot = shift.IncomeUnits != 0 ? 1 : 0;
                    var proofArgs = new string[shift.Misprints.Count + 2 + incomeSlot];
                    proofArgs[0] = shift.JobId;
                    proofArgs[1] = Int(shift.Score);
                    if (incomeSlot > 0)
                        proofArgs[2] = "i" + shift.IncomeUnits.ToString(CultureInfo.InvariantCulture);
                    for (int i = 0; i < shift.Misprints.Count; i++)
                        proofArgs[i + 2 + incomeSlot] = Int(shift.Misprints[i]);
                    return proofArgs;
                case CareerActionCommand career:
                    return new[] { Int((int)career.Action), Int(career.Ticket), Int(career.Answer), career.Contact };
                case TakeJobCommand job:
                    return new[] { job.JobId };
                case StartChallengeCommand challenge:
                    return new[] { challenge.FirmId };
                case ResearchCommand research:
                    return new[] { research.Ticker };
                case BorrowCommand borrow:
                    return new[] { borrow.AmountUnits.ToString(CultureInfo.InvariantCulture) };
                case SetLeverageCommand lev:
                    return new[] { Int(lev.Leverage) };
                case BuyAssetCommand ba:
                    return new[] { ba.ItemId };
                case SellAssetCommand sa:
                    return new[] { sa.ItemId };
                default:
                    return new string[0];
            }
        }

        static string Int(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        public static void Str(StringBuilder json, string value)
        {
            json.Append('"');
            if (value != null)
            {
                for (int i = 0; i < value.Length; i++)
                {
                    char c = value[i];
                    if (c == '"' || c == '\\')
                        json.Append('\\').Append(c);
                    else if (c < 0x20)
                        json.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else
                        json.Append(c);
                }
            }
            json.Append('"');
        }
    }
}
