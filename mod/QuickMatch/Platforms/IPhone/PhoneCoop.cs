using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Saves;
using QuickMatch.Localization;
using QuickMatch.Lobby;
using QuickMatch.Steam;
using QuickMatch.Transport;
using QuickMatch.Ui;

namespace QuickMatch.Matchmaking;

// A phone has no Steam sockets, so the game's own Host, Load and Join cannot reach another player there. Its Load
// reopens any saved co-op run as a resume lobby that lists each of the run's players, its Host opens a lobby-chat
// lobby with an invite link to copy, and its Join finds the saved run that lists this player or joins the copied link.
internal static partial class Regroup
{
    public static string? PhoneSavedRunKey(SerializableRun save) =>
        Matchmaker.IsAvailable && save.Players.Count > 1 && StartScreens.FromGame(save.GameMode, GameVersions.IsCustom(save)) != null
            ? RunRecord.KeyOf(save) : null;

    public static async Task HostPhoneSavedRunAsync(SerializableRun run, string key)
    {
        RunRecord.RestoreGuests(key, RunRecord.LocalPlayerId(), run.Players.Select(p => p.NetId).ToList(), false, []);
        await HostSavedRunAsync(run, key);
    }

    // As NMultiplayerHostSubmenu.StartHostAsync does, with a lobby-chat host in place of the game's Steam one.
    public static async Task HostPhoneNewRunAsync(RunMode mode, Control loadingOverlay, NSubmenuStack stack)
    {
        loadingOverlay.Visible = true;
        try
        {
            var netService = new QuickMatchHostService();
            NetErrorInfo? error = await netService.StartQuickMatchHost(4, false);
            if (error.HasValue)
            {
                MainFile.Logger.Warn($"could not host a new run: {error.Value.GetReason()}");
                if (NErrorPopup.Create(error.Value) is { } popup)
                {
                    NModalContainer.Instance?.Add(popup);
                }
                return;
            }
            if (netService.LobbyId is not { } lobby)
            {
                netService.Disconnect(NetError.InternalError);
                MainFile.Logger.Warn("new run host has no lobby");
                return;
            }
            NSubmenu screen = StartScreens.Host(stack, mode, netService, 4);
            stack.Push(screen);
            LobbyBackend.Current.SetJoinable(lobby, true);
            bool isPublic = LobbyBackend.Current.SetKind(lobby, LobbyKind.Public);
            SavedInviteButton.Add(screen, lobby, netService.NetId);
            MainFile.Logger.Info($"hosting a new {MatchMode.Text(mode)} run in lobby {lobby} public={isPublic}");
        }
        finally
        {
            loadingOverlay.Visible = false;
        }
    }
}

internal static partial class Matchmaker
{
    // False when Quick Match cannot run the join, so the game's own Join screen opens.
    public static bool StartPhoneJoin()
    {
        if (!IsAvailable || State != MatchState.Idle)
        {
            return false;
        }
        QuickMatchHub.OpenForRejoin();
        SearchStartedByPlayer();
        _cts = new CancellationTokenSource();
        int gen = ++_generation;
        CancellationToken ct = _cts.Token;
        SetState(MatchState.Rejoining, "join from the menu");
        _ = RunAsync(gen, ct, () => PhoneJoinAsync(ct), "join from the menu");
        return true;
    }

    private static async Task PhoneJoinAsync(CancellationToken ct)
    {
        QuickMatchHub.ShowStatus(Loc.Get("QUICKMATCH.rejoin_waiting"));
        foreach ((ulong lobby, string key) in await LobbySearch.FindSeatAsync(RunRecord.LocalPlayerId(), ct))
        {
            if (await TryJoinResumeAsync(lobby, key, false, ct, []))
            {
                return;
            }
        }
        if (LinkPolicy.ParseInviteLink(DisplayServer.ClipboardGet()) is { } linked)
        {
            LobbyLinks.Remember(linked, offersSockets: false);
            if (await TryJoinOpenLobbyAsync(linked, ct))
            {
                return;
            }
        }
        Reset("nothing to join");
        QuickMatchHub.ShowStatus(Loc.Get("QUICKMATCH.PHONE.join_none"));
    }

    // A lobby still choosing characters, entered as the game's Join does.
    private static async Task<bool> TryJoinOpenLobbyAsync(ulong lobbyId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        QuickMatchHub.ShowStatus(Loc.Get("QUICKMATCH.joining"));
        if (await ConnectAsync(lobbyId, ct) is not { } connected)
        {
            return false;
        }
        (JoinFlow flow, JoinResult result, _) = connected;
        try
        {
            ct.ThrowIfCancellationRequested();
            if (result.sessionState != RunSessionState.InLobby || StartScreens.FromGame(result.gameMode, GameVersions.IsCustom(result)) is not { } mode
                || !result.joinResponse.HasValue)
            {
                MainFile.Logger.Info($"join {lobbyId}: not an open lobby (state={result.sessionState} mode={result.gameMode} custom={GameVersions.IsCustom(result)})");
                flow.NetService.Disconnect(result.sessionState == RunSessionState.Running ? NetError.RunInProgress : NetError.Quit);
                return false;
            }
            NMainMenuSubmenuStack stack = Stack() ?? throw new InvalidOperationException("main menu is gone");
            NSubmenu screen = StartScreens.Join(stack, mode, flow.NetService, result.joinResponse.Value);
            Reset("joined from an invite link");
            stack.Push(screen);
            MainFile.Logger.Info($"joined lobby {lobbyId} from an invite link");
            return true;
        }
        catch
        {
            if (flow.NetService.IsConnected)
            {
                flow.NetService.Disconnect(NetError.Quit);
            }
            throw;
        }
    }
}
