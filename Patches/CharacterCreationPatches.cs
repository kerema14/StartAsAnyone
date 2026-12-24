using HarmonyLib;
using SandBox.GauntletUI.CharacterCreation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.CharacterCreationContent;
using TaleWorlds.CampaignSystem.Extensions;
using TaleWorlds.CampaignSystem.GameState;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;

namespace StartAsAnyone
{
    [HarmonyPatch(typeof(CharacterCreationManager), nameof(CharacterCreationManager.GoToStage))]
    public static class GoToStage_SimplePatch
    {
        [HarmonyPrefix]
        public static void Prefix(CharacterCreationManager __instance, int stageIndex)
        {
            // Temporarily set _furthestStageIndex to allow any stage
            if(SubModule.startAsAnyone)
            {
                var furthestField = Traverse.Create(__instance).Field<int>("_furthestStageIndex");
                if (stageIndex > furthestField.Value)
                {
                    furthestField.Value = stageIndex;
                }
            }

        }
    }

    [HarmonyPatch(typeof(CharacterCreationManager), nameof(CharacterCreationManager.ApplyFinalEffects))]
    public static class CharacterCreation_ApplyFinalEffects_Patch
    {
        // Replaces the original on a takeover; a new character goes through it untouched.
        static bool Prefix(CharacterCreationManager __instance)
        {
            if (!SubModule.startAsAnyone)
            {
                return true;
            }
            setPlayerToLord(__instance);
            return false;
        }
        private static void setPlayerToLord(CharacterCreationManager cc)
        {
            Hero? hero = SubModule.heroToBeSet;




            if (hero == null)
            {
                List<Hero> kingdomLeaders = new List<Hero>();
                List<Hero> factionLeaders = new List<Hero>();
                List<Hero> clanLeaders = new List<Hero>();
                List<Hero> nonLeaders = new List<Hero>();

                // Loop through all heroes and add them to the selection list
                foreach (Hero hero1 in Hero.AllAliveHeroes)
                {
                    if (hero1.IsFactionLeader)
                    {
                        factionLeaders.Add(hero1);
                    }
                    else if (hero1.IsClanLeader)
                    {
                        clanLeaders.Add(hero1);
                    }
                    else if (hero1.Clan != null)
                    {
                        nonLeaders.Add(hero1);
                    }
                }
                List<Hero> all = kingdomLeaders.Concat(factionLeaders).Concat(clanLeaders).Concat(nonLeaders).ToList();
                hero = all.GetRandomElement();
            }

            StartAsAnyoneApplier.UndoPreview();
            KeepLordGold.lordGold = hero.Gold;
            fillMissingCulture(hero);
            StartAsAnyoneApplier.SpawnParty(hero);

            List<Hero> friendsOfHero = new List<Hero>();
            foreach (Hero fhero in Hero.AllAliveHeroes)
            {
                if (Math.Abs(hero.GetRelation(fhero)) > 0) {  friendsOfHero.Add(fhero);}
            }

            SubModule.heroBirthday = hero.BirthDay;
            SubModule.heroWeight = hero.Weight;
            SubModule.heroBuild = hero.Build;
            SubModule.heroStaticBodyProperties = hero.StaticBodyProperties;
            SubModule.heroInit = true;

            Hero.MainHero.Culture = hero.Culture;
            Clan originalClan = Hero.MainHero.Clan;
            ChangePlayerCharacterAction.Apply(hero);
            Campaign.Current.SetPropertyValue("PlayerDefaultFaction", hero.Clan);
            MobileParty.MainParty.ItemRoster.Clear();
            DestroyClanAction2.Apply(originalClan);

            Guard.Try("clan colours", () => setClanColors(Hero.MainHero.Clan));



            //IsUnderMercenaryService





            foreach (Hero hero1 in originalClan.Heroes)
            {
                //get rid of the hero
                Campaign.Current.CampaignObjectManager.CallMethod("UnregisterDeadHero", new object[] { hero1 });
                //get rid of associated CO : stops them from showing in the encyclopedia
                Campaign.Current.ObjectManager.UnregisterObject(hero1.CharacterObject);
            }

            //finally remove the clan
            //there's a banner notification that shows up to notify of the clan being destroyed
            Campaign.Current.CampaignObjectManager.CallMethod("RemoveClan", new object[] { originalClan });
            MapState mapState;
            if ((mapState = GameStateManager.Current.ActiveState as MapState) != null)
            {
                //this eventually calles MapCameraView.ResetCamera which in turn calls MCV.TeleportCameraToMainParty
                mapState.Handler?.ResetCamera(true, true);
                //is this necessary? it also calls MapCameraView.TCTMP once it goes through intermediary methods
                mapState.Handler?.TeleportCameraToMainParty();
            }
            MobileParty heroParty = MobileParty.MainParty;

            Guard.Try("village goods", () => addNearbyVillageGoods(heroParty));
            Guard.Try("food", () => addFood(heroParty));
            foreach(Hero hero3 in friendsOfHero)
            {
                hero3.SetHasMet();
            }


        }

        // The game reads the culture of the player and of the player's clan all over the place without
        // checking it, starting with the troops of a new party and the map bar.
        private static void fillMissingCulture(Hero hero)
        {
            hero.Culture ??= hero.Clan?.Culture ?? hero.Clan?.Kingdom?.Culture ?? Hero.MainHero.Culture;
            if (hero.Clan != null)
            {
                hero.Clan.Culture ??= hero.Culture;
            }
        }

