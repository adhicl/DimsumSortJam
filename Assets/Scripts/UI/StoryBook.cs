using System;
using System.Collections.Generic;
using Commons;
using UnityEngine;

namespace UI
{
    /// <summary>
    /// The little story told on Home, beat by beat, by <see cref="StoryChat"/>. Edit the beats in
    /// the inspector (Assets/ScriptObjects/StoryBook.asset): what is said, when, the button, and
    /// which decor the beat brings into the shop.
    ///
    /// A beat is told once, the first time Home sees it is due:
    /// - its "when" conditions hold (levels won, decor owned), and
    /// - it hasn't gone stale (an `Until Decor` item is still unbought), and
    /// - it hasn't been told yet (saved by id when its button is pressed).
    /// Beats are checked in list order, so the first due one is told.
    ///
    /// Story-gated decor: an item listed in a beat's `Unlocks Decor` is offered in the decor shop
    /// only once that beat's "when" conditions hold - whether or not the message was read, so
    /// nobody gets stuck. Items no beat mentions are always offered (the normal flow), which is
    /// what areas after the story use.
    /// </summary>
    [CreateAssetMenu(menuName = "Jajanan/Story Book", fileName = "StoryBook")]
    public class StoryBook : ScriptableObject
    {
        public enum ButtonAction
        {
            [Tooltip("Just closes the message.")]
            Close,
            [Tooltip("Starts the next level (lives check included).")]
            PlayNextLevel,
            [Tooltip("Opens the decor shop.")]
            OpenDecor,
            [Tooltip("Opens the decor shop if something offered is affordable, otherwise starts the next level.")]
            OpenDecorOrPlay,
        }

        [Serializable]
        public class Beat
        {
            [Tooltip("Save key. Never change it after release, or the beat is told again.")]
            public string id;

            [Header("When")]
            [Tooltip("Levels won needed before this beat.")]
            public int minLevelsWon;
            [Tooltip("Only told while levels won is at most this. -1 = no limit.")]
            public int maxLevelsWon = -1;
            [Tooltip("All of these must be owned.")]
            public string[] needsDecor = new string[0];
            [Tooltip("Skipped once all of these are owned (the beat would be old news).")]
            public string[] untilDecor = new string[0];

            [Header("Says")]
            [Tooltip("Shown one after another, like chat messages.")]
            [TextArea(2, 4)]
            public string[] messages = new string[0];
            public string buttonLabel = "OK";
            public ButtonAction action = ButtonAction.Close;

            [Header("Unlocks")]
            [Tooltip("Decor ids offered in the shop once this beat's 'When' holds.")]
            public string[] unlocksDecor = new string[0];
        }

        [Tooltip("Who is talking.")]
        public string speakerName = "Chef Capy";
        public Sprite speakerPortrait;

        public List<Beat> beats = new List<Beat>();

        private static int LevelsWon(GameSetting setting) => setting != null ? setting.currentLevel : 0;

        private static bool OwnsAll(string[] ids, GameSetting setting)
        {
            if (ids == null) return true;
            foreach (var id in ids)
            {
                if (!string.IsNullOrEmpty(id) && (setting == null || !setting.HasDecor(id))) return false;
            }
            return true;
        }

        /// <summary>The beat's "when" conditions hold (told or not).</summary>
        public static bool IsReached(Beat beat, GameSetting setting)
        {
            if (beat == null) return false;
            int won = LevelsWon(setting);
            if (won < beat.minLevelsWon) return false;
            if (beat.maxLevelsWon >= 0 && won > beat.maxLevelsWon) return false;
            return OwnsAll(beat.needsDecor, setting);
        }

        /// <summary>Still worth telling: reached, and not made stale by what's been bought since.</summary>
        public static bool IsCurrent(Beat beat, GameSetting setting)
        {
            if (!IsReached(beat, setting)) return false;
            bool hasUntil = beat.untilDecor != null && Array.Exists(beat.untilDecor, id => !string.IsNullOrEmpty(id));
            return !hasUntil || !OwnsAll(beat.untilDecor, setting);
        }

        /// <summary>The first beat waiting to be told, or null.</summary>
        public Beat NextBeat(GameSetting setting)
        {
            if (setting == null) return null;
            foreach (var beat in beats)
            {
                if (beat == null || string.IsNullOrEmpty(beat.id) || setting.HasSeenStory(beat.id)) continue;
                if (IsCurrent(beat, setting)) return beat;
            }
            return null;
        }

        /// <summary>
        /// The goal to keep on show between beats: the latest beat already told that still
        /// holds (not made stale by a purchase since). Null when none does.
        /// </summary>
        public Beat PinnedBeat(GameSetting setting)
        {
            if (setting == null) return null;
            Beat pinned = null;
            foreach (var beat in beats)
            {
                if (beat == null || string.IsNullOrEmpty(beat.id) || !setting.HasSeenStory(beat.id)) continue;
                if (IsCurrent(beat, setting)) pinned = beat;
            }
            return pinned;
        }

        /// <summary>
        /// Whether the decor shop may offer this item yet: true if no beat gates it, or if a beat
        /// that unlocks it has been reached.
        /// </summary>
        public bool IsDecorUnlocked(string decorId, GameSetting setting)
        {
            bool gated = false;
            foreach (var beat in beats)
            {
                if (beat?.unlocksDecor == null || Array.IndexOf(beat.unlocksDecor, decorId) < 0) continue;
                gated = true;
                if (IsReached(beat, setting)) return true;
            }
            return !gated;
        }
    }
}
