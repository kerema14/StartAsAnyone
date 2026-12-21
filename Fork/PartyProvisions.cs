using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Naval;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace StartAsAnyone
{
    internal static class PartyProvisions
    {
        static bool? warSails;

        // cut big lord parties down to your party limit
        internal static void TrimToSizeLimit(MobileParty party)
        {
            if (party == null) return;
            var roster = party.MemberRoster;
            int extra = roster.TotalManCount - party.Party.PartySizeLimit;
            int healthy = roster.TotalRegulars - roster.TotalWoundedRegulars;
            if (extra > 0 && healthy > 0)
                roster.RemoveNumberOfNonHeroTroopsRandomly(Math.Min(extra, healthy));
        }

        // max one animal per man or the party crawls
        // kerema: the extras come from your village top up in setPlayerToLord, capping it there would work too
        internal static void TrimHerd(MobileParty party)
        {
            if (party == null) return;
            var items = party.ItemRoster;
            int spareHorses = Math.Max(0, items.NumberOfMounts - party.Party.NumberOfMenWithoutHorse);
            int extra = items.NumberOfLivestockAnimals + items.NumberOfPackAnimals + spareHorses - party.MemberRoster.TotalManCount;

            extra = DropItems(items, extra, item => item.IsAnimal);
            extra = DropItems(items, extra, item => item.IsMountable && item.HorseComponent.IsPackAnimal);
            DropItems(items, Math.Min(extra, spareHorses), item => item.IsMountable);
        }

        static int DropItems(ItemRoster items, int count, Func<ItemObject, bool> matches)
        {
            for (int index = items.Count - 1; index >= 0 && count > 0; index--)
            {
                var element = items[index];
                var item = element.EquipmentElement.Item;
                if (item == null || !matches(item))
                    continue;
                int removed = Math.Min(count, element.Amount);
                items.AddToCounts(element.EquipmentElement, -removed);
                count -= removed;
            }
            return count;
        }

        // war sails: enough of your cultures warships to carry everyone, about 6 max. cogs dont count, nobody starts a war in a cog
        // kerema: the cap is a balance call, change it if you want
        internal static void GrantShips(MobileParty party, Hero hero)
        {
            if (party == null || hero?.Culture == null || !WarSailsLoaded())
                return;
            try
            {
                var hulls = hero.Culture.AvailableShipHulls.Where(hull => hull != null && !hull.IsTradeShip && hull.TotalCrewCapacity > 0).ToList();
                if (hulls.Count == 0)
                    return;

                int menWithoutBerth = party.MemberRoster.TotalManCount - party.Ships.Sum(ship => ship.TotalCrewCapacity);
                if (menWithoutBerth <= 0)
                    return;

                var clanHulls = hero.Clan?.DefaultPartyTemplate?.ShipHulls?.Select(stack => stack.ShipHull).Where(hull => hulls.Contains(hull)).ToList();
                if (clanHulls != null && clanHulls.Count > 0 && ShipsNeeded(clanHulls, menWithoutBerth) <= ShipsNeeded(hulls, menWithoutBerth))
                    hulls = clanHulls;

                hulls = hulls.OrderBy(hull => hull.TotalCrewCapacity).ToList();
                var biggest = hulls.Last();
                int maxNewShips = Math.Max(1, IdealShipCount(party) * 2 - party.Ships.Count);

                for (int added = 0; added < maxNewShips && menWithoutBerth > 0; added++)
                {
                    var hull = hulls.FirstOrDefault(candidate => candidate.TotalCrewCapacity >= menWithoutBerth) ?? biggest;
                    ChangeShipOwnerAction.ApplyByMobilePartyCreation(party.Party, new Ship(hull));
                    menWithoutBerth -= hull.TotalCrewCapacity;
                }
            }
            catch (Exception exception)
            {
                Debug.Print("SAAF: no starting ships, " + exception.Message);
            }
        }

        static int ShipsNeeded(List<ShipHull> hulls, int crew)
        {
            int biggest = hulls.Max(hull => hull.TotalCrewCapacity);
            return (crew + biggest - 1) / biggest;
        }

        static int IdealShipCount(MobileParty party)
        {
            try
            {
                int ideal = Campaign.Current.Models.PartyShipLimitModel.GetIdealShipNumber(party);
                return ideal > 0 ? ideal : 3;
            }
            catch
            {
                return 3;
            }
        }

        static bool WarSailsLoaded()
        {
            if (warSails == null)
                warSails = TaleWorlds.Engine.Utilities.GetModulesNames().Contains("NavalDLC");
            return warSails.Value;
        }
    }
}
