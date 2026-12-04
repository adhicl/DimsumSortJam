using Commons;
using UnityEngine;

namespace UI
{
    /// <summary>
    /// The decor the player is saving stars for, set when they tap something they can't afford
    /// in the decor shop and choose to play. While it is set and still out of reach, a won level
    /// goes straight on to the next one instead of back Home; once there are enough stars the
    /// player goes Home and the shop opens on it (<see cref="HomeScene"/>).
    ///
    /// Lives for this app session only - deliberately not saved. Pressing Play on Home clears it.
    /// </summary>
    public static class StarGoal
    {
        public static string ItemId { get; private set; }
        public static string Title { get; private set; }
        public static int Cost { get; private set; }

        /// <summary>Set when the goal was reached: Home should open the shop on this item.</summary>
        public static string ShopPendingId { get; private set; }

        public static bool Active => !string.IsNullOrEmpty(ItemId);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Clear();
            ShopPendingId = null;
        }

        public static void Set(DecorCatalog.DecorItem item)
        {
            if (item == null) return;
            ItemId = item.id;
            Title = item.title;
            Cost = item.cost;
        }

        public static void Clear()
        {
            ItemId = null;
            Title = null;
            Cost = 0;
        }

        public static bool IsReached(GameSetting setting)
        {
            return Active && setting != null && setting.totalStars >= Cost;
        }

        /// <summary>True while the goal is set and the stars aren't there yet: keep playing.</summary>
        public static bool KeepPlaying(GameSetting setting)
        {
            return Active && setting != null && !setting.HasDecor(ItemId) && setting.totalStars < Cost;
        }

        /// <summary>The goal is met: forget it, and ask Home to open the shop on it.</summary>
        public static void Complete()
        {
            ShopPendingId = ItemId;
            Clear();
        }

        /// <summary>Home calls this once it has opened the shop (or given up on it).</summary>
        public static string ConsumeShopPending()
        {
            string id = ShopPendingId;
            ShopPendingId = null;
            return id;
        }
    }
}
