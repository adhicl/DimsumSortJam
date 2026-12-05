using System;
using System.Collections.Generic;
using Commons;
using UnityEngine;

namespace UI
{
    /// <summary>
    /// The home decor players buy with stars (earned by winning levels), grouped into areas.
    /// One asset is shared by the area button on Home (<see cref="DecorAreaButton"/>) and the popup it opens
    /// (<see cref="DecorPopup"/>), so the two always agree on prices and progress.
    ///
    /// Areas are worked through in order: the current area is the first one with something
    /// left to buy. What the player owns lives in the save (<see cref="GameSetting.HasDecor"/>),
    /// keyed by each item's <see cref="DecorItem.id"/> - so never rename an id once shipped.
    /// </summary>
    [CreateAssetMenu(menuName = "Jajanan/Decor Catalog", fileName = "DecorCatalog")]
    public class DecorCatalog : ScriptableObject
    {
        [Serializable]
        public class DecorItem
        {
            [Tooltip("Save key. Never change it after release, or players lose the item.")]
            public string id;
            public string title;
            public Sprite icon;
            [Tooltip("Price in stars.")]
            public int cost = 1;
        }

        [Serializable]
        public class DecorArea
        {
            public string title;
            public List<DecorItem> items = new List<DecorItem>();
        }

        public List<DecorArea> areas = new List<DecorArea>();

        /// <summary>Raised after any purchase, so the Home button can redraw its bar.</summary>
        public static event Action Changed;

        /// <summary>
        /// Index of the area being decorated: the first with anything unbought. When everything
        /// is bought it is the last area, shown as complete. -1 if there are no areas at all.
        /// </summary>
        public int CurrentAreaIndex(GameSetting setting)
        {
            for (int i = 0; i < areas.Count; i++)
            {
                if (OwnedCount(areas[i], setting) < areas[i].items.Count) return i;
            }
            return areas.Count - 1;
        }

        public DecorArea CurrentArea(GameSetting setting)
        {
            int index = CurrentAreaIndex(setting);
            return index >= 0 ? areas[index] : null;
        }

        public static int OwnedCount(DecorArea area, GameSetting setting)
        {
            if (area == null || setting == null) return 0;
            int owned = 0;
            foreach (var item in area.items)
            {
                if (setting.HasDecor(item.id)) owned++;
            }
            return owned;
        }

        public static bool IsComplete(DecorArea area, GameSetting setting)
        {
            return area != null && OwnedCount(area, setting) >= area.items.Count;
        }

        public static bool CanAfford(DecorItem item, GameSetting setting)
        {
            return item != null && setting != null && setting.totalStars >= item.cost;
        }

        /// <summary>
        /// Charges the cost and records the item, in that order and in one call - so a failed
        /// charge records nothing and a double tap cannot buy twice. False if it is already
        /// owned or the player has too few stars.
        /// </summary>
        public bool TryBuy(DecorItem item, GameSetting setting)
        {
            if (item == null || setting == null || setting.HasDecor(item.id)) return false;
            if (setting.totalStars < item.cost) return false;

            int areaIndex = AreaIndexOf(item);
            DecorArea area = areaIndex >= 0 ? areas[areaIndex] : null;
            bool wasComplete = IsComplete(area, setting);

            setting.totalStars -= item.cost;
            setting.MarkDecorOwned(item.id);

            // The purchase that finishes an area pays its bonus in the same save as the purchase,
            // so quitting at any point can neither lose it nor pay it twice: the area can only go
            // from unfinished to finished once, and only through here. The celebration is just the
            // show, played later on Home by DecorAreaButton.
            bool completesArea = area != null && !wasComplete && IsComplete(area, setting);
            if (completesArea)
            {
                setting.AddEveryPowerupUnsaved(AreaCompletePowerupBonus);
                PendingAreaComplete = areaIndex;
            }

            setting.SaveData();

            // Analytics only after the save above has gone through, so a dropped event never
            // implies a purchase that did not actually land.
            if (area != null)
            {
                string areaId = AreaId(areaIndex);
                int progress = AreaProgressPercent(area, setting);
                GameAnalytics.DecorationUpgradeClaimed(areaId, item.id, UpgradeLevelOf(area, item), item.cost, progress);
                if (completesArea) GameAnalytics.DecorationAreaCompleted(areaId, progress);
            }

            Changed?.Invoke();
            return true;
        }

        public int AreaIndexOf(DecorItem item)
        {
            for (int i = 0; i < areas.Count; i++)
            {
                if (areas[i].items.Contains(item)) return i;
            }
            return -1;
        }

        /// <summary>Stable analytics id for an area, since <see cref="DecorArea"/> has no id of its own (only a display title).</summary>
        public static string AreaId(int areaIndex) => $"area_{areaIndex + 1:00}";

        /// <summary>Rounded percent of an area's items already owned, for analytics.</summary>
        public static int AreaProgressPercent(DecorArea area, GameSetting setting)
        {
            if (area == null || area.items.Count == 0) return 0;
            return Mathf.RoundToInt(100f * OwnedCount(area, setting) / area.items.Count);
        }

        /// <summary>1-based position of an item within its area, used as the analytics "upgrade_level".</summary>
        public static int UpgradeLevelOf(DecorArea area, DecorItem item)
        {
            return area != null ? area.items.IndexOf(item) + 1 : 0;
        }

        // ------------------------------------------------------------ area complete bonus

        /// <summary>How many of each of the four power-ups finishing an area gives.</summary>
        public const int AreaCompletePowerupBonus = 2;

        /// <summary>
        /// Index of an area finished (and already paid) whose celebration has not been shown yet,
        /// or -1. Static so it survives leaving Home mid-reveal: the popup then plays on the next
        /// visit. Not saved - if the app is closed first, the bonus is still in the save, only the
        /// popup is missed.
        /// </summary>
        public static int PendingAreaComplete = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            PendingAreaComplete = -1;
            Changed = null;
        }
    }
}
