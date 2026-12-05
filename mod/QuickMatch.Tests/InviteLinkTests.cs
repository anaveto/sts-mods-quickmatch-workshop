using System.Collections.Generic;
using QuickMatch.Matchmaking;
using QuickMatch.Steam;
using Xunit;

namespace QuickMatch.Tests;

public class InviteLinkTests
{
    private static readonly (string Version, string Db, string Mods) Local = ("v0.113.1", "123", "none");

    private static Dictionary<string, string> Lobby(string voice = LobbyKeys.VoiceOn) => new()
    {
        [LobbyKeys.Proto] = LobbyKeys.ProtoValue,
        [LobbyKeys.Mode] = LobbyKeys.ModeStandard,
        [LobbyKeys.Voice] = voice,
        [LobbyKeys.Size] = "3",
        [LobbyKeys.Ascension] = "4",
        [LobbyKeys.Version] = Local.Version,
        [LobbyKeys.Db] = Local.Db,
        [LobbyKeys.Mods] = Local.Mods,
        [LobbyKeys.Link] = LobbyKeys.LinkMixed,
    };

    private static (LinkVerdict Verdict, LinkLobby Lobby) Read(
        Dictionary<string, string> data, bool voiceChoice = true, int maxAscension = 10, bool blitzUnlocked = true) =>
        LinkPolicy.Read(data, Local, mode => mode != RunMode.Blitz || blitzUnlocked, _ => maxAscension, voiceChoice);

    [Fact]
    public void TheLinkIsSteamsJoinLobbyLinkForTheGame()
    {
        Assert.Equal("steam://joinlobby/2868840/109775242500000077/76561198000000001", LinkPolicy.InviteLink(109775242500000077, 76561198000000001));
    }

