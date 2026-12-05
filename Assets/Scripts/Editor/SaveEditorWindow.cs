using Commons;
using UI;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Jajanan > Save Editor. Views and edits the editor's save: levels won, stars, gold,
/// lives, owned decor and seen story beats, with a one-click fresh save.
///
/// The save lives in two places in the editor: PlayerPrefs (what the Boot scene loads) and the
/// in-memory Setting.asset (what a scene uses when you press Play on it directly). This window
/// keeps them together: it loads PlayerPrefs on open, edits the in-memory values, and
/// "Save" writes them back to PlayerPrefs.
/// </summary>
public class SaveEditorWindow : EditorWindow
{
    private GameSetting _setting;
    private DecorCatalog _catalog;
    private StoryBook _story;
    private Vector2 _scroll;
    private bool _dirty;

    [MenuItem("Tools/Jajanan/Save Editor")]
    private static void Open()
    {
        GetWindow<SaveEditorWindow>("Save Editor").Show();
    }

    private void OnEnable()
    {
        _setting = Find<GameSetting>();
        _catalog = Find<DecorCatalog>();
        _story = Find<StoryBook>();
        // Outside Play mode, show what's actually saved rather than leftovers in memory.
        if (_setting != null && !EditorApplication.isPlaying) _setting.LoadData();
        _dirty = false;
    }

