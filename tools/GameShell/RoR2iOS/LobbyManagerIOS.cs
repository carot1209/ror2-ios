// Sảnh chơi bản iOS: chỉ chơi một mình, không có sảnh mạng. Mọi nút mạng bị ẩn qua MPFeatures.None.
using System;
using RoR2;
using PlatformID = RoR2.PlatformID;

namespace RoR2iOS
{
    public class LobbyManagerIOS : LobbyManager
    {
        public override int calculatedTotalPlayerCount { get; protected set; }
        public override int calculatedExtraPlayersCount { get; protected set; }
        public override bool isInLobby { get => false; protected set { } }
        public override bool ownsLobby { get => false; protected set { } }
        public override bool IsBusy { get => false; set { } }
        public override bool hasMinimumPlayerCount => true;
        public override LobbyType currentLobbyType { get; set; }
        public override LobbyData newestLobbyData { get; protected set; } = new LobbyData();

        public override MPFeatures GetPlatformMPFeatureFlags() => MPFeatures.None;
        public override MPLobbyFeatures GetPlatformMPLobbyFeatureFlags() => MPLobbyFeatures.None;
        public override int GetLobbyMemberPlayerCountByIndex(int memberIndex) => 0;
        public override void CreateLobby() { }
        public override string GetLobbyID() => string.Empty;
        public override void LeaveLobby() { }
        public override void JoinLobby(PlatformID join) { }
        public override void OnStartPrivateGame() { }
        public override void OnMultiplayerMenuEnabled(Action<PlatformID> onLobbyLeave) { }
        public override void AutoMatchmake() { }
        public override void ToggleQuickplay() { }
        public override void OnCutoffTimerComplete() { }
        public override bool ShouldEnableQuickplayButton() => false;
        public override bool IsLobbyOwner(PlatformID user) => false;
        public override string GetUserDisplayName(PlatformID user) => string.Empty;
        public override bool IsLobbyOwner() => false;
        public override PlatformID[] GetLobbyMembers() => Array.Empty<PlatformID>();
        public override int GetLobbyMemberCount() => 0;
        public override bool ShouldShowPromoteButton() => false;
        public override void CheckIfInitializedAndValid() { }
        public override void CheckIfInvited() { }
        public override bool CanInvite() => false;
        public override void CheckBusyTimer() { }
        public override bool ShouldEnableStartPrivateGameButton() => false;
        public override void OpenInviteOverlay() { }
        public override void OpenFriendSessionBrowser() { }
    }
}
