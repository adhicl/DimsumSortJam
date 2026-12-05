using System;
using Unity.Services.Analytics;
using UnityEngine;

namespace Commons
{
    /// <summary>
    /// Every custom Analytics event the game sends, in one place.
    ///
    /// Call sites use these named methods rather than building a <see cref="CustomEvent"/>
    /// themselves, so the event names and parameter keys exist exactly once. They have to match
    /// the schemas registered in the UGS dashboard (Analytics > Event Manager) character for
    /// character — an event whose name or parameters are not declared there fails validation and
    /// never reaches a report, which looks identical to "analytics is broken" from the dashboard.
    /// next_step.md 3a is the console procedure; "Analytics events" there is the code-side map.
    ///
    /// The events Google Ads cares about are also forwarded to <see cref="FirebaseTracker"/>,
    /// which has its own readiness and consent gate — a call here reaches Firebase even while UGS
    /// is still initializing. Gameplay-only detail (reshuffles, offers, ad no-fill) stays UGS-only.
    ///
    /// Nothing here throws. <c>AnalyticsService.Instance</c> throws
    /// <see cref="Unity.Services.Core.ServicesInitializationException"/> until UGS finishes
    /// initializing, and gameplay can reach a level before that lands on a cold start, so every
    /// call is gated on <see cref="IsReady"/> and wrapped. A dropped event must never cost a
    /// player their level.
    /// </summary>
    public static class GameAnalytics
    {
        /// <summary>
        /// Set by <c>GameServicesController</c> once UGS is initialized and data collection has
        /// actually started. Until then every Record call below is a no-op: the SDK itself also
        /// silently discards events while inactive, but reaching it would throw first.
        /// </summary>
        public static bool IsReady { get; set; }

        /// <summary>Reason strings shared by the fail / revive / offer events so they group in the dashboard.</summary>
        public const string ReasonOutOfTime = "outOfTime";
        public const string ReasonOutOfMoves = "outOfMoves";
        public const string ReasonQuit = "quit";

        /// <summary>Where a rewarded ad was offered. One string per button in the game.</summary>
        public const string PlacementContinueGame = "continueGame";
        public const string PlacementReviveOutOfMove = "reviveOutOfMove";
        public const string PlacementUnlockBasket = "unlockBasket";
        public const string PlacementBuyPowerUp = "buyPowerUp";
        public const string PlacementDoubleReward = "doubleReward";

        /// <summary>A level was dealt and handed to the player.</summary>
        public static void LevelStarted(int levelIndex)
        {
            FirebaseTracker.LevelStarted(levelIndex);
            Record("levelStarted", e =>
            {
                e["levelIndex"] = levelIndex;
            });
        }

        /// <summary>The goal was met. <paramref name="durationSeconds"/> is wall-clock time on the level, revives included.</summary>
        public static void LevelCompleted(int levelIndex, int durationSeconds, int reviveCount)
        {
            FirebaseTracker.LevelCompleted(levelIndex, durationSeconds, reviveCount);
            Record("levelCompleted", e =>
            {
                e["levelIndex"] = levelIndex;
                e["durationSeconds"] = durationSeconds;
                e["reviveCount"] = reviveCount;
            });
        }

        /// <summary>
        /// The player confirmed the loss. Deliberately not sent when the revive popup opens —
        /// that is <see cref="ReviveOfferShown"/>. Only a level the player actually gave up on
        /// counts as failed, otherwise the funnel double-counts every rescued level.
        /// </summary>
        public static void LevelFailed(int levelIndex, string failReason, int durationSeconds, int reviveCount)
        {
            FirebaseTracker.LevelFailed(levelIndex, failReason, durationSeconds, reviveCount);
            Record("levelFailed", e =>
            {
                e["levelIndex"] = levelIndex;
                e["failReason"] = failReason ?? "unknown";
                e["durationSeconds"] = durationSeconds;
                e["reviveCount"] = reviveCount;
            });
        }

        /// <summary>The revive was paid for and granted — the counterpart to <see cref="ReviveOfferShown"/>.</summary>
        public static void LevelRevived(int levelIndex, string reviveReason)
        {
            FirebaseTracker.LevelRevived(levelIndex, reviveReason);
            Record("levelRevived", e =>
            {
                e["levelIndex"] = levelIndex;
                e["reviveReason"] = reviveReason ?? "unknown";
            });
        }

