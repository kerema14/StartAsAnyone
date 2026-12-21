using System;
using System.Reflection;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;

namespace StartAsAnyone
{
    // 1.4 wants an Action here and 1.5 an Action<int>, so reflection and one dll runs on both
    // kerema: your main hooks it the 1.4 way so it wont build vs 1.5, this is the fix
    internal static class GameVersionShim
    {
        internal static void ListenCharacterCreationIsOver(object owner, Action callback)
        {
            try
            {
                var creationIsOverEvent = typeof(CampaignEvents).GetProperty("OnCharacterCreationIsOverEvent").GetValue(null);
                var addListener = creationIsOverEvent.GetType().GetMethod("AddNonSerializedListener");
                var listenerType = addListener.GetParameters()[1].ParameterType;

                Delegate listener = callback;
                if (listenerType == typeof(Action<int>))
                    listener = new Action<int>(_ => callback());
                addListener.Invoke(creationIsOverEvent, new object[] { owner, listener });
            }
            catch (Exception exception)
            {
                Debug.Print("SAAF: couldnt hook OnCharacterCreationIsOverEvent, " + exception.Message);
            }
        }
    }
}
