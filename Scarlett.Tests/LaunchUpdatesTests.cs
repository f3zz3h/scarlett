using Scarlett.Services;
using Scarlett.Services.Downloads;
using System;
using Xunit;

namespace Scarlett.Tests
{
    public sealed class LaunchUpdatesTests
    {
        private static SteamUpdateState? Steam(string flags, string toDownload = "0", string downloaded = "0", string toStage = "0", string staged = "0") =>
            LaunchUpdates.Steam(SteamRemoteData.ManifestFields($$"""
                "AppState"
                {
                	"appid"		"1091500"
                	"StateFlags"		"{{flags}}"
                	"BytesToDownload"		"{{toDownload}}"
                	"BytesDownloaded"		"{{downloaded}}"
                	"BytesToStage"		"{{toStage}}"
                	"BytesStaged"		"{{staged}}"
                }
                """));

        [Fact]
        public void InstalledGameWithNothingToDoHasNoUpdate() => Assert.Null(Steam("4"));

        [Fact]
        public void FirstInstallIsNotAnUpdate()
        {
            // 1026: update started + update required, never fully installed (a new download, the download manager's).
            Assert.Null(Steam("1026", "1000", "500"));
        }

        [Fact]
        public void UpdateDueButNotStarted()
        {
            var u = Steam("6");
            Assert.NotNull(u);
            Assert.True(u!.Needed);
            Assert.False(u.Running);
            Assert.Null(u.Fraction);
        }

        [Fact]
        public void DownloadingUpdateReportsItsProgress()
        {
            // Fully installed + update required + update running + downloading.
            var u = Steam((4 | 2 | 256 | (1 << 20)).ToString(), "2000", "500");
            Assert.True(u!.Running);
            Assert.Equal(0.25, u.Fraction!.Value, 3);
        }

        [Fact]
        public void StagingFollowsTheDownload()
        {
            var u = Steam((4 | 2 | 256 | (1 << 21)).ToString(), "2000", "2000", "4000", "1000");
            Assert.True(u!.Running);
            Assert.Equal(0.25, u.Fraction!.Value, 3);
        }

        [Fact]
        public void PausedUpdateIsNotRunning()
        {
            var u = Steam((4 | 2 | 512).ToString(), "2000", "500");
            Assert.True(u!.Paused);
            Assert.False(u.Running);
        }

        [Fact]
        public void UnreadableManifestHasNoUpdate() => Assert.Null(LaunchUpdates.Steam(SteamRemoteData.ManifestFields("not a manifest")));

        [Fact]
        public void LegendaryErrorsAreRecognised()
        {
            const string outOfDate = "[cli] INFO: Checking for updates...\n[cli] ERROR: Game is out of date, please update or launch with update check skipping!";
            Assert.True(LaunchUpdates.LegendaryOutOfDate(outOfDate));
            Assert.False(LaunchUpdates.LegendaryLoginFailed(outOfDate));
            const string login = "[cli] ERROR: Login failed, cannot continue!";
            Assert.True(LaunchUpdates.LegendaryLoginFailed(login));
            Assert.False(LaunchUpdates.LegendaryOutOfDate(null));
        }

        [Theory]
        [InlineData(NetworkReach.None, true)]
        [InlineData(NetworkReach.LocalOnly, true)]
        [InlineData(NetworkReach.Limited, true)]
        [InlineData(NetworkReach.Internet, false)]
        [InlineData(NetworkReach.Unknown, false)]
        public void OfflineRetryOnlyWhenSignInFailedWithoutInternet(NetworkReach reach, bool retry) =>
            Assert.Equal(retry, LaunchUpdates.RetryOffline("[cli] ERROR: Login failed, cannot continue!", reach));

        [Fact]
        public void NoNetworkHintWithInternetOrEarly()
        {
            Assert.Null(LaunchUpdates.NetworkHintKey(NetworkReach.Internet, TimeSpan.FromMinutes(1), updating: true));
            Assert.Null(LaunchUpdates.NetworkHintKey(NetworkReach.Unknown, TimeSpan.FromMinutes(1), updating: false));
            Assert.Null(LaunchUpdates.NetworkHintKey(NetworkReach.None, TimeSpan.FromSeconds(2), updating: false));
        }

        [Fact]
        public void NetworkHintSaysWhatIsMissing()
        {
            var late = LaunchUpdates.HintAfter + TimeSpan.FromSeconds(1);
            Assert.Equal("LaunchNoInternet", LaunchUpdates.NetworkHintKey(NetworkReach.None, late, updating: false));
            Assert.Equal("LaunchLimitedInternet", LaunchUpdates.NetworkHintKey(NetworkReach.Limited, late, updating: false));
            Assert.Equal("LaunchLimitedInternet", LaunchUpdates.NetworkHintKey(NetworkReach.LocalOnly, late, updating: false));
            // An update that can't download is said at once.
            Assert.Equal("LaunchUpdateNeedsInternet", LaunchUpdates.NetworkHintKey(NetworkReach.None, TimeSpan.Zero, updating: true));
        }
    }
}
