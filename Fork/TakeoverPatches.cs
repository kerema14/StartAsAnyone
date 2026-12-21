using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterCreationContent;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Library;

namespace StartAsAnyone
{
    [HarmonyPatch(typeof(CharacterCreationManager), nameof(CharacterCreationManager.ApplyFinalEffects))]
    static class TakeoverStart
    {
        internal static int lordGold = -1;

        // runs before keremas prefix, so the party exists by the time setPlayerToLord switches to him
        [HarmonyPrefix, HarmonyPriority(Priority.First)]
        static void PrepareLordForTakeover()
        {
            lordGold = -1;
            Hero lord = SubModule.heroToBeSet;
            if (!SubModule.startAsAnyone || lord == null) return;

            StartAsAnyoneApplier.UndoPreview();
            lordGold = lord.Gold;
            StartAsAnyoneApplier.SpawnParty(lord);
        }

        [HarmonyPostfix]
        static void TrimAndShipLordParty()
        {
            if (!SubModule.startAsAnyone) return;

            try
            {
                var party = MobileParty.MainParty;
                PartyProvisions.TrimToSizeLimit(party);
                PartyProvisions.TrimHerd(party);
                PartyProvisions.GrantShips(party, Hero.MainHero);
            }
            catch (Exception exception)
            {
                // the takeover already happened, a fat party beats a crash on the last click
                Debug.Print("SAAF: couldnt tidy the party, " + exception);
            }
        }
    }

    // rulers keep their gold, FinalizeCharacterCreationState was setting the lord to 1000
    // kerema: your main does this too, the picker shows their gold then you get 1000
    [HarmonyPatch(typeof(CharacterCreationState), nameof(CharacterCreationState.FinalizeCharacterCreationState))]
    static class KeepLordGold
    {
        [HarmonyPostfix]
        static void RestoreLordGold()
        {
            if (SubModule.startAsAnyone && TakeoverStart.lordGold >= 0 && Hero.MainHero != null)
                Hero.MainHero.Gold = TakeoverStart.lordGold;
            TakeoverStart.lordGold = -1;
        }
    }

    // 1.5 start types are for a fresh character. on a takeover they wipe the lords inventory and pile
    // gold/troops/fiefs on top. war sails has its own handler (fleet admiral, merchant venturer,
    // personal ship) so both get skipped. neither exists on 1.4
    // kerema: its silent rn, a message saying it got skipped would be nice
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
    }
}
