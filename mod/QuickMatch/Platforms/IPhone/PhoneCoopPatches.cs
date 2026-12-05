using System.Threading.Tasks;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Runs;
using QuickMatch.Matchmaking;

namespace QuickMatch.Patches;

// The phone's Host and Join (PhoneCoop); its Load goes through RunPatches.LoadHosting.
[PatchFeature(GameFeature.Regroup)]
public static class PhoneCoopPatches
{
    [HarmonyPatch(typeof(NMultiplayerHostSubmenu), nameof(NMultiplayerHostSubmenu.StartHostAsync))]
    public static class NewRunHost
    {
        public static bool Prefix(GameMode gameMode, bool isCustom, Control loadingOverlay, NSubmenuStack stack, ref Task __result)
        {
            if (!Matchmaker.IsAvailable || StartScreens.FromGame(gameMode, isCustom) is not { } mode)
            {
                return true;
            }
            __result = Regroup.HostPhoneNewRunAsync(mode, loadingOverlay, stack);
            return false;
        }
    }

    [HarmonyPatch(typeof(NMultiplayerSubmenu), "OpenJoinFriendsScreen")]
    public static class Join
    {
        public static bool Prefix() => !Matchmaker.StartPhoneJoin();
    }
}