    private static T Find<T>() where T : Object
    {
        string[] guids = AssetDatabase.FindAssets("t:" + typeof(T).Name);
        return guids.Length > 0 ? AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guids[0])) : null;
    }

    private void OnGUI()
    {
        if (_setting == null)
        {
            EditorGUILayout.HelpBox("No GameSetting asset found.", MessageType.Error);
            return;
        }

        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        EditorGUILayout.HelpBox(
            EditorApplication.isPlaying
                ? "Play mode: edits change the running game. Screens already open may not update until reopened."
                : "Edits the editor's save. Press Save to write it; Boot loads it, and Play on any scene uses it.",
            MessageType.Info);

        DrawProgress();
        EditorGUILayout.Space();
        DrawDecor();
        EditorGUILayout.Space();
        DrawStory();
        EditorGUILayout.Space();
        DrawActions();

        EditorGUILayout.EndScrollView();
    }

    private void DrawProgress()
    {
        EditorGUILayout.LabelField("Progress", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();

        int maxLevel = Mathf.Max(0, _setting.maximumLevel - 1);
        int level = EditorGUILayout.IntSlider(new GUIContent("Levels won", "currentLevel: the next level to play is this + 1."),
            _setting.currentLevel, 0, maxLevel);
        EditorGUILayout.LabelField(" ", $"Next level: {level + 1}");

        int stars = EditorGUILayout.IntField("Stars", _setting.totalStars);
        int gold = EditorGUILayout.IntField("Gold", _setting.totalGold);
        int lives = EditorGUILayout.IntSlider("Lives", _setting.totalLife, 0, GameSetting.MaxLife);

        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("+10 stars", GUILayout.Width(80))) stars += 10;
            if (GUILayout.Button("+1000 gold", GUILayout.Width(90))) gold += 1000;
            if (GUILayout.Button("Full lives", GUILayout.Width(80))) lives = GameSetting.MaxLife;
        }

        if (EditorGUI.EndChangeCheck())
        {
            if (level != _setting.currentLevel) _setting.lastStarredLevel = level - 1;
            _setting.currentLevel = level;
            if (_setting.allLevelData != null && level < _setting.allLevelData.Length)
                _setting.currentLevelData = _setting.allLevelData[level];
            _setting.totalStars = Mathf.Max(0, stars);
            _setting.totalGold = Mathf.Max(0, gold);
            _setting.totalLife = lives;
            _dirty = true;
        }
    }

    private void DrawDecor()
    {
        EditorGUILayout.LabelField("Decor owned", EditorStyles.boldLabel);
        if (_catalog == null)
        {
            EditorGUILayout.HelpBox("No DecorCatalog asset found.", MessageType.Warning);
            return;
        }

        foreach (var area in _catalog.areas)
        {
            EditorGUILayout.LabelField(area.title, EditorStyles.miniBoldLabel);
            EditorGUI.indentLevel++;
            foreach (var item in area.items)
            {
                bool owned = _setting.HasDecor(item.id);
                bool unlocked = _story == null || _story.IsDecorUnlocked(item.id, _setting);
                string label = $"{item.title}  ({item.cost}★){(unlocked ? "" : "  - locked by story")}";
                bool now = EditorGUILayout.ToggleLeft(new GUIContent(label, item.id), owned);
                if (now != owned)
                {
                    _setting.EditorSetDecor(item.id, now);
                    _dirty = true;
                }
            }
            EditorGUI.indentLevel--;
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Own all", GUILayout.Width(80))) SetAllDecor(true);
            if (GUILayout.Button("Own none", GUILayout.Width(80))) SetAllDecor(false);
        }
    }

    private void SetAllDecor(bool owned)
    {
        foreach (var area in _catalog.areas)
        foreach (var item in area.items)
            _setting.EditorSetDecor(item.id, owned);
        _dirty = true;
    }

    private void DrawStory()
    {
        EditorGUILayout.LabelField("Story beats seen", EditorStyles.boldLabel);
        if (_story == null)
        {
            EditorGUILayout.HelpBox("No StoryBook asset found.", MessageType.Warning);
            return;
        }

        StoryBook.Beat next = _story.NextBeat(_setting);
        EditorGUILayout.LabelField("Plays next on Home", next != null ? next.id : "(nothing)");

        EditorGUI.indentLevel++;
        foreach (var beat in _story.beats)
        {
            if (beat == null || string.IsNullOrEmpty(beat.id)) continue;
            bool seen = _setting.HasSeenStory(beat.id);
            string preview = beat.messages != null && beat.messages.Length > 0 ? beat.messages[0] : "";
            bool now = EditorGUILayout.ToggleLeft(new GUIContent(beat.id, preview), seen);
            if (now != seen)
            {
                _setting.EditorSetStorySeen(beat.id, now);
                _dirty = true;
            }
        }
        EditorGUI.indentLevel--;

        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("All seen", GUILayout.Width(80))) SetAllStory(true);
            if (GUILayout.Button("None seen", GUILayout.Width(80))) SetAllStory(false);
        }
    }

    private void SetAllStory(bool seen)
    {
        foreach (var beat in _story.beats)
            if (beat != null && !string.IsNullOrEmpty(beat.id)) _setting.EditorSetStorySeen(beat.id, seen);
        _dirty = true;
    }

    private void DrawActions()
    {
        EditorGUILayout.LabelField("Save", EditorStyles.boldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            GUI.enabled = _dirty;
            if (GUILayout.Button(_dirty ? "Save changes" : "Saved", GUILayout.Height(28)))
            {
                _setting.SaveData();
                _dirty = false;
            }
            GUI.enabled = !EditorApplication.isPlaying;
            if (GUILayout.Button("Reload from save", GUILayout.Height(28)))
            {
                _setting.LoadData();
                _dirty = false;
            }
            GUI.enabled = true;
        }

        EditorGUILayout.HelpBox(
            "Cloud Save: on Boot the cloud copy wins if it is further along (more levels won). " +
            "To go back in progress for good, use Fresh save, which also signs in as a new player.",
            MessageType.None);

        GUI.enabled = !EditorApplication.isPlaying;
        GUI.backgroundColor = new Color(1f, 0.75f, 0.75f);
        if (GUILayout.Button("Fresh save (new player)", GUILayout.Height(28)) &&
            EditorUtility.DisplayDialog("Fresh save",
                "Wipe the editor's game save (progress, currency, decor, story, settings) and forget the " +
                "cloud sign-in, so the next Boot starts as a brand-new player?\n\nPrivacy/ads consent is kept.",
                "Wipe", "Cancel"))
        {
            FreshSave();
        }
        if (GUILayout.Button("Forget cloud sign-in only") &&
            EditorUtility.DisplayDialog("Forget cloud sign-in",
                "The next Boot signs in as a new anonymous player with no cloud save, so your local save is kept as is.",
                "Forget", "Cancel"))
        {
            ForgetCloudSignIn();
            PlayerPrefs.Save();
        }
        GUI.backgroundColor = Color.white;
        GUI.enabled = true;
        if (EditorApplication.isPlaying)
            EditorGUILayout.HelpBox("Stop Play mode to reload, wipe or sign out.", MessageType.None);
    }

    private void FreshSave()
    {
        foreach (var key in GameSetting.EditorSaveKeys) PlayerPrefs.DeleteKey(key);
        // Analytics milestones are per player too (FirebaseTracker: fb_milestone_<level>).
        for (int i = 0; i <= _setting.maximumLevel + 1; i++) PlayerPrefs.DeleteKey("fb_milestone_" + i);
        // Same for the decor "upgrade available" one-time flags (GameAnalytics.AvailableFlagPrefix)
        // - without this a fresh profile would still skip decoration_upgrade_available for any
        // item a previous test run already saw.
        if (_catalog != null)
        {
            foreach (var area in _catalog.areas)
                foreach (var item in area.items)
                    PlayerPrefs.DeleteKey("analyticsDecorAvailableSeen_" + item.id);
        }
        ForgetCloudSignIn();
        PlayerPrefs.Save();

        _setting.LoadData();
        if (_setting.allLevelData != null && _setting.allLevelData.Length > 0)
            _setting.currentLevelData = _setting.allLevelData[0];
        _dirty = false;
        Debug.Log("[Save Editor] Fresh save: the next Boot starts as a new player.");
    }

    // Unity Authentication keeps the anonymous player's session in PlayerPrefs, keyed by the
    // cloud project; without it the next sign-in makes a new player with no cloud save.
    private static void ForgetCloudSignIn()
    {
        string prefix = CloudProjectSettings.projectId + ".default.unity.services.authentication.";
        PlayerPrefs.DeleteKey(prefix + "session_token");
        PlayerPrefs.DeleteKey(prefix + "player_id");
    }
}
