using System;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Core.ViewModelCollection.ImageIdentifiers;
using TaleWorlds.Library;

namespace StartAsAnyone
{
    /// <summary>
    /// For steps the player can do without. Overhaul mods can ship lords, fiefs and skills with
    /// missing names or gear, and a lot of the game's own code throws on those.
    /// </summary>
    internal static class Guard
    {
        /// <summary>Runs the step. If it throws, logs why and carries on without it.</summary>
        public static void Try(string what, Action step)
        {
            try
            {
                step();
            }
            catch (Exception exception)
            {
                Debug.Print("StartAsAnyone: skipped " + what + ", " + exception);
            }
        }

        /// <summary>The hero's portrait, or a blank one when it cannot be built.</summary>
        public static CharacterImageIdentifierVM PortraitOf(Hero? hero)
        {
            CharacterCode code = CharacterCode.CreateEmpty();
            if (hero?.CharacterObject != null)
            {
                Try("portrait of " + hero.StringId, () => code = CharacterCode.CreateFrom(hero.CharacterObject));
            }
            return new CharacterImageIdentifierVM(code);
        }

        public static void ShowHeroTooltip(Hero? hero)
        {
            if (hero != null && Campaign.Current != null)
            {
                Try("tooltip of " + hero.StringId,
                    () => InformationManager.ShowTooltip(typeof(Hero), new object[] { hero, false }));
            }
        }
    }
}
