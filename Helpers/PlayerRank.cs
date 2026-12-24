using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;

namespace StartAsAnyone
{
    internal static class PlayerRank
    {
        /// <summary>
        /// True when the player is in a clan somebody else leads, which only this mod makes possible.
        /// Reads the player by hand because Hero.MainHero throws when there is no player character.
        /// </summary>
        public static bool FollowsAnotherLeader
        {
            get
            {
                Hero? player = (Game.Current?.PlayerTroop as CharacterObject)?.HeroObject;
                return player?.Clan != null && player.Clan.Leader != player;
            }
        }
    }
}
