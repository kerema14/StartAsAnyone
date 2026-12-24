using System;
using HarmonyLib;
using Helpers;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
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
            ShowLordInPreview(hero);
        }

        // the options screen draws the main hero, so it wears the lords look until we commit
        // kerema: this swapped the whole CharacterObject and spawned the lords party on Begin,
        // so backing out left both behind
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
            // a different main hero means a different campaign, leave that one alone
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

        internal static void SpawnParty(Hero hero)
        {
            if (hero.Clan == null)
            {
                return;
            }

            // riding in someone elses party would start you as a passenger in it
            MobileParty? currentParty = hero.PartyBelongedTo;
            if (currentParty != null)
            {
                if (currentParty.LeaderHero == hero)
                {
                    return;
                }
                currentParty.MemberRoster.AddToCounts(hero.CharacterObject, -1);
            }

            if (hero.GovernorOf != null)
            {
                ChangeGovernorAction.RemoveGovernorOf(hero);
            }

            // Landless clans start next to a kinsman rather than in a stranger's town.
            if (hero.Clan.Kingdom == null)
            {
                foreach (Hero kin in hero.Clan.Heroes)
                {
                    if (kin?.PartyBelongedTo != null)
                    {
                        MobilePartyHelper.SpawnLordParty(hero, kin.PartyBelongedTo.Position, 30f);
                        return;
                    }
                }
            }

            Settlement? home = hero.HomeSettlement;
            if (home != null && home.MapFaction == hero.MapFaction)
            {
                MobilePartyHelper.SpawnLordParty(hero, home);
                return;
            }
            if (hero.MapFaction?.FactionMidSettlement != null)
            {
                MobilePartyHelper.SpawnLordParty(hero, hero.MapFaction.FactionMidSettlement);
                return;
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
            if (fallback != null)
            {
                MobilePartyHelper.SpawnLordParty(hero, fallback);
            }
        }
    }
}