        /// <summary>
        /// The board ran out of moves and was rearranged. <paramref name="rescued"/> is false when
        /// every attempt still left a dead board — the case worth watching, since it means the
        /// level's deal can strand a player.
        /// </summary>
        public static void BoardReshuffled(int levelIndex, int attempts, bool rescued)
        {
            Record("boardReshuffled", e =>
            {
                e["levelIndex"] = levelIndex;
                e["attempts"] = attempts;
                e["rescued"] = rescued;
            });
        }

        /// <summary>A revive popup was put in front of the player. Pairs with <see cref="LevelRevived"/> to give the offer's take rate.</summary>
        public static void ReviveOfferShown(int levelIndex, string offerReason)
        {
            Record("reviveOfferShown", e =>
            {
                e["levelIndex"] = levelIndex;
                e["offerReason"] = offerReason ?? "unknown";
            });
        }

        /// <summary>
        /// Maps a button's placement to the Firebase reward placement: the two revive buttons both
        /// report as revive, and the closed-basket unlock keeps a value of its own.
        /// </summary>
        public static string ToRewardPlacement(string placement)
        {
            switch (placement)
            {
                case PlacementDoubleReward: return FirebaseTracker.RewardPlacementDoubleCoins;
                case PlacementReviveOutOfMove:
                case PlacementContinueGame: return FirebaseTracker.RewardPlacementRevive;
                case PlacementBuyPowerUp: return FirebaseTracker.RewardPlacementFreePowerup;
                case PlacementUnlockBasket: return FirebaseTracker.RewardPlacementUnlockBasket;
                default: return placement ?? "unknown";
            }
        }

        /// <summary>1-based number of the level being played, or 0 outside a level.</summary>
        public static int CurrentLevelNumber()
        {
            var game = Controllers.GameController.Instance;
            return game != null && game.GameSetting != null ? game.GameSetting.currentLevel + 1 : 0;
        }

        /// <summary>
        /// The player watched a rewarded ad through to the reward. UGS only: Firebase gets the
        /// richer <c>reward_earned</c> from <c>RewardedAdController</c>, so forwarding this too
        /// would count every reward twice there.
        /// </summary>
        public static void RewardedAdCompleted(string placement)
        {
            Record("rewardedAdCompleted", e =>
            {
                e["placement"] = placement ?? "unknown";
            });
        }

        /// <summary>
        /// A rewarded ad was asked for and none was ready. Worth its own event: it is lost revenue
        /// that no impression-side metric reports, because the impression never happened.
        /// </summary>
        public static void RewardedAdUnavailable(string placement)
        {
            Record("rewardedAdUnavailable", e =>
            {
                e["placement"] = placement ?? "unknown";
            });
        }

        /// <summary>Cost currency spent on decoration-area upgrades. Only one exists today, but the key stays generic.</summary>
        public const string CostTypeStars = "stars";

        /// <summary>The player opened a decoration area's shop (<c>DecorPopup</c>).</summary>
        public static void DecorationAreaViewed(string areaId, int areaProgress)
        {
            Record("decoration_area_viewed", e =>
            {
                e["area_id"] = areaId ?? "unknown";
                e["player_level"] = CurrentLevelNumber();
                e["area_progress"] = areaProgress;
            });
        }

        /// <summary>
        /// A decoration upgrade was surfaced to the player as something to buy. Fires once per
        /// <paramref name="decorationId"/> for the life of the install - see <see cref="MarkAvailableOnce"/>
        /// - so reopening the shop or reloading a save never repeats it.
        /// </summary>
        public static void DecorationUpgradeAvailable(string areaId, string decorationId, int upgradeLevel, int costAmount, int areaProgress)
        {
            // Checked before marking the flag: if analytics is not ready yet (consent still
            // pending, UGS still initializing), the sighting is not consumed, so the next time
            // this item is due it fires again instead of being lost for the life of the install.
            if (!IsReady) return;
            if (!MarkAvailableOnce(decorationId)) return;

            Record("decoration_upgrade_available", e =>
            {
                e["area_id"] = areaId ?? "unknown";
                e["decoration_id"] = decorationId ?? "unknown";
                e["upgrade_level"] = upgradeLevel;
                e["player_level"] = CurrentLevelNumber();
                e["cost_type"] = CostTypeStars;
                e["cost_amount"] = costAmount;
                e["area_progress"] = areaProgress;
            });
        }

