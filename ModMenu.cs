using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Steamworks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.SceneManagement;

[BepInPlugin("local.cursedland.modmenu", "Cruseland ModMenu", "1.6.2")]
public sealed class ModMenu : BaseUnityPlugin
{
    private static ModMenuOverlay overlay;
    private static ManualLogSource log;

    private void Awake()
    {
        log = Logger;
        SceneManager.sceneLoaded += EnsureOverlay;
        log.LogInfo("Waiting for the first scene.");
    }

    private static void EnsureOverlay(Scene scene, LoadSceneMode mode)
    {
        if (overlay != null)
        {
            overlay.OnSceneLoaded();
            return;
        }

        var host = new GameObject("Cursedland Mod Menu");
        DontDestroyOnLoad(host);
        overlay = host.AddComponent<ModMenuOverlay>();
        overlay.Log = log;
        overlay.InstallHooks();
        log.LogInfo("Menu created in scene " + scene.name);
    }
}

public sealed partial class ModMenuOverlay : MonoBehaviour
{
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    internal ManualLogSource Log { get; set; }
    private static readonly Dictionary<string, string> LevelNames = new Dictionary<string, string>
    {
        { "SampleScene", "Level 1" },
        { "LVL2", "Level 2" },
        { "LVL 3", "Level 3" },
        { "LVL 4", "Level 4" },
        { "LVL 5", "Level 5" },
        { "LVL 6", "Level 6" },
        { "LVL 7", "Level 7" },
        { "LVL 8", "Level 8" },
        { "LVL 9", "Level 9" },
        { "MoonSecLvl", "Moon (Secret Level)" },
        { "LVL_XMAS", "Christmas Level" },
        { "SP_1", "Special Level 1" },
        { "SP_2", "Special Level 2" },
        { "SP_3", "Special Level 3" }
    };

    private readonly List<int> levelIndices = new List<int>();
    private string[] levelLabels;
    private Vector2 levelScroll;
    private int selectedLevel;
    private bool confirmAchievements;
    private bool showTimer;
    private static bool invulnerable;
    private static int? finishedMilliseconds;
    private string achievementStatus = "";
    private string skinStatus = "";
    private Vector2 skinScroll;
    private SkinsBase builtInSkins;
    private List<SkinPersonalizada> customSkins;
    private SCR_Player liveSkinPlayer;
    private SkinsBase.Base liveSkinBase;
    private bool startingLevel;
    private bool menuVisible = true;
    private bool f8Held;
    private bool fHeld;
    private bool rendered;
    private bool showFps;
    private float sampleTime;
    private int frames;
    private string fpsLabel = "FPS: ...";
    private string teleportStatus = "";
    // IDs serialized in the shipped Collection scene, available from any level.
    private static readonly string[] CollectionIds = { "Logo", "MTG", "Mask", "BAT", "TURRET", "SALSA", "XMAS", "DEAD" };
    private Vector2 mainMenuScroll;
    private string collectionStatus = "";

