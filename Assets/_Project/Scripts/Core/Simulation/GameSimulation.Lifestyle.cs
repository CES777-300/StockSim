using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed partial class GameSimulation
    {
        readonly HashSet<string> _ownedAssets = new HashSet<string>();

        public IReadOnlyCollection<string> OwnedAssets => _ownedAssets;

        public int DeskLevel
        {
            get
            {
                int max = 0;
                foreach (string id in _ownedAssets)
                {
                    var item = LifestyleCatalog.Find(id);
                    if (item != null && item.DeskLevel > max)
                        max = item.DeskLevel;
                }
                return max;
            }
        }

        public string DeskName => LifestyleCatalog.DeskTitle(DeskLevel);

        public int Prestige
        {
            get
            {
                int sum = ProjectPrestige;
                foreach (string id in _ownedAssets)
                {
                    var item = LifestyleCatalog.Find(id);
                    if (item != null) sum += item.Prestige;
                }
                return sum;
            }
        }

        public Money AssetsResaleTotal
        {
            get
            {
                long sum = 0;
                foreach (string id in _ownedAssets)
                {
                    var item = LifestyleCatalog.Find(id);
                    if (item != null) sum += item.ResaleValue.Units;
                }
                return Money.FromUnits(sum);
            }
        }

        public int EffectiveResearchCooldown => DeskLevel >= 2 ? 2 : ResearchCooldownDays;

        public bool OwnsAsset(string id) => _ownedAssets.Contains(id);

        public CommandResult BuyAsset(string itemId)
        {
            Note(new BuyAssetCommand(itemId));
            var item = LifestyleCatalog.Find(itemId);
            if (item == null)
                return CommandResult.Fail("没有这项资产或席位升级");
            if (Imprisoned)
                return CommandResult.Fail("服刑期间无法购置资产");
            if (_ownedAssets.Contains(item.Id))
                return CommandResult.Fail("已拥有 " + item.Name);
            if (item.DeskLevel > 1 && DeskLevel < item.DeskLevel - 1)
                return CommandResult.Fail("请先完成上一级交易室升级");
            if (TradableSpendable.Units < item.Price.Units)
                return CommandResult.Fail("可用现金不足（需 " + item.Price.ToYuanString() + " 元）");

            if (CampaignV3) Inject(-item.Price);
            else Account.Cash -= item.Price;
            _ownedAssets.Add(item.Id);
            if (item.DeskLevel >= 3 && _career != null)
                _career.Credit = CreditGrade.A;
            else if (item.Prestige >= 30 && _career != null && _career.Credit != CreditGrade.A)
                _career.Credit = ComebackState.Better(_career.Credit);

            string message = "已购置「" + item.Name + "」，声望 +" + item.Prestige + "。";
            if (CareerProjects)
            {
                var offer = ProjectOffer.Find(item.Id);
                if (offer != null) message += offer.Contact + "发来了委托「" + offer.Title + "」。";
                LogCareer(message);
            }
            return CommandResult.Success(message);
        }

        public CommandResult SellAsset(string itemId)
        {
            Note(new SellAssetCommand(itemId));
            var item = LifestyleCatalog.Find(itemId);
            if (item == null || !_ownedAssets.Contains(item.Id))
                return CommandResult.Fail("尚未拥有该项资产");
            if (Imprisoned)
                return CommandResult.Fail("服刑期间无法处置资产");

            _ownedAssets.Remove(item.Id);
            Money cash = item.ResaleValue;
            Inject(cash);
            string message = "已紧急变卖「" + item.Name + "」，回收现金 " + cash.ToYuanString() + " 元。";
            if (CareerProjects)
            {
                LogCareer(message);
                if (ActiveProject?.Offer.Id == item.Id)
                    message += EndProject("相关资产已出售，委托终止，已付成本不退。");
            }
            return CommandResult.Success(message);
        }
    }
}