    [Fact]
    public void AnInviteLinkGivesBackItsLobby()
    {
        Assert.Equal(109775242500000077UL, LinkPolicy.ParseInviteLink(" " + LinkPolicy.InviteLink(109775242500000077, 76561198000000001) + "\n"));
        Assert.Equal(109775242500000077UL, LinkPolicy.ParseInviteLink("steam://joinlobby/2868840/109775242500000077"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("steam://joinlobby/646570/109775242500000077/76561198000000001")]
    [InlineData("steam://joinlobby/2868840/0/76561198000000001")]
    [InlineData("steam://joinlobby/2868840/-5/76561198000000001")]
    [InlineData("steam://joinlobby/2868840/abc/76561198000000001")]
    [InlineData("see steam://joinlobby/2868840/109775242500000077/76561198000000001")]
    public void OtherTextIsNoInviteLink(string? text)
    {
        Assert.Null(LinkPolicy.ParseInviteLink(text));
    }

    [Theory]
    [InlineData(null, null, true, nameof(PeerAdmission.Guest))]
    [InlineData("BetterMaps-v1", "QuickMatchPlus-v1", true, nameof(PeerAdmission.Guest))]
    [InlineData(null, null, false, nameof(PeerAdmission.GuestsUnavailable))]
    [InlineData("QuickMatch-v1", null, true, nameof(PeerAdmission.QuickMatch))]
    [InlineData(null, "QuickMatch-v1", false, nameof(PeerAdmission.QuickMatch))]
    [InlineData("QuickMatch-v2", null, true, nameof(PeerAdmission.OtherRelease))]
    [InlineData(null, "QuickMatch-v2", false, nameof(PeerAdmission.OtherRelease))]
    public void TheHandshakeAdmitsGuestsOnlyOnAnOpenSocketRoute(string? otherMod, string? gameplayMod, bool acceptsSocketGuest, string expected)
    {
        string? remote = LinkPolicy.QuickMatchRelease(otherMod == null ? null : [otherMod],
            gameplayMod == null ? null : [gameplayMod], "QuickMatch");
        Assert.Equal(expected, LinkPolicy.Admit("QuickMatch-v1", remote, acceptsSocketGuest).ToString());
    }

    [Fact]
    public void ALobbyWithoutTheProtocolIsLeftToTheGamesOwnJoin()
    {
        Dictionary<string, string> friends = Lobby();
        friends.Remove(LobbyKeys.Proto);

        Assert.Equal(LinkVerdict.NotQuickMatch, Read(friends).Verdict);
    }

    [Fact]
    public void AnOpenLobbyOfTheSameReleaseIsJoinedWithItsModeSizeAndAscension()
    {
        (LinkVerdict verdict, LinkLobby lobby) = Read(Lobby());

        Assert.Equal(LinkVerdict.Join, verdict);
        Assert.Equal(new LinkLobby(RunMode.Standard, 3, false, 4, true, HostOffersSockets: true), lobby);
    }

    [Fact]
    public void AnAnySizeLobbyIsJoinedAsAnySize()
    {
        Dictionary<string, string> data = Lobby();
        data[LobbyKeys.Size] = LobbyKeys.SizeAny;

        LinkLobby lobby = Read(data).Lobby;

        Assert.True(lobby.AnySize);
        Assert.Equal(MatchPolicy.AnySizeMax, lobby.Size);
    }

    [Theory]
    [InlineData(LobbyKeys.Proto, "21")]
    [InlineData(LobbyKeys.Link, "")]
    [InlineData(LobbyKeys.Link, "sockets")]
    [InlineData(LobbyKeys.Mode, "endless")]
    [InlineData(LobbyKeys.Size, "")]
    public void ALobbyOfAnotherReleaseIsRefused(string key, string value)
    {
        Dictionary<string, string> data = Lobby();
        data[key] = value;

        Assert.Equal(LinkVerdict.OtherRelease, Read(data).Verdict);
    }

    [Theory]
    [InlineData(LobbyKeys.LinkMixed, true)]
    [InlineData(LobbyKeys.LinkChat, false)]
    public void AnInviteKeepsTheHostsAdvertisedRoute(string link, bool hostOffersSockets)
    {
        Dictionary<string, string> data = Lobby();
        data[LobbyKeys.Link] = link;

        (LinkVerdict verdict, LinkLobby lobby) = Read(data);

        Assert.Equal(LinkVerdict.Join, verdict);
        Assert.Equal(hostOffersSockets, lobby.HostOffersSockets);
    }

    [Theory]
    [InlineData(LobbyKeys.Version, "v0.111.1")]
    [InlineData(LobbyKeys.Db, "456")]
    [InlineData(LobbyKeys.Mods, "abc")]
    public void ALobbyOfAnotherGameVersionOrGameplayModsIsRefused(string key, string value)
    {
        Dictionary<string, string> data = Lobby();
        data[key] = value;

        Assert.Equal(LinkVerdict.OtherGame, Read(data).Verdict);
    }

    [Fact]
    public void ALobbyInAModeNotUnlockedIsRefused()
    {
        Dictionary<string, string> data = Lobby();
        data[LobbyKeys.Mode] = LobbyKeys.ModeBlitz;

        Assert.Equal(LinkVerdict.ModeLocked, Read(data, blitzUnlocked: false).Verdict);
        Assert.Equal(LinkVerdict.Join, Read(data).Verdict);
    }

    [Fact]
    public void ALobbyAboveThePlayersHighestAscensionIsRefused()
    {
        Assert.Equal(LinkVerdict.AscensionTooHigh, Read(Lobby(), maxAscension: 3).Verdict);
        Assert.Equal(LinkVerdict.Join, Read(Lobby(), maxAscension: 4).Verdict);
    }

    // A player who did not choose voice is never heard, also in a voice lobby they followed a link to.
    [Theory]
    [InlineData(LobbyKeys.VoiceOn, true, true)]
    [InlineData(LobbyKeys.VoiceOn, false, false)]
    [InlineData(LobbyKeys.VoiceOff, true, false)]
    [InlineData(LobbyKeys.VoiceOff, false, false)]
    public void ALinkJoinerHasVoiceOnlyIfTheLobbyAndThePlayerChoseIt(string lobbyVoice, bool choice, bool voice)
    {
        Assert.Equal(voice, Read(Lobby(lobbyVoice), voiceChoice: choice).Lobby.Voice);
    }
}