    private void Start()
    {
        var labels = new List<string>();
        for (int index = 0; index < SceneManager.sceneCountInBuildSettings; index++)
        {
            string sceneName = Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(index));
            if (LevelNames.TryGetValue(sceneName, out string label))
            {
                levelIndices.Add(index);
                labels.Add(label);
            }
        }
        levelLabels = labels.ToArray();
        Log.LogInfo($"Menu ready with {levelLabels.Length} levels. F8 toggles the menu. F teleports to the exit.");
    }

    internal void OnSceneLoaded()
    {
        startingLevel = false;
        teleportStatus = "";
        finishedMilliseconds = null;
        liveSkinPlayer = null;
        liveSkinBase = null;
        ResetFunScene();
    }

    internal void InstallHooks()
    {
        var harmony = new Harmony("local.cursedland.modmenu");
        var damage = new HarmonyMethod(typeof(ModMenuOverlay), nameof(ProtectLives));
        harmony.Patch(AccessTools.Method(typeof(SCR_Player), "OnCollisionEnter2D"), transpiler: damage);
        var bossAttack = AccessTools.Method(typeof(GranGallina), "AttackRoutine");
        var bossStateMachine = AccessTools.EnumeratorMoveNext(bossAttack);
        if (bossStateMachine != null)
            harmony.Patch(bossStateMachine, transpiler: damage);
        harmony.Patch(AccessTools.Method(typeof(AvisoClasificacion), nameof(AvisoClasificacion.NivelTerminado)),
            prefix: new HarmonyMethod(typeof(ModMenuOverlay), nameof(CaptureFinishTime)));
        Log.LogInfo("Damage protection and leaderboard timer hooks installed.");
    }

    private static IEnumerable<CodeInstruction> ProtectLives(IEnumerable<CodeInstruction> instructions)
    {
        var lives = AccessTools.Field(typeof(SCR_Player), nameof(SCR_Player.Lives));
        var writeLives = AccessTools.Method(typeof(ModMenuOverlay), nameof(WriteLives));
        foreach (var instruction in instructions)
        {
            if (instruction.opcode == OpCodes.Stfld && Equals(instruction.operand, lives))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = writeLives;
            }
            yield return instruction;
        }
    }

    public static void WriteLives(SCR_Player player, int newLives)
    {
        if (!invulnerable || newLives >= player.Lives)
            player.Lives = newLives;
    }

    private static void CaptureFinishTime(float __1)
    {
        finishedMilliseconds = Mathf.RoundToInt(__1 * 1000f);
    }

    private void Update()
    {
        bool f8Down = (GetAsyncKeyState(0x77) & 0x8000) != 0;
        bool fDown = (GetAsyncKeyState(0x46) & 0x8000) != 0;
        if (Application.isFocused && f8Down && !f8Held)
        {
            menuVisible = !menuVisible;
            Log.LogInfo(menuVisible ? "Menu opened." : "Menu closed.");
        }

        if (Application.isFocused && fDown && !fHeld && !startingLevel)
            TeleportToExit();
        f8Held = f8Down;
        fHeld = fDown;
        UpdateFunMods();

        if (!showFps)
            return;

        sampleTime += Time.unscaledDeltaTime;
        frames++;
        if (sampleTime >= 0.5f)
        {
            fpsLabel = "FPS: " + Mathf.RoundToInt(frames / sampleTime);
            sampleTime = 0;
            frames = 0;
        }
    }

    private void TeleportToExit()
    {
        var scene = SceneManager.GetActiveScene();
        foreach (var player in FindObjectsOfType<SCR_Player>())
        {
            if (player.gameObject.scene != scene || !player.CompareTag("Player") ||
                player.Lives <= 0 || !player.TryGetComponent(out Rigidbody2D body) ||
                !body.simulated)
                continue;

            Collider2D exit = null;
            float distance = float.PositiveInfinity;
            foreach (var finish in FindObjectsOfType<SCR_Finish>())
            {
                if (finish.gameObject.scene != scene || !finish.isActiveAndEnabled)
                    continue;

                foreach (var trigger in finish.GetComponents<Collider2D>())
                {
                    if (!trigger.enabled || !trigger.isTrigger)
                        continue;

                    float candidateDistance = ((Vector2)trigger.bounds.center - body.position).sqrMagnitude;
                    if (candidateDistance >= distance)
                        continue;

                    exit = trigger;
                    distance = candidateDistance;
                }
            }

            if (exit == null)
                break;

            body.velocity = Vector2.zero;
            body.position = exit.ClosestPoint(exit.bounds.center);
            teleportStatus = "";
            Log.LogInfo("Teleported to the exit in " + scene.name);
            return;
        }

        teleportStatus = "No exit available in this scene.";
        Log.LogInfo(teleportStatus + " Scene: " + scene.name);
    }

    private void OnGUI()
    {
        if (!rendered && Event.current.type == EventType.Repaint)
        {
            rendered = true;
            Log.LogInfo("Menu rendered.");
        }

        if (!menuVisible && !showFps && !showTimer)
        {
            ReleaseMenuDrag();
            return;
        }

        EnsureMenuTheme();
        var previousSkin = GUI.skin;
        var previousDepth = GUI.depth;
        var previousColor = GUI.color;
        var previousBackground = GUI.backgroundColor;
        var previousContent = GUI.contentColor;
        GUI.skin = menuSkin;
        GUI.depth = -100;
        GUI.color = Color.white;
        GUI.backgroundColor = Color.white;
        GUI.contentColor = Color.white;
        try
        {
            DrawOverlay();
        }
        finally
        {
            GUI.skin = previousSkin;
            GUI.depth = previousDepth;
            GUI.color = previousColor;
            GUI.backgroundColor = previousBackground;
            GUI.contentColor = previousContent;
        }
    }

    private void DrawOverlay()
    {
        if (showFps)
            GUI.Box(new Rect(24, 24, 110, 30), fpsLabel);

        if (showTimer && (finishedMilliseconds.HasValue || LevelNames.ContainsKey(SceneManager.GetActiveScene().name)))
        {
            int milliseconds = finishedMilliseconds ?? Mathf.RoundToInt(Time.timeSinceLevelLoad * 1000f);
            GUI.Box(new Rect(showFps ? 142 : 24, 24, 190, 30), "Level Time  " + ClasificacionSteam.Tiempo(milliseconds));
        }

        if (!menuVisible)
        {
            ReleaseMenuDrag();
            return;
        }

        DrawMenuPanel();
    }

    private void DrawMenu()
    {
        mainMenuScroll = GUILayout.BeginScrollView(mainMenuScroll);
        bool enableFps = GUILayout.Toggle(showFps, "Show FPS");
        if (enableFps != showFps)
        {
            showFps = enableFps;
            sampleTime = 0;
            frames = 0;
            fpsLabel = "FPS: ...";
        }

        if (GUILayout.Button(Screen.fullScreen ? "Windowed Mode" : "Fullscreen"))
            Screen.fullScreenMode = Screen.fullScreen ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow;

        if (GUILayout.Button("Teleport to Exit (F)"))
            TeleportToExit();
        if (teleportStatus.Length > 0)
            GUILayout.Label(teleportStatus);

        invulnerable = GUILayout.Toggle(invulnerable, "Invulnerability");
        showTimer = GUILayout.Toggle(showTimer, "Show Leaderboard Timer");
        GUILayout.EndScrollView();
    }

    private void DrawProgress()
    {
        progressScroll = GUILayout.BeginScrollView(progressScroll);
        if (confirmAchievements)
        {
            GUILayout.Label("Unlock all achievements on this Steam account?");
            if (GUILayout.Button("Confirm Unlock"))
            {
                confirmAchievements = false;
                UnlockAchievements();
            }
            if (GUILayout.Button("Cancel"))
                confirmAchievements = false;
        }
        else if (GUILayout.Button("Unlock All Achievements"))
        {
            confirmAchievements = true;
        }
        if (achievementStatus.Length > 0)
            GUILayout.Label(achievementStatus);

        if (GUILayout.Button("Collect All Collectibles"))
            CollectAllCollectibles();
        if (collectionStatus.Length > 0)
            GUILayout.Label(collectionStatus);

        GUILayout.EndScrollView();
    }

    private void CollectAllCollectibles()
    {
        var galleries = FindObjectsOfType<SCR_CollectionScene>();
        var ids = new HashSet<string>(CollectionIds, StringComparer.Ordinal);
        foreach (var gallery in galleries)
        {
            foreach (var entry in gallery.collectibles)
            {
                if (!string.IsNullOrEmpty(entry?.collectibleID))
                    ids.Add(entry.collectibleID);
            }
        }

        int collected = 0;
        foreach (string id in ids)
        {
            if (PlayerPrefs.GetInt(id, 0) == 1)
                continue;
            PlayerPrefs.SetInt(id, 1);
            collected++;
        }
        if (collected > 0)
            PlayerPrefs.Save();

        foreach (var pickup in FindObjectsOfType<SCR_Collectible>())
        {
            if (ids.Contains(pickup.collectibleID))
                pickup.gameObject.SetActive(false);
        }
        foreach (var gallery in galleries)
            gallery.RefreshCollection();

        collectionStatus = collected > 0 ? $"Collected {collected} new items." : "All collectibles are already unlocked.";
        Log.LogInfo(collectionStatus);
    }

    private void UnlockAchievements()
    {
        if (!SteamClient.IsValid)
        {
            achievementStatus = "Steam is unavailable.";
            return;
        }

        try
        {
            int unlocked = 0;
            int failed = 0;
            int total = 0;
            foreach (var achievement in SteamUserStats.Achievements)
            {
                total++;
                if (achievement.State)
                    continue;
                if (achievement.Trigger(false))
                    unlocked++;
                else
                    failed++;
            }

            if (total == 0)
                achievementStatus = "Steam returned no achievements.";
            else if (unlocked > 0 && !SteamUserStats.StoreStats())
                achievementStatus = "Steam did not accept the save request.";
            else
                achievementStatus = $"Unlock requests accepted: {unlocked}. Failed: {failed}.";
        }
        catch (Exception error)
        {
            achievementStatus = "Steam achievement request failed.";
            Log.LogError(error);
        }
    }

    private void DrawSkinChanger()
    {
        GUILayout.Label("Choose a skin to equip it.");
        skinScroll = GUILayout.BeginScrollView(skinScroll);
        if (builtInSkins != null)
        {
            foreach (var skin in builtInSkins.bases)
            {
                if (!GUILayout.Button(skin.nombre))
                    continue;

                var player = FindLiveSkinPlayer();
                SkinsPersonalizadas.EquiparDelJuego(skin.id);
                if (skin.frames == null)
                {
                    skinStatus = "Equipped for next spawn: " + skin.nombre;
                    continue;
                }
                var durations = new float[skin.frames.Length];
                for (int index = 0; index < durations.Length; index++)
                    durations[index] = SkinsBase.DuracionDe(skin, index);
                ApplyLiveSkin(player, skin.nombre, skin.frames, GetSkinAnimations(skin), durations);
            }
        }
        if (customSkins != null)
        {
            foreach (var skin in customSkins)
            {
                if (!GUILayout.Button(skin.datos.nombre))
                    continue;

                var player = FindLiveSkinPlayer();
                SkinsPersonalizadas.Equipar(skin);
                ApplyLiveSkin(player, skin.datos.nombre, skin.Sprites(), skin.AnimacionesFrames(), skin.DuracionesFrames());
            }
        }
        GUILayout.EndScrollView();
        if (skinStatus.Length > 0)
            GUILayout.Label(skinStatus);
    }

    private SCR_Player FindLiveSkinPlayer()
    {
        var scene = SceneManager.GetActiveScene();
        foreach (var player in FindObjectsOfType<SCR_Player>())
        {
            if (player.gameObject.scene != scene || !player.CompareTag("Player") || player.Lives <= 0)
                continue;

            if (liveSkinPlayer != player)
            {
                string equipped = PlayerPrefs.GetString("SelectedPlayerPrefab", "Player");
                liveSkinBase = SkinsBase.Cargar()?.Buscar(SkinsPersonalizadas.IdPrefab(equipped));
                liveSkinPlayer = player;
            }
            return player;
        }
        return null;
    }

    private void ApplyLiveSkin(SCR_Player player, string name, Sprite[] sprites,
        SkinsBase.Animacion[] animations, float[] durations)
    {
        skinStatus = "Equipped for next spawn: " + name;
        if (player == null || liveSkinBase?.frames == null || sprites == null || sprites.Length == 0 ||
            animations?.Length != sprites.Length || durations?.Length != sprites.Length)
            return;

        var applied = player.GetComponent<SkinAplicada>();
        if (applied == null)
            applied = player.gameObject.AddComponent<SkinAplicada>();

        foreach (var animator in player.GetComponentsInChildren<Animator>())
        {
            if (animator.isActiveAndEnabled && animator.isInitialized)
                animator.Update(0f);
        }
        applied.Preparar(liveSkinBase.frames, GetSkinAnimations(liveSkinBase), sprites, animations, durations);
        skinStatus = "Equipped: " + name;
        Log.LogInfo("Applied skin in the active level: " + name);
    }

    private static SkinsBase.Animacion[] GetSkinAnimations(SkinsBase.Base skin)
    {
        var animations = new SkinsBase.Animacion[skin.frames.Length];
        for (int index = 0; index < animations.Length; index++)
            animations[index] = SkinsBase.AnimacionDe(skin, index);
        return animations;
    }

    private void DrawLevelSelector()
    {
        if (levelIndices.Count == 0)
        {
            GUILayout.Label("No levels found in this build.");
        }
        else
        {
            levelScroll = GUILayout.BeginScrollView(levelScroll);
            selectedLevel = GUILayout.SelectionGrid(selectedLevel, levelLabels, 1);
            GUILayout.EndScrollView();

            if (GUILayout.Button("Start " + levelLabels[selectedLevel]) && !startingLevel)
            {
                startingLevel = true;
                menuVisible = false;
                requestedTab = MenuTab.Game;
                Time.timeScale = 1f;
                Log.LogInfo("Starting " + levelLabels[selectedLevel]);
                TransicionEscena.Cargar(levelIndices[selectedLevel]);
            }
        }

    }
}
