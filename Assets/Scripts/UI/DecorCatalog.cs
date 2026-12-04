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
        public static bool TryBuy(DecorItem item, GameSetting setting)
        {
            if (item == null || setting == null || setting.HasDecor(item.id)) return false;
            if (setting.totalStars < item.cost) return false;

            setting.totalStars -= item.cost;
            setting.MarkDecorOwned(item.id);
            setting.SaveData();

            Changed?.Invoke();
            return true;
        }
    }
}