        // Same rule the game stocks a new lord party with (HeroSpawnCampaignBehavior.GiveInitialItemsToParty):
        // only villages within two days' travel count, and closer ones give more. Counting the whole
        // map handed out more horses than men and slowed the party down.
        private static void addNearbyVillageGoods(MobileParty heroParty)
        {
            float range = 2f * Campaign.Current.EstimatedAverageLordPartySpeed * CampaignTime.HoursInDay;
            float sizeFactor = (heroParty.MemberRoster.TotalManCount + 2f) / 200f;
            foreach (Settlement settlement in Campaign.Current.Settlements)
            {
                if (!settlement.IsVillage)
                {
                    continue;
                }
                float distance = Campaign.Current.Models.MapDistanceModel.GetDistance(
                    heroParty, settlement, false, heroParty.NavigationCapability, out _);
                if (!(distance < range))
                {
                    continue;
                }
                foreach (ValueTuple<ItemObject, float> production in settlement.Village.VillageType.Productions)
                {
                    ItemObject item = production.Item1;
                    bool isRidingHorse = item.ItemType == ItemObject.ItemTypeEnum.Horse
                        && item.HorseComponent != null && item.HorseComponent.IsRideable && !item.HorseComponent.IsPackAnimal;
                    float weight = isRidingHorse ? 7f : (item.IsFood ? 0.1f : 0f);
                    int amount = MBRandom.RoundRandomized(weight * production.Item2 * (1f - distance / range) * sizeFactor);
                    if (amount > 0)
                    {
                        heroParty.ItemRoster.AddToCounts(item, amount);
                    }
                }
            }
        }

        private static void addFood(MobileParty heroParty)
        {
            foreach (TroopRosterElement troopRosterElement in heroParty.MemberRoster.GetTroopRoster())
            {
                int troopcount = troopRosterElement.Number;
                heroParty.ItemRoster.AddToCounts(DefaultItems.Grain, ((int)Math.Sqrt(troopRosterElement.Character.Tier)) * ((int)(troopcount/2)));
                heroParty.ItemRoster.AddToCounts(DefaultItems.Meat, (int)(troopcount/3));
            }
        }

        public static void setClanColors(Clan clan)
        {


            clan.Color = clan.Banner.GetSecondaryColor();
            clan.Color2 = clan.Banner.GetFirstIconColor();

            //clan.color = clan.Banner.GetFirstIconColor();
            //clan.AlternativeColor2 = clan.Banner.GetPrimaryColor();



        }

    }


    // FinalizeCharacterCreationState sets the main hero's gold to 1000, which is meant for a new character.
    [HarmonyPatch(typeof(CharacterCreationState), nameof(CharacterCreationState.FinalizeCharacterCreationState))]
    static class KeepLordGold
    {
        internal static int lordGold = -1;

        [HarmonyPostfix]
        static void RestoreLordGold()
        {
            if (SubModule.startAsAnyone && lordGold >= 0)
            {
                Hero.MainHero.Gold = lordGold;
                SkipStartType.TellPlayer();
            }
            lordGold = -1;
        }
    }

    // The 1.5 start types (king, trader, beggar...) are for a new character. On a takeover they would
    // clear the lord's inventory and hand out gold, troops and fiefs. War Sails has its own handler.
    [HarmonyPatch]
    static class SkipStartType
    {
        static readonly string[] StartTypeHandlers =
        {
            "TaleWorlds.CampaignSystem.CampaignBehaviors.CampaignAdvancedStartingPlayerOptionsCampaignBehavior:OnCharacterCreationIsOver",
            "NavalDLC.CampaignBehaviors.NavalAdvancedStartingPlayerOptionsCampaignBehavior:OnCharacterCreationIsOver",
        };

        static IEnumerable<MethodBase> TargetMethods() =>
            StartTypeHandlers.Select(name => (MethodBase)AccessTools.Method(name)).Where(method => method != null);

        static bool Prepare() => TargetMethods().Any();

        [HarmonyPrefix]
        static bool OnlyForNewCharacters() => !SubModule.startAsAnyone;

        internal static void TellPlayer()
        {
            string? startType = Campaign.Current?.AdvancedStartData?.GetStartType();
            if (!string.IsNullOrEmpty(startType) && startType != "default")
            {
                InformationManager.DisplayMessage(new InformationMessage(
                    new TextObject("{=SAA_start_type_skipped}The start type you picked only works for a new character, so it was skipped.").ToString()));
            }
        }
    }


    [HarmonyPatch(typeof(CharacterCreationOptionsStageView), nameof(CharacterCreationOptionsStageView.PreviousStage))]
    public class CharacterCreationOptionsStageViewPatch
    {
        // This is a prefix patch that completely replaces the original method
        static bool Prefix(CharacterCreationOptionsStageView __instance)
        {
            if (!SubModule.startAsAnyone)
            {
                return true;
            }

            // Call the RemoveMount method from the original class
            MethodInfo removeMount = AccessTools.Method(typeof(CharacterCreationOptionsStageView), "RemoveMount");
            removeMount?.Invoke(__instance, null);

            // `as` rather than an exact type check: another mod may subclass the state.
            if (GameStateManager.Current?.ActiveState is CharacterCreationState ccs
                && ccs.CharacterCreationManager != null)
            {
                ccs.CharacterCreationManager.GoToStage(SubModule.stageIndex);
                return false;
            }

            // Could not reach our stage; let the original run so the player is not stuck.
            return true;
        }
    }
}