        /// <summary>
        /// An upgrade was bought and saved - call only once <c>DecorCatalog.TryBuy</c> has actually
        /// written the purchase, never speculatively before it.
        /// </summary>
        public static void DecorationUpgradeClaimed(string areaId, string decorationId, int upgradeLevel, int costAmount, int areaProgress)
        {
            Record("decoration_upgrade_claimed", e =>
            {
                e["area_id"] = areaId ?? "unknown";
                e["decoration_id"] = decorationId ?? "unknown";
                e["upgrade_level"] = upgradeLevel;
                e["player_level"] = CurrentLevelNumber();
                e["cost_type"] = CostTypeStars;
                e["cost_amount"] = costAmount;
                e["area_progress"] = areaProgress;
            });
        }

        /// <summary>Every item in a decoration area is now owned. Paired with the purchase that finished it, never fired on its own.</summary>
        public static void DecorationAreaCompleted(string areaId, int areaProgress)
        {
            Record("decoration_area_completed", e =>
            {
                e["area_id"] = areaId ?? "unknown";
                e["player_level"] = CurrentLevelNumber();
                e["area_progress"] = areaProgress;
            });
        }

        /// <summary>A buy attempt was declined for not enough stars (<c>DecorCatalog.TryBuy</c> returned false).</summary>
        public static void DecorationUpgradeFailed(string areaId, string decorationId, int upgradeLevel, int costAmount, int areaProgress)
        {
            Record("decoration_upgrade_failed", e =>
            {
                e["area_id"] = areaId ?? "unknown";
                e["decoration_id"] = decorationId ?? "unknown";
                e["upgrade_level"] = upgradeLevel;
                e["player_level"] = CurrentLevelNumber();
                e["cost_type"] = CostTypeStars;
                e["cost_amount"] = costAmount;
                e["area_progress"] = areaProgress;
            });
        }

        /// <summary>
        /// PlayerPrefs namespace for one-time analytics flags - separate from any gameplay save key,
        /// so this never touches <c>GameSetting</c>'s save/load or its cloud snapshot.
        /// </summary>
        private const string AvailableFlagPrefix = "analyticsDecorAvailableSeen_";

        /// <summary>True the first time a decoration id is marked available; false (and already recorded) every time after, including across sessions.</summary>
        private static bool MarkAvailableOnce(string decorationId)
        {
            if (string.IsNullOrEmpty(decorationId)) return false;
            string key = AvailableFlagPrefix + decorationId;
            if (PlayerPrefs.HasKey(key)) return false;
            PlayerPrefs.SetInt(key, 1);
            return true;
        }

        /// <summary>An IAP was granted. Fires on the grant, not the order, so re-delivered orders do not count twice.</summary>
        public static void IapPurchased(string productId)
        {
            FirebaseTracker.IapGranted(productId);
            Record("iapPurchased", e =>
            {
                // "productID", not "productId" — the capital D is deliberate and must match the
                // Event Manager schema exactly. The C# parameter keeps the codebase's own
                // productId spelling; only the wire key differs. Do not "fix" the casing here.
                e["productID"] = productId ?? "unknown";
            });
        }

        /// <summary>
        /// The one place an event reaches the SDK. Takes the name separately because
        /// <c>CustomEvent.Name</c> is internal to the package and cannot be read back for the
        /// failure log, and takes a fill delegate so each event still names itself exactly once.
        /// </summary>
        private static void Record(string name, Action<CustomEvent> fill)
        {
            if (!IsReady) return;

            try
            {
                var e = new CustomEvent(name);
                fill(e);
                AnalyticsService.Instance.RecordEvent(e);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Analytics] Failed to record '{name}': {ex.Message}");
            }
        }
    }
}
