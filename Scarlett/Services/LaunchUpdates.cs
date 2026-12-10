using System;
using System.Collections.Generic;
using System.Globalization;

namespace Scarlett.Services
{
    /// <summary>How far this PC can reach, as Windows reports it for the connection it uses for the internet.</summary>
    public enum NetworkReach { Unknown, None, LocalOnly, Limited, Internet }

    /// <summary>
    /// An installed Steam game's update, from its appmanifest: Steam knows an update is due (<paramref name="Needed"/>),
    /// is working on it (<paramref name="Running"/>), and how far along it is (null when the manifest doesn't say).
    /// </summary>
    public sealed record SteamUpdateState(bool Needed, bool Running, bool Paused, double? Fraction);

    /// <summary>
    /// The pure side of telling the player, while a game starts, that its store is updating it or can't reach the
    /// internet: reading Steam's manifest flags, Legendary's launch errors, and which network hint to show. No WinUI here.
    /// </summary>
    public static class LaunchUpdates
    {
        // Steam's EAppState bits, as written to StateFlags in appmanifest_<appid>.acf.
        private const int UpdateRequired = 2, FullyInstalled = 4, UpdateRunning = 256, UpdatePaused = 512, UpdateStarted = 1024,
            Validating = 1 << 17, AddingFiles = 1 << 18, Preallocating = 1 << 19, Downloading = 1 << 20, Staging = 1 << 21, Committing = 1 << 22;
        private const int Working = UpdateRunning | UpdateStarted | Validating | AddingFiles | Preallocating | Downloading | Staging | Committing;

        /// <summary>
        /// The update of an installed Steam game, from its manifest's fields (see SteamRemoteData.ManifestFields). Null
        /// when there's none: the game isn't installed yet (a first install is the download manager's), or Steam has
        /// nothing to do for it.
        /// </summary>
        public static SteamUpdateState? Steam(IReadOnlyDictionary<string, string> fields)
        {
            if (!fields.TryGetValue("StateFlags", out var s) || !int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out int flags))
                return null;
            if ((flags & FullyInstalled) == 0) return null;
            bool needed = (flags & UpdateRequired) != 0, paused = (flags & UpdatePaused) != 0;
            bool running = (flags & Working) != 0 && !paused;
            if (!needed && !running && !paused) return null;

            ulong Read(string key) => fields.TryGetValue(key, out var v)
                && ulong.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out ulong n) ? n : 0;
            ulong toDownload = Read("BytesToDownload"), downloaded = Read("BytesDownloaded");
            ulong toStage = Read("BytesToStage"), staged = Read("BytesStaged");
            double? fraction = null;
            // Downloading first, then staging (writing the downloaded files into the game's folder).
            if (toDownload > 0 && downloaded < toDownload) fraction = (double)downloaded / toDownload;
            else if (toStage > 0) fraction = Math.Min(1, (double)staged / toStage);
            else if (toDownload > 0) fraction = 1;
            return new SteamUpdateState(needed, running, paused, fraction);
        }

        /// <summary>Legendary wouldn't start the game because Epic has a newer version of it.</summary>
        public static bool LegendaryOutOfDate(string? output) =>
            output?.Contains("Game is out of date", StringComparison.OrdinalIgnoreCase) == true;

        /// <summary>Legendary couldn't sign in to Epic to start the game online.</summary>
        public static bool LegendaryLoginFailed(string? output) =>
            output?.Contains("Login failed", StringComparison.OrdinalIgnoreCase) == true;

        /// <summary>Whether a game started with Legendary should be retried offline: sign-in failed with no internet to reach.</summary>
        public static bool RetryOffline(string? output, NetworkReach reach) =>
            LegendaryLoginFailed(output) && reach is NetworkReach.None or NetworkReach.LocalOnly or NetworkReach.Limited;

        /// <summary>
        /// The resource key of the line the loading screen adds about the connection, or null for none. Only once the
        /// launch has taken a while, so a quick start that doesn't need the internet doesn't flash a warning.
        /// </summary>
        public static string? NetworkHintKey(NetworkReach reach, TimeSpan elapsed, bool updating)
        {
            if (reach is NetworkReach.Internet or NetworkReach.Unknown) return null;
            if (updating) return "LaunchUpdateNeedsInternet";
            if (elapsed < HintAfter) return null;
            return reach == NetworkReach.None ? "LaunchNoInternet" : "LaunchLimitedInternet";
        }

        /// <summary>How long a launch goes before the loading screen mentions a missing connection.</summary>
        public static readonly TimeSpan HintAfter = TimeSpan.FromSeconds(8);
    }
}
