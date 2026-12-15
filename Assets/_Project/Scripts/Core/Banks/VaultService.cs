namespace StockSim.Core
{
    /// <summary>银行产品文案和输入约束。跨日执行和资金检查统一由 GameSimulation 完成。</summary>
    internal sealed class VaultService
    {
        internal readonly string Staff, Name, Description, Button;
        internal readonly bool Amount, Target;

        VaultService(string staff, string name, string description, string button, bool amount = false, bool target = false)
        {
            Staff = staff;
            Name = name;
            Description = description;
            Button = button;
            Amount = amount;
            Target = target;
        }

        internal static VaultService For(string id)
        {
            switch (id)
            {
                case "jiangzuo": return new VaultService("林舟", "现金归集", "填入想保留的可用现金，把超出的整分余额一次存入本行。", "归集余款", true);
                case "linchuan": return new VaultService("曹芷", "每日存折", "每个交易日开盘存入固定金额。可用现金不足时跳过当天。", "开启日存", true);
                case "qingpu": return new VaultService("李若青", "留底保护", "设定最低保留余额，取款和转账都不能动用这部分存款。", "设置留底", true);
                case "yunxiu": return new VaultService("段云", "开盘补给", "每天开盘时，自动从本行取款，将可用现金补至指定水平。", "设置补给", true);
                case "bailu": return new VaultService("余白", "日结核对", "核对当日入账、支出和开盘余额，生成本行日结单。", "核对今日");
                case "beian": return new VaultService("安北", "预约取款", "下一交易日开盘取款一次。执行前不扣款，到时重新校验余额和限额。", "预约取款", true);
                case "fengwan": return new VaultService("顾枫", "两地分存", "从可用现金等分存入本行和另一家银行。多出的一分留在本行。", "分存两行", true, true);
                case "dengta": return new VaultService("蓝映", "余额灯塔", "设定本行余额预警线。余额跌破预警线时，柜员会提示你。", "开启预警", true);
                case "yinwan": return new VaultService("滕小满", "零钱归整", "从可用现金中存入不足一百元的零头，精确到分。", "收好零钱");
                case "changdao": return new VaultService("谢长宁", "预约汇款", "下一交易日开盘转出指定金额一次。未通过余额或限额校验会取消。", "预约汇款", true, true);
                case "lanwan": return new VaultService("方澜", "目标冲刺", "先设置本行储蓄目标，再从可用现金一次性补足差额。", "补齐目标");
                case "weigang": return new VaultService("江晴", "定额汇款", "每个交易日开盘向指定银行转出固定金额，余额不足时当日跳过。", "开启汇款", true, true);
                case "chenggang": return new VaultService("罗澄", "两行均衡", "本行余额较高时，向指定银行转出余额差的一半，向下取整至分。", "均衡两行", false, true);
                case "xinggang": return new VaultService("杨星", "单笔限额", "给取款和转账增加单笔上限，独立于每日累计限额。", "设单笔上限", true);
                case "qigang": return new VaultService("温栖", "指定收款行", "只允许跨行汇给一家指定银行。取回交易现金不受影响。", "指定收款行", false, true);
                case "xizhou": return new VaultService("祁洲", "异行助储", "从本行向已设目标的银行划款，一次填满对方的目标差额。", "补齐对方目标", false, true);
                case "xianglin": return new VaultService("周桐", "月度收支", "汇总本自然月对本行的存取款和跨行收支。", "生成月报");
                case "xuesong": return new VaultService("陶松", "阶梯储蓄", "未来三个交易日依次存入设定金额的 1、2、3 倍。现金不足时跳过该期。", "开启三期", true);
                case "gaodi": return new VaultService("高岑", "全行盘点", "清点所有银行存款，显示有存款的户数和余额最高的银行。", "盘点存款");
                case "maitian": return new VaultService("麦禾", "三日封存", "封存本行一部分已有余额，三个交易日后自动释放。不能提前解除。", "封存三日", true);
                case "wuyu": return new VaultService("雾川", "收款暂停", "拒收新存款和转入款。已存资金仍能取出或转走。", "暂停收款");
                case "maodian": return new VaultService("齐钧", "余款划转", "填入希望留下的余额，把本行超出的存款一次性转给指定银行。", "划转余款", true, true);
                case "yehang": return new VaultService("顾夜", "夜间回款", "开盘时将上个交易日本行的正净流入退回交易现金。", "开启回款");
                case "yanli": return new VaultService("唐粒", "微额储蓄", "按当前可用现金的百分之一存入本行，取整到分。", "存下百分之一");
                case "zhichuan": return new VaultService("江帆", "达标寄送", "先设置本行目标。开盘时若余额达标，向指定银行转出目标金额一次。", "开启寄送", false, true);
                case "huisheng": return new VaultService("丁鸣", "复用转账", "按本行上一笔成功转账的收款行和金额再次汇出。会重新核验余额和限额。", "再次转账");
                case "qianceng": return new VaultService("陆浅", "现金补差", "填入希望持有的可用现金金额，仅从本行取出差额。", "补足现金", true);
                case "shalou": return new VaultService("时简", "限时止付", "暂停所有取款和转出，两个交易日后自动恢复。期间仍可收款。", "暂停两日");
                case "lianshang": return new VaultService("邵铭", "流水核验", "核对最近 120 条流水的余额衔接，生成随资金变动更新的回执编号。", "核验流水");
                case "guanhai": return new VaultService("贺海", "多目标分配", "用指定额度帮助其他银行达成储蓄目标。按银行目录顺序逐户补齐，多余部分留在本行。", "分配存款", true);
                default: return new VaultService("值班柜员", "日结核对", "核对当日入账、支出和开盘余额。", "核对今日");
            }
        }
    }
}
