using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Helpers;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Naval;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;

namespace StartAsAnyone
{
    /// <summary>
    /// Every campaign mutation the mod performs while the character creation screen is
    /// open. Kept out of the view models on purpose: a view model that edits the campaign
    /// fires at unpredictable times and is the first thing to break next to another mod.
    /// </summary>
    public static class StartAsAnyoneApplier
    {
        /// <summary>What the main hero looked like before the last screen borrowed the lord's look.</summary>
        private sealed class PlayerLook
        {
            public Hero Player = null!;
            public Equipment BattleEquipment = null!;
            public StaticBodyProperties BodyProperties;
            public CampaignTime BirthDay;
            public float Weight;
            public float Build;
            public bool IsFemale;
            public int Race;
        }

        private static PlayerLook? _lookBeforePreview;

        /// <summary>Remembers the player's choice. Safe to call only with a real hero. Nothing permanent happens until the campaign starts.</summary>
        public static void Apply(Hero? hero)
        {
            if (hero == null)
            {
                return;
            }

            UndoPreview();
            SubModule.heroToBeSet = hero;
            SubModule.startAsAnyone = true;
            Guard.Try("preview", () => ShowLordInPreview(hero));
        }

        // The options screen draws the main hero, so the main hero wears the lord's look until the
        // campaign starts. UndoPreview takes it off again when the player backs out.
        private static void ShowLordInPreview(Hero lord)
        {
            Hero player = Hero.MainHero;
            if (player?.CharacterObject == null || lord.CharacterObject == null)
            {
                return;
            }

            _lookBeforePreview = new PlayerLook
            {
                Player = player,
                BattleEquipment = player.BattleEquipment,
                BodyProperties = player.StaticBodyProperties,
                BirthDay = player.BirthDay,
                Weight = player.Weight,
                Build = player.Build,
                IsFemale = player.IsFemale,
                Race = player.CharacterObject.Race
            };
            WearLook(player, lord.BattleEquipment.Clone(), lord.StaticBodyProperties, lord.BirthDay,
                lord.Weight, lord.Build, lord.IsFemale, lord.CharacterObject.Race);
        }

        public static void UndoPreview()
        {
            PlayerLook? look = _lookBeforePreview;
            _lookBeforePreview = null;
            // A different main hero means a different campaign; leave that one alone.
            if (look == null || look.Player != Hero.MainHero)
            {
                return;
            }

            WearLook(look.Player, look.BattleEquipment, look.BodyProperties, look.BirthDay,
                look.Weight, look.Build, look.IsFemale, look.Race);
        }

        private static void WearLook(Hero player, Equipment battleEquipment, StaticBodyProperties bodyProperties,
            CampaignTime birthDay, float weight, float build, bool isFemale, int race)
        {
            AccessTools.Property(typeof(Hero), "_battleEquipment")?.SetValue(player, battleEquipment);
            player.StaticBodyProperties = bodyProperties;
            player.SetBirthDay(birthDay);
            player.Weight = weight;
            player.Build = build;
            AccessTools.Property(typeof(Hero), nameof(Hero.IsFemale))?.SetValue(player, isFemale);
            player.CharacterObject.Race = race;
        }

        /// <summary>
        /// Gives a lord who leads no party one of their own. Whenever this gives up, the game
        /// still creates an empty party for the player.
        /// </summary>
        internal static void SpawnParty(Hero hero)
        {
            MobileParty? currentParty = hero.PartyBelongedTo;
            if (currentParty != null)
            {
                if (currentParty.LeaderHero == hero)
                {
                    // Don't start in someone else's army, or still following the lord's old orders.
                    if (currentParty.Army != null && currentParty.Army.LeaderParty != currentParty)
                    {
                        Guard.Try("leaving the army", () => currentParty.Army = null);
                    }
                    currentParty.SetMoveModeHold();
                    return;
                }
                // Otherwise the campaign would start with the player as a passenger.
                currentParty.MemberRoster.AddToCounts(hero.CharacterObject, -1);
            }

            if (hero.GovernorOf != null)
            {
                ChangeGovernorAction.RemoveGovernorOf(hero);
            }

            Clan? clan = hero.Clan;
            if ((clan?.IsRebelClan == true ? clan.Culture?.RebelsPartyTemplate : clan?.DefaultPartyTemplate) == null)
            {
                return;
            }

            MobileParty? party = SpawnNearHome(hero);
            if (party != null)
            {
                Guard.Try("starting ships", () => GiveShips(party, hero));
            }
        }

        /// <summary>
        /// War Sails lords buy their ships while the campaign is being set up, so a party created
        /// now has none. Without War Sails the ideal ship count is zero and nothing happens.
        /// </summary>
        private static void GiveShips(MobileParty party, Hero hero)
        {
            int shipsLeft = Campaign.Current.Models.PartyShipLimitModel.GetIdealShipNumber(party);
            if (shipsLeft <= 0 || party.Ships.Count > 0 || hero.Culture?.AvailableShipHulls == null)
            {
                return;
            }

            List<ShipHull> warships = hero.Culture.AvailableShipHulls
                .Where(hull => hull != null && !hull.IsTradeShip && hull.TotalCrewCapacity > 0)
                .OrderBy(hull => hull.TotalCrewCapacity)
                .ToList();
            int menAshore = party.MemberRoster.TotalManCount;
            for (; warships.Count > 0 && shipsLeft > 0 && menAshore > 0; shipsLeft--)
            {
                ShipHull hull = warships.FirstOrDefault(h => h.TotalCrewCapacity >= menAshore) ?? warships.Last();
                ChangeShipOwnerAction.ApplyByMobilePartyCreation(party.Party, new Ship(hull));
                menAshore -= hull.TotalCrewCapacity;
            }
        }

        private static MobileParty? SpawnNearHome(Hero hero)
        {
            // Landless clans start next to a kinsman rather than in a stranger's town.
            if (hero.Clan.Kingdom == null)
            {
                foreach (Hero kin in hero.Clan.Heroes)
                {
                    if (kin?.PartyBelongedTo != null)
                    {
                        return MobilePartyHelper.SpawnLordParty(hero, kin.PartyBelongedTo.Position, 30f);
                    }
                }
            }

            Settlement? home = hero.HomeSettlement;
            if (home != null && home.MapFaction == hero.MapFaction)
            {
                return MobilePartyHelper.SpawnLordParty(hero, home);
            }
            if (hero.MapFaction?.FactionMidSettlement != null)
            {
                return MobilePartyHelper.SpawnLordParty(hero, hero.MapFaction.FactionMidSettlement);
            }

            Settlement? fallback = null;
            foreach (Settlement settlement in Settlement.All)
            {
                if (settlement?.Culture == hero.Culture)
                {
                    fallback = settlement;
                    break;
                }
            }
            fallback ??= Settlement.All?.GetRandomElement<Settlement>();
            return fallback != null ? MobilePartyHelper.SpawnLordParty(hero, fallback) : null;
        }
    }
}
