using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Quake/Source-style drop-down developer & cheat console toggled with F1
/// (enabled via Options -> DEV CONSOLE (F1)).
/// Auto-bootstraps at runtime with zero scene wiring required.
/// </summary>
[NoAutoStaticsCleanup]
public class DevConsole : MonoBehaviour
{
    private sealed class CommandEntry
    {
        public string Name;
        public string Usage;
        public string Description;
        public string Category;
        public Action<string[]> Handler;
    }

    private static DevConsole instance;
    private static int closedOnFrame = -1;
    public static bool IsOpen => instance && instance.isOpen;
    public static bool SuppressMenuInput => IsOpen || Time.frameCount == closedOnFrame;

    private const int MaxLogLines = 160;
    private const int MaxHistory = 64;
    private const int MaxPropSpawnCount = 10000;
    private const int MaxEnemySpawnCount = 1000;
    private const float DefaultGravityY = -30f;

    private Canvas canvas;
    private GameObject panelRoot;
    private TMP_Text logText;
    private ScrollRect logScrollRect;
    private TMP_InputField inputField;
    private TMP_FontAsset consoleFont;

    private bool isOpen;
    private float savedTimeScale = 1f;
    private float activeTimeScale = 1f;
    private CursorLockMode savedCursorLock = CursorLockMode.Locked;
    private bool savedCursorVisible;

    private readonly List<string> logLines = new(MaxLogLines);
    private readonly List<string> history = new(MaxHistory);
    private int historyIndex = -1;
    private readonly Dictionary<string, CommandEntry> commands = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<CommandEntry> orderedCommands = new(64);

    // Cached scene templates for reliable prop/item spawning even after originals move or get consumed
    private readonly Dictionary<string, GameObject> propTemplates = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<GameObject> spawnedProps = new(256);
    private GameObject healthBeerTemplate;
    private GameObject rageBeerTemplate;
    private GameObject speedBeerTemplate;
    private GameObject ammoTemplate;
    private GameObject piwoIndicatorObj;
    private Sprite rageBeerIcon;
    private Sprite speedBeerIcon;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (instance)
            return;

        var host = new GameObject("[DevConsole]");
        DontDestroyOnLoad(host);
        instance = host.AddComponent<DevConsole>();
    }

    public static void CloseIfOpen()
    {
        if (instance && instance.isOpen)
            instance.SetOpen(false);
    }

    private void Awake()
    {
        if (instance && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        RegisterCommands();
        BuildUI();
        CacheSceneTemplates();

        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;

        Log(
            "<color=#FF5544><b>LELDOOM DEV CONSOLE</b></color> ready. Type <color=#FFD166>help</color> for commands, <color=#7FD8FF>Tab</color> to autocomplete, <color=#7FD8FF>F1 / Esc</color> to close."
        );
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (instance == this)
            instance = null;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (isOpen)
            SetOpen(false);

        // Reset transient per-run cheats cleanly on scene change
        activeTimeScale = 1f;
        savedTimeScale = 1f;
        Weapon.InfiniteAmmoCheat = false;
        Weapon.NoRecoilCheat = false;
        EnemyStateManager.FreezeAllAI = false;
        Physics.gravity = new Vector3(0f, DefaultGravityY, 0f);
        spawnedProps.Clear();

        CacheSceneTemplates();
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null)
            return;

        if (GameInput.ToggleConsolePressed)
        {
            if (isOpen)
            {
                SetOpen(false);
            }
            else if (SettingsManager.Current.enableDevConsole)
            {
                PlayerUI ui = SceneCache.PlayerUI;
                if (!ui || !ui.IsMenuBlocking)
                    SetOpen(true);
            }
            return;
        }

        if (!isOpen)
            return;

        if (kb.escapeKey.wasPressedThisFrame)
        {
            SetOpen(false);
            return;
        }

        if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
        {
            SubmitCurrentInput();
            return;
        }

        if (kb.upArrowKey.wasPressedThisFrame)
        {
            NavigateHistory(-1);
            return;
        }

        if (kb.downArrowKey.wasPressedThisFrame)
        {
            NavigateHistory(1);
            return;
        }

        if (kb.tabKey.wasPressedThisFrame)
        {
            HandleAutocomplete();
        }
    }

    private void SetOpen(bool open)
    {
        if (isOpen == open)
            return;
        isOpen = open;
        if (!isOpen)
            closedOnFrame = Time.frameCount;

        if (panelRoot)
            panelRoot.SetActive(isOpen);

        if (isOpen)
        {
            savedTimeScale = Time.timeScale > 0f ? Time.timeScale : activeTimeScale;
            savedCursorLock = Cursor.lockState;
            savedCursorVisible = Cursor.visible;

            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (inputField)
            {
                inputField.text = string.Empty;
                inputField.Select();
                inputField.ActivateInputField();
                StartCoroutine(FocusInputNextFrame());
            }

            ScrollToBottom();
        }
        else
        {
            if (
                EventSystem.current
                && inputField
                && EventSystem.current.currentSelectedGameObject == inputField.gameObject
            )
                EventSystem.current.SetSelectedGameObject(null);

            PlayerUI ui = SceneCache.PlayerUI;
            bool blockedByMenu = ui && ui.IsMenuBlocking;
            if (!blockedByMenu)
            {
                Time.timeScale = activeTimeScale > 0f ? activeTimeScale : (savedTimeScale > 0f ? savedTimeScale : 1f);
                bool isMainMenu = SceneManager.GetActiveScene().name == "Main Menu";
                Cursor.lockState = isMainMenu ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = isMainMenu;
            }
            else
            {
                Cursor.lockState = savedCursorLock;
                Cursor.visible = savedCursorVisible;
            }
        }
    }

    private System.Collections.IEnumerator FocusInputNextFrame()
    {
        yield return null;
        if (isOpen && inputField)
        {
            inputField.Select();
            inputField.ActivateInputField();
        }
    }

    private void SubmitCurrentInput()
    {
        if (!inputField)
            return;

        string raw = inputField.text.Trim();
        inputField.text = string.Empty;
        historyIndex = -1;

        if (!string.IsNullOrEmpty(raw))
        {
            if (history.Count == 0 || !string.Equals(history[history.Count - 1], raw, StringComparison.Ordinal))
            {
                history.Add(raw);
                if (history.Count > MaxHistory)
                    history.RemoveAt(0);
            }

            Log($"<color=#FFD166>> {EscapeRichText(raw)}</color>");
            ExecuteLine(raw);
        }

        if (isOpen && inputField)
        {
            inputField.Select();
            inputField.ActivateInputField();
        }
    }

    private void NavigateHistory(int delta)
    {
        if (!inputField || history.Count == 0)
            return;

        if (historyIndex == -1)
            historyIndex = delta < 0 ? history.Count - 1 : 0;
        else
            historyIndex = Mathf.Clamp(historyIndex + delta, 0, history.Count - 1);

        inputField.text = history[historyIndex];
        inputField.caretPosition = inputField.text.Length;
        inputField.Select();
        inputField.ActivateInputField();
    }

    private void HandleAutocomplete()
    {
        if (!inputField)
            return;

        string text = inputField.text.TrimStart();
        if (string.IsNullOrEmpty(text) || text.Contains(" "))
            return;

        var matches = new List<string>();
        for (int i = 0; i < orderedCommands.Count; i++)
        {
            string name = orderedCommands[i].Name;
            if (name.StartsWith(text, StringComparison.OrdinalIgnoreCase))
                matches.Add(name);
        }

        if (matches.Count == 1)
        {
            inputField.text = matches[0] + " ";
            inputField.caretPosition = inputField.text.Length;
        }
        else if (matches.Count > 1)
        {
            string prefix = matches[0];
            for (int i = 1; i < matches.Count; i++)
            {
                int len = 0;
                int max = Mathf.Min(prefix.Length, matches[i].Length);
                while (len < max && char.ToLowerInvariant(prefix[len]) == char.ToLowerInvariant(matches[i][len]))
                    len++;
                prefix = prefix.Substring(0, len);
            }

            if (prefix.Length > text.Length)
            {
                inputField.text = prefix;
                inputField.caretPosition = inputField.text.Length;
            }

            LogInfo("Matches: " + string.Join(", ", matches));
        }

        inputField.Select();
        inputField.ActivateInputField();
    }

    private void ExecuteLine(string line)
    {
        // Support chaining commands with ';' e.g. "god on; give all; speed 25"
        string[] statements = line.Split(';');
        for (int s = 0; s < statements.Length; s++)
        {
            string stmt = statements[s].Trim();
            if (string.IsNullOrEmpty(stmt))
                continue;

            string[] tokens = stmt.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
                continue;

            string cmdName = tokens[0];
            string[] args = new string[tokens.Length - 1];
            Array.Copy(tokens, 1, args, 0, args.Length);

            if (commands.TryGetValue(cmdName, out CommandEntry entry))
            {
                try
                {
                    entry.Handler(args);
                }
                catch (Exception ex)
                {
                    LogError($"Command '{cmdName}' failed: {ex.Message}");
                }
            }
            else
            {
                LogError($"Unknown command '{cmdName}'. Type 'help' to list all commands.");
            }
        }
    }

    // -------------------------------------------------------------------------
    // Scene Template Caching (for spawning real LELDOOM items & physics props)
    // -------------------------------------------------------------------------
    private void CacheSceneTemplates()
    {
        propTemplates.Clear();
        healthBeerTemplate = null;
        rageBeerTemplate = null;
        speedBeerTemplate = null;
        ammoTemplate = null;
        piwoIndicatorObj = null;
        rageBeerIcon = null;
        speedBeerIcon = null;

        GameObject[] allObjects = FindObjectsByType<GameObject>(FindObjectsInactive.Include);
        for (int i = 0; i < allObjects.Length; i++)
        {
            GameObject go = allObjects[i];
            if (!go)
                continue;

            string n = go.name;
            if (n == "HealthPiwko")
                healthBeerTemplate = go;
            else if (n == "RagePiwko")
                rageBeerTemplate = go;
            else if (n == "SpeedPiwko")
                speedBeerTemplate = go;
            else if (n == "Ammo1")
                ammoTemplate = go;
            else if (n == "PiwoIndicator")
                piwoIndicatorObj = go;
            else if (n == "PetoKutka")
                TryRegisterProp("petokutka", go);
            else if (n == "Poo")
                TryRegisterProp("poop", go);
            else if (n == "Soda")
                TryRegisterProp("cocacola", go);
            else if (n == "Radio")
                TryRegisterProp("radio", go);
            else if (n == "Capybara")
                TryRegisterProp("capybara", go);
            else if (n == "Hot_dog")
                TryRegisterProp("hotdog", go);
            else if (n == "Banana.001")
                TryRegisterProp("banana", go);
            else if (n == "Fried_chicken")
                TryRegisterProp("chicken", go);
            else if (n == "TV.001")
                TryRegisterProp("tv", go);
            else if (n == "Microwave_01")
                TryRegisterProp("microwave", go);
            else if (n == "Chair_09")
                TryRegisterProp("chair", go);
            else if (n == "Toilet_paper")
                TryRegisterProp("toiletpaper", go);
            else if (n == "Milk")
                TryRegisterProp("milk", go);
            else if (n == "Toaster")
                TryRegisterProp("toaster", go);
            else if (n == "Cabbage")
                TryRegisterProp("cabbage", go);
            else if (n == "Garbage_bag.002")
                TryRegisterProp("garbage", go);
            else if (n == "Cooking_pot")
                TryRegisterProp("pot", go);
            else if (n == "Lantern")
                TryRegisterProp("lantern", go);
            else if (n == "Books.001")
                TryRegisterProp("books", go);
            else if (n == "Cutting_board.001")
                TryRegisterProp("cuttingboard", go);
            else if (n == "Skillet.002")
                TryRegisterProp("skillet", go);
            else if (n == "Mop_01")
                TryRegisterProp("mop", go);
            else if (n == "Coffee_maker_01")
                TryRegisterProp("coffeemaker", go);
            else if (n == "Blender_02")
                TryRegisterProp("blender", go);
            else if (n == "Box_cookies_05")
                TryRegisterProp("cookies", go);
            else if (n == "Eggs_01")
                TryRegisterProp("eggs", go);
            else if (n == "Raw_meat_01")
                TryRegisterProp("rawmeat", go);
            else if (n == "Roast_meat_01")
                TryRegisterProp("roastmeat", go);
            else if (n == "Fork")
                TryRegisterProp("fork", go);
            else if (n == "Dish")
                TryRegisterProp("dish", go);
            else if (n == "Magazine_04")
                TryRegisterProp("magazine", go);
            else if (n == "Plants.002")
                TryRegisterProp("plant", go);
            else if (n == "Basket_01")
                TryRegisterProp("basket", go);
            else if (n == "Spices.001")
                TryRegisterProp("spices", go);
            else if (n == "Frying_10")
                TryRegisterProp("fryingpan", go);
            else if (n == "trash_can.001")
                TryRegisterProp("trashcan", go);
            else if (n == "Cereal_02.001")
                TryRegisterProp("cereal", go);
            else if (n == "Sal.001")
                TryRegisterProp("salt", go);
            else if (n == "Lamp.001")
                TryRegisterProp("lamp", go);
            else if (n == "Farol_G")
                TryRegisterProp("farol", go);
            else if (n == "knife _holder.002")
                TryRegisterProp("knifeholder", go);
            else if (n == "stewpot.002")
                TryRegisterProp("stewpot", go);
            else if (n == "Coffe_01.001")
                TryRegisterProp("coffee", go);
        }

        // Auto-register any other dynamic Rigidbody props in the scene not covered above
        Rigidbody[] rbs = FindObjectsByType<Rigidbody>(FindObjectsInactive.Exclude);
        for (int i = 0; i < rbs.Length; i++)
        {
            Rigidbody rb = rbs[i];
            if (!rb || rb.isKinematic)
                continue;
            GameObject go = rb.gameObject;
            if (
                go.CompareTag(CombatCollisionHelper.PlayerTag)
                || go.CompareTag(CombatCollisionHelper.ProjectileTag)
                || go.CompareTag("Enemy")
                || go.name == CombatCollisionHelper.EnemyObjectName
            )
                continue;

            bool alreadyCached = false;
            foreach (var kvp in propTemplates)
            {
                if (kvp.Value == go)
                {
                    alreadyCached = true;
                    break;
                }
            }
            if (alreadyCached)
                continue;

            string cleanKey = SanitizePropKey(go.name);
            if (!string.IsNullOrEmpty(cleanKey))
                TryRegisterProp(cleanKey, go);
        }

        // Also capture beer sprites from RagePickUp / SpeedPickUp templates if available
        if (rageBeerTemplate)
        {
            var r = rageBeerTemplate.GetComponentInChildren<RagePickUp>(true);
            if (r)
            {
                var field = typeof(RagePickUp).GetField(
                    "piwoImage",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance
                );
                if (field != null)
                    rageBeerIcon = field.GetValue(r) as Sprite;
            }
        }
        if (speedBeerTemplate)
        {
            var s = speedBeerTemplate.GetComponentInChildren<SpeedPickUp>(true);
            if (s)
            {
                var field = typeof(SpeedPickUp).GetField(
                    "piwoImage",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance
                );
                if (field != null)
                    speedBeerIcon = field.GetValue(s) as Sprite;
            }
        }
    }

    // -------------------------------------------------------------------------
    // Command Registration
    // -------------------------------------------------------------------------
    private void Register(
        string name,
        string usage,
        string description,
        string category,
        Action<string[]> handler,
        params string[] aliases
    )
    {
        var entry = new CommandEntry
        {
            Name = name,
            Usage = usage,
            Description = description,
            Category = category,
            Handler = handler,
        };
        orderedCommands.Add(entry);
        commands[name] = entry;

        if (aliases != null)
        {
            for (int i = 0; i < aliases.Length; i++)
                commands[aliases[i]] = entry;
        }
    }

    private void RegisterCommands()
    {
        // --- GENERAL ---
        Register("help", "help [filter]", "List commands or filter by keyword/category", "GENERAL", CmdHelp, "?");
        Register(
            "clear",
            "clear",
            "Clear console output",
            "GENERAL",
            _ =>
            {
                logLines.Clear();
                RefreshLogText();
            },
            "cls"
        );
        Register("status", "status", "Show current player, wave, weapon, and world stats", "GENERAL", CmdStatus);
        Register("hud", "hud [on|off]", "Show/hide HUD (also bound to F2)", "GENERAL", CmdHud);
        Register("fps", "fps [on|off]", "Toggle top-left FPS counter", "GENERAL", CmdFps);
        Register("speedhud", "speedhud [on|off]", "Toggle speedometer HUD", "GENERAL", CmdSpeedHud);

        // --- PLAYER & MOVEMENT ---
        Register("god", "god [on|off]", "Toggle invincibility (god mode)", "PLAYER", CmdGod, "invincible", "inv");
        Register("heal", "heal [amount]", "Heal player (full HP if omitted)", "PLAYER", CmdHeal);
        Register("hp", "hp <amount>", "Set current HP directly", "PLAYER", CmdSetHp);
        Register("maxhp", "maxhp <amount>", "Set max HP and heal to full", "PLAYER", CmdSetMaxHp);
        Register("hurt", "hurt <amount>", "Deal damage to yourself", "PLAYER", CmdHurt);
        Register("killme", "killme", "Instantly die (ignores god mode)", "PLAYER", CmdKillMe, "suicide");
        Register("speed", "speed <value>", "Set walk speed (default 12)", "PLAYER", CmdSpeed);
        Register("slidespeed", "slidespeed <value>", "Set slide speed (default 15)", "PLAYER", CmdSlideSpeed);
        Register(
            "jump",
            "jump <value>",
            "Set jump strength/force (default 10)",
            "PLAYER",
            CmdJump,
            "jumpstrength",
            "jumpforce"
        );
        Register("gravity", "gravity <value>", "Set gravity Y (default -30, moon -8)", "PLAYER", CmdGravity, "grav");
        Register("moon", "moon [on|off]", "Toggle low-gravity moon mode", "PLAYER", CmdMoon);
        Register("bhop", "bhop <maxStacks>", "Set max bunny-hop speed stacks (default 4)", "PLAYER", CmdBhop);
        Register(
            "noclip",
            "noclip [on|off]",
            "Toggle fly/noclip mode (Space up, Ctrl down, Shift boost)",
            "PLAYER",
            CmdNoclip,
            "fly"
        );
        Register("fov", "fov <50..140>", "Set camera FOV (even beyond menu cap)", "PLAYER", CmdFov);
        Register("pos", "pos", "Print player world coordinates", "PLAYER", CmdPos);
        Register(
            "tp",
            "tp <x y z | house1 | house2 | spawn | secret | capybara>",
            "Teleport to coords or Arena landmark",
            "PLAYER",
            CmdTeleport,
            "teleport"
        );

        // --- WEAPONS & COMBAT ---
        Register(
            "give",
            "give <glock|tommy|ak47|shotgun|mg3|malorian|all>",
            "Unlock and equip any weapon (or all)",
            "WEAPONS",
            CmdGive
        );
        Register("ammo", "ammo [amount]", "Refill magazine and add reserve ammo (default +999)", "WEAPONS", CmdAmmo);
        Register("infammo", "infammo [on|off]", "Toggle infinite magazine ammo", "WEAPONS", CmdInfAmmo);
        Register("damage", "damage <value>", "Set held weapon damage directly", "WEAPONS", CmdDamage, "dmg");
        Register(
            "firerate",
            "firerate <shotsPerSec>",
            "Set held weapon fire rate (e.g. firerate 35)",
            "WEAPONS",
            CmdFireRate,
            "rpm"
        );
        Register(
            "pellets",
            "pellets <count> [spreadDeg]",
            "Turn held weapon into a multi-pellet shotgun",
            "WEAPONS",
            CmdPellets
        );
        Register("norecoil", "norecoil [on|off]", "Toggle zero weapon recoil & kickback", "WEAPONS", CmdNoRecoil);
        Register(
            "upgrade",
            "upgrade <dmg|mag|reload|max|reset> [lvl]",
            "Modify global weapon upgrade levels",
            "WEAPONS",
            CmdUpgrade
        );

        // --- WAVES & ENEMIES ---
        Register("wave", "wave <number>", "Set next wave number (1-based)", "WAVES", CmdWave);
        Register(
            "startwave",
            "startwave <number>",
            "Clear enemies and immediately start wave N",
            "WAVES",
            CmdStartWave
        );
        Register("skipwave", "skipwave", "Kill all alive enemies to complete current wave", "WAVES", CmdSkipWave);
        Register(
            "difficulty",
            "difficulty <1..15|easy|normal|hard|veryhard|insane|nightmare|reset>",
            "Set enemy stats & wave abilities for all enemies",
            "WAVES",
            CmdDifficulty,
            "diff",
            "enemydiff"
        );
        Register(
            "killall",
            "killall",
            "Kill all alive enemies with blood explosions",
            "WAVES",
            CmdKillAll,
            "butcher",
            "nuke"
        );
        Register("freezeai", "freezeai [on|off]", "Freeze or unfreeze all enemies", "WAVES", CmdFreezeAI, "freeze");
        Register(
            "enemyscale",
            "enemyscale <multiplier>",
            "Scale all alive enemies (0.3..4.0)",
            "WAVES",
            CmdEnemyScale,
            "giant",
            "tiny"
        );
        Register(
            "horde",
            "horde [count]",
            "Spawn a mixed squad of Magos, Runners, and Rambos (up to 1000)",
            "WAVES",
            CmdHorde
        );
        Register("win", "win", "Trigger victory screen immediately", "WAVES", CmdWin);
        Register("restart", "restart", "Reload the Arena scene", "WAVES", CmdRestart);

        // --- SPAWNING & MEME CHAOS ---
        Register(
            "props",
            "props [filter]",
            "List all possible spawnable props, pickups, and enemies",
            "SPAWN",
            CmdProps,
            "listprops",
            "spawnlist"
        );
        Register(
            "spawn",
            "spawn <entity> [count]",
            "Spawn enemies (up to 1000) or props/pickups (up to 10000)",
            "SPAWN",
            CmdSpawn
        );
        Register(
            "clearprops",
            "clearprops",
            "Delete all props/items spawned via the console",
            "SPAWN",
            CmdClearProps,
            "clean",
            "cleanup",
            "delprops",
            "rmprops"
        );
        Register(
            "beer",
            "beer [health|rage|speed|all] [count]",
            "Spawn Piwo beer pickup(s) (up to 10000)",
            "SPAWN",
            CmdBeer,
            "piwo"
        );
        Register("danika", "danika [count]", "Spawn Radio(s) blasting Danika House!", "SPAWN", CmdDanika);
        Register(
            "launch",
            "launch <prop> [force] [count]",
            "Fire physics prop(s) like a cannon from your camera!",
            "SPAWN",
            CmdLaunch,
            "cannon"
        );
        Register(
            "buff",
            "buff <rage|speed|both> [seconds]",
            "Grant Rage and/or Speed Piwo buff directly",
            "SPAWN",
            CmdBuff
        );
        Register("party", "party", "Spawn Danika House radio + all 3 beers + PetoKutka + Capybara!", "SPAWN", CmdParty);
        Register(
            "explode",
            "explode [radius] [force]",
            "Blast nearby props & enemies outward from crosshair",
            "SPAWN",
            CmdExplode,
            "boom"
        );

        // --- WORLD & AUDIO ---
        Register("rain", "rain [on|off]", "Toggle rain weather effect (also boosts wind!)", "WORLD", CmdRain);
        Register(
            "wind",
            "wind [0-4|calm|light|breeze|strong|storm|random]",
            "Switch or inspect the 5 tree wind profiles",
            "WORLD",
            CmdWind
        );
        Register(
            "timescale",
            "timescale <0.1..5>",
            "Set game speed (e.g. 0.3 slow-mo, 2.0 turbo)",
            "WORLD",
            CmdTimeScale,
            "slomo"
        );
        Register(
            "secret",
            "secret [open|close]",
            "Open or close the secret Malorian stash door",
            "WORLD",
            CmdSecretDoor
        );
        Register("abilities", "abilities [on|off]", "Show or hide the wave upgrade pedestals", "WORLD", CmdAbilities);
        Register("music", "music <arena|start|win|death|stop>", "Switch or stop background music", "WORLD", CmdMusic);
    }

    // -------------------------------------------------------------------------
    // Command Handlers
    // -------------------------------------------------------------------------
    private void CmdHelp(string[] args)
    {
        string filter = args.Length > 0 ? args[0] : null;
        string lastCat = null;
        int shown = 0;

        for (int i = 0; i < orderedCommands.Count; i++)
        {
            CommandEntry c = orderedCommands[i];
            if (
                !string.IsNullOrEmpty(filter)
                && c.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0
                && c.Category.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0
                && c.Description.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0
            )
                continue;

            if (c.Category != lastCat)
            {
                lastCat = c.Category;
                Log($"<color=#FF6B57><b>=== {lastCat} ===</b></color>");
            }

            Log($"  <color=#FFD166>{c.Usage}</color>  <color=#CFCFCF>- {c.Description}</color>");
            shown++;
        }

        if (shown == 0)
            LogWarn($"No commands matching '{filter}'.");
        else
            LogInfo($"Listed {shown} command(s). Tip: chain commands with ';' (e.g. god on; give all; rain on)");
    }

    private void CmdStatus(string[] args)
    {
        PlayerMovement pm = SceneCache.PlayerMovement;
        AttributesManager hp = SceneCache.PlayerAttributes;
        PlayerScript ps = SceneCache.PlayerRoot ? SceneCache.PlayerRoot.GetComponent<PlayerScript>() : null;
        WaveSpawner ws = FindAnyObjectByType<WaveSpawner>();
        Weapon w = SceneCache.WeaponManager ? SceneCache.WeaponManager.heldWeapon : null;
        RainChance rc = FindAnyObjectByType<RainChance>(FindObjectsInactive.Include);

        Log("<color=#7FD8FF>--- LELDOOM STATUS ---</color>");
        if (hp && ps)
            Log($"HP: {hp.health}/{ps.maxHealth} | God: {(hp.invincibility ? "ON" : "OFF")}");
        if (pm)
            Log(
                $"Speed: {pm.walkSpeed} | Slide: {pm.slideSpeed} | Jump: {pm.jumpForce} | Noclip: {(pm.noclip ? "ON" : "OFF")}"
            );
        if (w)
            Log(
                $"Weapon: {w.DisplayName} | Dmg: {w.damage} | FireRate: {w.FireRate:0.##} | Ammo: {w.ammo}/{w.allAmmo} | InfAmmo: {(Weapon.InfiniteAmmoCheat ? "ON" : "OFF")}"
            );
        if (ws)
            Log(
                $"Wave: {ws.nextWave + 1}/{ws.WaveCount} | Difficulty: {ws.DifficultyLabel} | Alive Enemies: {SceneCache.AliveEnemyCount} | FreezeAI: {(EnemyStateManager.FreezeAllAI ? "ON" : "OFF")}"
            );
        Log(
            $"Spawned Props: {CountAliveSpawnedProps()} | Gravity Y: {Physics.gravity.y:0.##} | TimeScale: {activeTimeScale:0.##} | Rain: {(rc && rc.IsRaining ? "ON" : "OFF")}"
        );
    }

    private void TryRegisterProp(string key, GameObject go)
    {
        if (!string.IsNullOrEmpty(key) && go && !propTemplates.ContainsKey(key))
            propTemplates[key] = go;
    }

    private static string SanitizePropKey(string rawName)
    {
        if (string.IsNullOrEmpty(rawName))
            return null;
        var sb = new StringBuilder(rawName.Length);
        for (int i = 0; i < rawName.Length; i++)
        {
            char c = rawName[i];
            if (char.IsLetterOrDigit(c))
                sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    private int CountAliveSpawnedProps()
    {
        int alive = 0;
        for (int i = 0; i < spawnedProps.Count; i++)
        {
            if (spawnedProps[i])
                alive++;
        }
        return alive;
    }

    private void CmdHud(string[] args)
    {
        PlayerUI ui = SceneCache.PlayerUI;
        if (!ui)
        {
            LogError("No PlayerUI in current scene.");
            return;
        }

        bool show = args.Length > 0 ? ParseToggle(args[0], ui.IsHudHidden) : ui.IsHudHidden;
        ui.SetHudHidden(!show);
        LogOk($"HUD {(show ? "SHOWN" : "HIDDEN")} (shortcut: F2).");
    }

    private void CmdFps(string[] args)
    {
        bool enable =
            args.Length > 0
                ? ParseToggle(args[0], !SettingsManager.Current.showFpsCounter)
                : !SettingsManager.Current.showFpsCounter;
        SettingsManager.Current.showFpsCounter = enable;
        FpsCounterHUD.SetVisible(enable, consoleFont);
        SettingsManager.Save();
        LogOk($"FPS Counter {(enable ? "ON" : "OFF")}.");
    }

    private void CmdSpeedHud(string[] args)
    {
        Settings settings = FindAnyObjectByType<Settings>(FindObjectsInactive.Include);
        bool enable =
            args.Length > 0
                ? ParseToggle(args[0], !SettingsManager.Current.showPlayerSpeed)
                : !SettingsManager.Current.showPlayerSpeed;
        SettingsManager.Current.showPlayerSpeed = enable;
        if (settings && settings.playerSpeed)
            settings.playerSpeed.SetActive(enable);
        SettingsManager.Save();
        LogOk($"Speedometer {(enable ? "ON" : "OFF")}.");
    }

    private void CmdGod(string[] args)
    {
        AttributesManager atm = SceneCache.PlayerAttributes;
        if (!atm)
        {
            LogError("Player not found in scene.");
            return;
        }

        bool enable = args.Length > 0 ? ParseToggle(args[0], !atm.invincibility) : !atm.invincibility;
        atm.invincibility = enable;
        LogOk($"God mode (invincibility) {(enable ? "ENABLED" : "DISABLED")}.");
    }

    private void CmdHeal(string[] args)
    {
        AttributesManager atm = SceneCache.PlayerAttributes;
        PlayerScript ps = SceneCache.PlayerRoot ? SceneCache.PlayerRoot.GetComponent<PlayerScript>() : null;
        if (!atm)
        {
            LogError("Player not found.");
            return;
        }

        int maxHp = ps ? ps.maxHealth : 100;
        int amount = args.Length > 0 && TryParseInt(args[0], out int v) ? v : maxHp;
        int newHp = Mathf.Min(atm.health + amount, maxHp);
        atm.AddHP(newHp);
        LogOk($"Healed player to {newHp}/{maxHp} HP.");
    }

    private void CmdSetHp(string[] args)
    {
        AttributesManager atm = SceneCache.PlayerAttributes;
        if (!atm)
        {
            LogError("Player not found.");
            return;
        }
        if (args.Length == 0 || !TryParseInt(args[0], out int hp))
        {
            LogError("Usage: hp <amount>");
            return;
        }

        atm.AddHP(Mathf.Max(1, hp));
        LogOk($"Player HP set to {atm.health}.");
    }

    private void CmdSetMaxHp(string[] args)
    {
        AttributesManager atm = SceneCache.PlayerAttributes;
        PlayerScript ps = SceneCache.PlayerRoot ? SceneCache.PlayerRoot.GetComponent<PlayerScript>() : null;
        if (!atm || !ps)
        {
            LogError("Player not found.");
            return;
        }
        if (args.Length == 0 || !TryParseInt(args[0], out int maxHp))
        {
            LogError("Usage: maxhp <amount>");
            return;
        }

        ps.maxHealth = Mathf.Max(1, maxHp);
        atm.AddHP(ps.maxHealth);
        LogOk($"Max HP set to {ps.maxHealth} (healed to full).");
    }

    private void CmdHurt(string[] args)
    {
        AttributesManager atm = SceneCache.PlayerAttributes;
        if (!atm)
        {
            LogError("Player not found.");
            return;
        }
        if (args.Length == 0 || !TryParseInt(args[0], out int dmg))
        {
            LogError("Usage: hurt <amount>");
            return;
        }

        atm.DealDamage(atm.gameObject, Mathf.Max(1, dmg));
        LogOk($"Dealt {dmg} damage (HP: {atm.health}).");
    }

    private void CmdKillMe(string[] args)
    {
        AttributesManager atm = SceneCache.PlayerAttributes;
        if (!atm)
        {
            LogError("Player not found.");
            return;
        }

        atm.invincibility = false;
        atm.AddHP(0);
        LogWarn("Player eliminated.");
        SetOpen(false);
    }

    private void CmdSpeed(string[] args)
    {
        PlayerMovement pm = SceneCache.PlayerMovement;
        if (!pm)
        {
            LogError("PlayerMovement not found.");
            return;
        }
        if (args.Length == 0 || !TryParseFloat(args[0], out float spd))
        {
            LogError("Usage: speed <value> (default 12)");
            return;
        }

        pm.walkSpeed = Mathf.Clamp(spd, 1f, 200f);
        pm.desiredMoveSpeed = pm.walkSpeed;
        pm.moveSpeed = pm.walkSpeed;
        LogOk($"Walk speed set to {pm.walkSpeed}.");
    }

    private void CmdSlideSpeed(string[] args)
    {
        PlayerMovement pm = SceneCache.PlayerMovement;
        if (!pm)
        {
            LogError("PlayerMovement not found.");
            return;
        }
        if (args.Length == 0 || !TryParseFloat(args[0], out float spd))
        {
            LogError("Usage: slidespeed <value> (default 15)");
            return;
        }

        pm.slideSpeed = Mathf.Clamp(spd, 1f, 200f);
        LogOk($"Slide speed set to {pm.slideSpeed}.");
    }

    private void CmdJump(string[] args)
    {
        PlayerMovement pm = SceneCache.PlayerMovement;
        if (!pm)
        {
            LogError("PlayerMovement not found.");
            return;
        }
        if (args.Length == 0 || !TryParseFloat(args[0], out float j))
        {
            LogError("Usage: jump <value> (default 10)");
            return;
        }

        pm.jumpForce = Mathf.Clamp(j, 1f, 150f);
        LogOk($"Jump force set to {pm.jumpForce}.");
    }

    private void CmdGravity(string[] args)
    {
        if (args.Length == 0 || !TryParseFloat(args[0], out float g))
        {
            LogError("Usage: gravity <value> (default -30, moon -8)");
            return;
        }

        // Allow typing positive numbers like "gravity 8" -> -8, or explicit "-8" / "+5"
        float gravY = args[0].StartsWith("+") ? g : -Mathf.Abs(g);
        Physics.gravity = new Vector3(0f, Mathf.Clamp(gravY, -200f, 50f), 0f);
        LogOk($"Gravity Y set to {Physics.gravity.y:0.##}.");
    }

    private void CmdMoon(string[] args)
    {
        bool currentlyMoon = Mathf.Abs(Physics.gravity.y) < 15f;
        bool enable = args.Length > 0 ? ParseToggle(args[0], !currentlyMoon) : !currentlyMoon;
        Physics.gravity = new Vector3(0f, enable ? -8f : DefaultGravityY, 0f);
        LogOk($"Moon gravity {(enable ? "ON (-8)" : "OFF (-30)")}.");
    }

    private void CmdBhop(string[] args)
    {
        PlayerMovement pm = SceneCache.PlayerMovement;
        if (!pm)
        {
            LogError("PlayerMovement not found.");
            return;
        }
        if (args.Length == 0 || !TryParseInt(args[0], out int stacks))
        {
            LogError("Usage: bhop <maxStacks> (default 4)");
            return;
        }

        pm.maxJumpStrikes = Mathf.Clamp(stacks, 0, 100);
        LogOk($"Max bunny-hop stacks set to {pm.maxJumpStrikes}.");
    }

    private void CmdNoclip(string[] args)
    {
        PlayerMovement pm = SceneCache.PlayerMovement;
        if (!pm)
        {
            LogError("PlayerMovement not found.");
            return;
        }

        bool enable = args.Length > 0 ? ParseToggle(args[0], !pm.noclip) : !pm.noclip;
        pm.SetNoclip(enable);
        LogOk($"Noclip / Fly {(enable ? "ENABLED (Space=Up, Ctrl=Down, Shift=Fast)" : "DISABLED")}.");
    }

    private void CmdFov(string[] args)
    {
        if (args.Length == 0 || !TryParseInt(args[0], out int fov))
        {
            LogError("Usage: fov <50..140>");
            return;
        }

        fov = Mathf.Clamp(fov, 50, 140);
        CameraEffects.SetCachedFov(fov);
        if (SceneCache.PlayerCamera)
            SceneCache.PlayerCamera.fieldOfView = fov;
        LogOk($"Camera FOV set to {fov}.");
    }

    private void CmdPos(string[] args)
    {
        GameObject playerRoot = SceneCache.PlayerRoot;
        if (!playerRoot)
        {
            LogError("Player not found.");
            return;
        }

        Vector3 p = playerRoot.transform.position;
        LogInfo($"Player position: {p.x:0.00} {p.y:0.00} {p.z:0.00}");
    }

    private void CmdTeleport(string[] args)
    {
        GameObject playerRoot = SceneCache.PlayerRoot;
        if (!playerRoot)
        {
            LogError("Player not found.");
            return;
        }

        Vector3 dest;
        if (args.Length == 1)
        {
            string key = args[0].ToLowerInvariant();
            if (key == "house1")
                dest = new Vector3(-31.3f, 10.6f, 31.4f);
            else if (key == "house2")
                dest = new Vector3(28.5f, 3.4f, 20.5f);
            else if (key == "spawn" || key == "start")
                dest = new Vector3(9.38f, 1.5f, -25.5f);
            else if (key == "secret")
                dest = new Vector3(39.0f, 9.2f, 40.0f);
            else if (key == "capybara" && propTemplates.TryGetValue("capybara", out GameObject capy) && capy)
                dest = capy.transform.position + Vector3.up * 1.2f + capy.transform.forward * 2f;
            else
            {
                LogError("Unknown landmark. Use: house1, house2, spawn, secret, capybara, or 'tp x y z'.");
                return;
            }
        }
        else if (
            args.Length >= 3
            && TryParseFloat(args[0], out float x)
            && TryParseFloat(args[1], out float y)
            && TryParseFloat(args[2], out float z)
        )
        {
            dest = new Vector3(x, y, z);
        }
        else
        {
            LogError("Usage: tp <x y z | house1 | house2 | spawn | secret | capybara>");
            return;
        }

        Rigidbody rb = SceneCache.PlayerRb;
        if (rb && !rb.isKinematic)
        {
            rb.position = dest;
            rb.linearVelocity = Vector3.zero;
        }
        playerRoot.transform.position = dest;
        LogOk($"Teleported to ({dest.x:0.0}, {dest.y:0.0}, {dest.z:0.0}).");
    }

    private void CmdGive(string[] args)
    {
        if (args.Length == 0)
        {
            LogError("Usage: give <glock|tommy|ak47|shotgun|mg3|malorian|all>");
            return;
        }

        WaveSpawner ws = FindAnyObjectByType<WaveSpawner>();
        WeaponSwitching switcher = ws ? ws.WeaponSwitchingRef : FindAnyObjectByType<WeaponSwitching>();
        Transform holder = ws && ws.WeaponHolder ? ws.WeaponHolder.transform : (switcher ? switcher.transform : null);
        if (!switcher || !holder)
        {
            LogError("WeaponHolder / WeaponSwitching not found in scene.");
            return;
        }

        string key = args[0].ToLowerInvariant();
        if (key == "all")
        {
            string[] allKeys = { "glock", "tommy", "ak47", "shotgun", "mg3", "malorian" };
            int granted = 0;
            for (int i = 0; i < allKeys.Length; i++)
            {
                if (GrantSingleWeapon(allKeys[i], ws, switcher, holder, selectNow: i == allKeys.Length - 1))
                    granted++;
            }
            LogOk($"Unlocked and equipped ALL weapons ({granted} total)!");
            return;
        }

        if (GrantSingleWeapon(key, ws, switcher, holder, selectNow: true))
            LogOk($"Gave and equipped '{key}'.");
        else
            LogError($"Weapon '{key}' not found. Options: glock, tommy, ak47, shotgun, mg3, malorian, all.");
    }

    private bool GrantSingleWeapon(
        string key,
        WaveSpawner ws,
        WeaponSwitching switcher,
        Transform holder,
        bool selectNow
    )
    {
        GameObject weaponObj = null;

        if (key == "glock" || key == "pistol")
        {
            Transform existing = holder.Find("Glock");
            if (existing)
                weaponObj = existing.gameObject;
        }
        else if (key == "malorian" || key == "silverhand")
        {
            Transform existing = holder.Find("Malorian");
            if (existing)
                weaponObj = existing.gameObject;
            else
            {
                WeaponPickUp wp = FindAnyObjectByType<WeaponPickUp>(FindObjectsInactive.Include);
                if (wp && wp.MalorianObject)
                    weaponObj = wp.MalorianObject;
            }
        }
        else if (ws)
        {
            weaponObj = ws.GetMilestoneWeaponObject(key);
        }

        if (!weaponObj)
            return false;

        if (weaponObj.transform.parent != holder)
            weaponObj.transform.SetParent(holder, false);

        switcher.SetWeapons();

        if (selectNow)
        {
            int idx = weaponObj.transform.GetSiblingIndex();
            switcher.Select(idx);
        }

        if (weaponObj.TryGetComponent<Weapon>(out var w))
            w.RefillAmmo(w.magSize * 2);

        return true;
    }

    private void CmdAmmo(string[] args)
    {
        Weapon w = SceneCache.WeaponManager ? SceneCache.WeaponManager.heldWeapon : null;
        if (!w)
        {
            LogError("No active weapon.");
            return;
        }

        int amount = args.Length > 0 && TryParseInt(args[0], out int v) ? v : 999;
        w.RefillAmmo(amount);
        LogOk($"Refilled {w.DisplayName} (+{amount} reserve, mag full: {w.ammo}/{w.allAmmo}).");
    }

    private void CmdInfAmmo(string[] args)
    {
        bool enable = args.Length > 0 ? ParseToggle(args[0], !Weapon.InfiniteAmmoCheat) : !Weapon.InfiniteAmmoCheat;
        Weapon.InfiniteAmmoCheat = enable;
        LogOk($"Infinite ammo {(enable ? "ENABLED" : "DISABLED")}.");
    }

    private void CmdDamage(string[] args)
    {
        Weapon w = SceneCache.WeaponManager ? SceneCache.WeaponManager.heldWeapon : null;
        if (!w)
        {
            LogError("No active weapon.");
            return;
        }
        if (args.Length == 0 || !TryParseInt(args[0], out int dmg))
        {
            LogError("Usage: damage <value>");
            return;
        }

        w.SetConsoleDamage(dmg);
        LogOk($"{w.DisplayName} damage set to {w.damage}.");
    }

    private void CmdFireRate(string[] args)
    {
        Weapon w = SceneCache.WeaponManager ? SceneCache.WeaponManager.heldWeapon : null;
        if (!w)
        {
            LogError("No active weapon.");
            return;
        }
        if (args.Length == 0 || !TryParseFloat(args[0], out float rate))
        {
            LogError("Usage: firerate <shotsPerSecond>");
            return;
        }

        w.SetConsoleFireRate(rate);
        LogOk($"{w.DisplayName} fire rate set to {w.FireRate:0.##} shots/sec.");
    }

    private void CmdPellets(string[] args)
    {
        Weapon w = SceneCache.WeaponManager ? SceneCache.WeaponManager.heldWeapon : null;
        if (!w)
        {
            LogError("No active weapon.");
            return;
        }
        if (args.Length == 0 || !TryParseInt(args[0], out int count))
        {
            LogError("Usage: pellets <count> [spreadDeg]");
            return;
        }

        w.pelletCount = Mathf.Clamp(count, 1, 64);
        if (args.Length >= 2 && TryParseFloat(args[1], out float spread))
            w.pelletSpreadAngle = Mathf.Clamp(spread, 0f, 35f);
        else if (w.pelletCount > 1 && w.pelletSpreadAngle < 0.5f)
            w.pelletSpreadAngle = 5f;

        LogOk($"{w.DisplayName}: {w.pelletCount} pellet(s) per shot, spread {w.pelletSpreadAngle:0.#} deg.");
    }

    private void CmdNoRecoil(string[] args)
    {
        bool enable = args.Length > 0 ? ParseToggle(args[0], !Weapon.NoRecoilCheat) : !Weapon.NoRecoilCheat;
        Weapon.NoRecoilCheat = enable;
        LogOk($"No recoil {(enable ? "ENABLED" : "DISABLED")}.");
    }

    private void CmdUpgrade(string[] args)
    {
        if (args.Length == 0)
        {
            LogInfo(
                $"Upgrades -> Damage: {WeaponUpgrades.DamageLevel}, Mag: {WeaponUpgrades.MagSizeLevel}, Reload: {WeaponUpgrades.ReloadSpeedLevel}/{WeaponUpgrades.MaxReloadLevels}"
            );
            return;
        }

        string kind = args[0].ToLowerInvariant();
        if (kind == "reset")
        {
            WeaponUpgrades.SetLevels(0, 0, 0);
            LogOk("Reset all global weapon upgrades to 0.");
            return;
        }
        if (kind == "max")
        {
            int lvl = args.Length >= 2 && TryParseInt(args[1], out int m) ? m : 10;
            WeaponUpgrades.SetLevels(lvl, lvl, WeaponUpgrades.MaxReloadLevels);
            LogOk(
                $"Maxed upgrades -> Damage: {WeaponUpgrades.DamageLevel}, Mag: {WeaponUpgrades.MagSizeLevel}, Reload: {WeaponUpgrades.ReloadSpeedLevel}."
            );
            return;
        }

        int targetLvl = args.Length >= 2 && TryParseInt(args[1], out int v) ? v : -1;
        if (kind == "dmg" || kind == "damage")
        {
            if (targetLvl >= 0)
                WeaponUpgrades.SetLevels(targetLvl, WeaponUpgrades.MagSizeLevel, WeaponUpgrades.ReloadSpeedLevel);
            else
                WeaponUpgrades.AddDamageLevel();
            LogOk($"Damage upgrade level: {WeaponUpgrades.DamageLevel}.");
        }
        else if (kind == "mag" || kind == "magsize")
        {
            if (targetLvl >= 0)
                WeaponUpgrades.SetLevels(WeaponUpgrades.DamageLevel, targetLvl, WeaponUpgrades.ReloadSpeedLevel);
            else
                WeaponUpgrades.AddMagSizeLevel();
            LogOk($"Mag size upgrade level: {WeaponUpgrades.MagSizeLevel}.");
        }
        else if (kind == "reload")
        {
            if (targetLvl >= 0)
                WeaponUpgrades.SetLevels(WeaponUpgrades.DamageLevel, WeaponUpgrades.MagSizeLevel, targetLvl);
            else
                WeaponUpgrades.AddReloadSpeedLevel();
            LogOk($"Reload upgrade level: {WeaponUpgrades.ReloadSpeedLevel}/{WeaponUpgrades.MaxReloadLevels}.");
        }
        else
        {
            LogError("Usage: upgrade <dmg|mag|reload|max|reset> [level]");
        }
    }

    private void CmdWave(string[] args)
    {
        WaveSpawner ws = FindAnyObjectByType<WaveSpawner>();
        if (!ws)
        {
            LogError("WaveSpawner not found in scene.");
            return;
        }
        if (args.Length == 0 || !TryParseInt(args[0], out int waveNum))
        {
            LogInfo($"Current/Next wave: {ws.nextWave + 1} of {ws.WaveCount}. Usage: wave <1..{ws.WaveCount}>");
            return;
        }

        ws.SetNextWaveFromConsole(waveNum, startImmediately: false);
        LogOk($"Next wave set to {ws.nextWave + 1} (use 'startwave {ws.nextWave + 1}' to jump into it now).");
    }

    private void CmdStartWave(string[] args)
    {
        WaveSpawner ws = FindAnyObjectByType<WaveSpawner>();
        if (!ws)
        {
            LogError("WaveSpawner not found in scene.");
            return;
        }
        if (args.Length == 0 || !TryParseInt(args[0], out int waveNum))
        {
            LogError($"Usage: startwave <1..{ws.WaveCount}>");
            return;
        }

        ws.SetNextWaveFromConsole(waveNum, startImmediately: true);
        LogOk($"Started Wave {ws.nextWave + 1}!");
    }

    private void CmdSkipWave(string[] args)
    {
        int killed = KillAllActiveEnemies();
        LogOk($"Cleared {killed} enemy/enemies to advance the wave.");
    }

    private void CmdDifficulty(string[] args)
    {
        WaveSpawner ws = FindAnyObjectByType<WaveSpawner>();
        if (!ws)
        {
            LogError("WaveSpawner not found in scene.");
            return;
        }

        if (args.Length == 0)
        {
            WaveSpawner.Wave cur = ws.GetActiveWaveConfig();
            LogInfo($"Current Difficulty: {ws.DifficultyLabel}");
            if (cur != null)
            {
                Log(
                    $"  Mago: spd {cur.magoSpeed}, dmg {cur.magoDamage}, cd {cur.magoAttackSpeed:0.##}s, fan={(cur.magoAbility ? $"{cur.magoProjectileCount}x/{cur.magoProjectileDegree}deg" : "OFF")}"
                );
                Log(
                    $"  Runner: spd {cur.runnerSpeed}, dmg {cur.runnerDamage}, cd {cur.runnerAttackSpeed:0.##}s, dash={(cur.runnerAbility ? $"{cur.runnerDashSpeedMultiplier}x" : "OFF")}"
                );
                Log(
                    $"  Rambo: spd {cur.ramboSpeed}, dmg {cur.ramboDamage}, cd {cur.ramboAttackSpeed:0.##}s, mag {cur.ramboMaxAmmo}, lead={(cur.ramboAbility ? "ON" : "OFF")}"
                );
            }
            LogInfo("Usage: difficulty <1..15 | easy | normal | hard | veryhard | insane | nightmare | reset>");
            return;
        }

        string arg = args[0].ToLowerInvariant();
        if (arg == "reset" || arg == "auto" || arg == "default")
        {
            ws.ClearDifficultyOverride();
            LogOk($"Enemy difficulty reset to automatic ({ws.DifficultyLabel}).");
            return;
        }

        WaveSpawner.Wave chosen = null;
        string label = null;

        if (TryParseInt(arg, out int waveNum))
        {
            int clamped = Mathf.Clamp(waveNum, 1, Mathf.Max(1, ws.WaveCount));
            chosen = ws.GetWaveConfig(clamped);
            label = $"Wave {clamped}";
        }
        else if (arg == "easy")
        {
            chosen = ws.GetWaveConfig(1);
            label = "EASY (Wave 1 - no abilities)";
        }
        else if (arg == "normal" || arg == "medium")
        {
            chosen = ws.GetWaveConfig(5);
            label = "NORMAL (Wave 5 - Mago fan)";
        }
        else if (arg == "hard")
        {
            chosen = ws.GetWaveConfig(8);
            label = "HARD (Wave 8 - Mago fan + Runner dash)";
        }
        else if (arg == "veryhard" || arg == "vhard")
        {
            chosen = ws.GetWaveConfig(12);
            label = "VERY HARD (Wave 12 - ALL abilities ON)";
        }
        else if (arg == "insane" || arg == "max")
        {
            chosen = ws.GetWaveConfig(ws.WaveCount);
            label = $"INSANE (Wave {ws.WaveCount} - max wave stats & all abilities)";
        }
        else if (arg == "nightmare" || arg == "hell" || arg == "ultrakill")
        {
            chosen = new WaveSpawner.Wave
            {
                magoSpeed = 12,
                magoDamage = 18,
                magoAttackSpeed = 0.7f,
                magoAbility = true,
                magoProjectileCount = 7,
                magoProjectileDegree = 22,
                runnerSpeed = 14,
                runnerDamage = 15,
                runnerAttackSpeed = 0.45f,
                runnerAbility = true,
                runnerDashSpeedMultiplier = 12,
                ramboSpeed = 13,
                ramboDamage = 8,
                ramboAttackSpeed = 0.12f,
                ramboReloadTime = 1,
                ramboMaxAmmo = 40,
                ramboAbility = true,
                spawnRate = 0.75f,
            };
            label = "NIGHTMARE (Beyond Wave 15 - 7-orb Mago, 12x Dash Runner, Minigun Lead Rambo!)";
        }

        if (chosen == null)
        {
            LogError(
                $"Unknown difficulty '{arg}'. Use: 1..{ws.WaveCount}, easy, normal, hard, veryhard, insane, nightmare, or reset."
            );
            return;
        }

        ws.SetDifficultyOverride(chosen, label);
        LogOk(
            $"Difficulty set to {label}! Applied to all {SceneCache.AliveEnemyCount} alive enemy/enemies & future spawns."
        );
    }

    private void CmdProps(string[] args)
    {
        string filter = args.Length > 0 ? args[0] : null;
        var names = new List<string>(propTemplates.Keys);
        names.Sort(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrEmpty(filter))
            names.RemoveAll(n => n.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0);

        Log("<color=#FF6B57><b>=== SPAWNABLE ENTITIES ===</b></color>");
        if (string.IsNullOrEmpty(filter))
        {
            Log("  <color=#FFD166>Enemies (max 1000):</color> mago, runner, rambo");
            Log("  <color=#FFD166>Pickups (max 10000):</color> beer [health|rage|speed|all], ammo");
            Log("  <color=#FFD166>Radios (max 10000):</color> radio (Danika House), radiostatic");
        }

        if (names.Count == 0)
        {
            LogWarn($"No props matching '{filter}'.");
            return;
        }

        Log($"  <color=#FFD166>Props ({names.Count}, max {MaxPropSpawnCount}):</color>");
        const int perLine = 8;
        for (int i = 0; i < names.Count; i += perLine)
        {
            int take = Mathf.Min(perLine, names.Count - i);
            Log("    <color=#CFCFCF>" + string.Join(", ", names.GetRange(i, take)) + "</color>");
        }
        LogInfo("Use 'spawn <name> [count]', 'launch <name> [force] [count]', or 'clearprops' to clean up.");
    }

    private void CmdClearProps(string[] args)
    {
        int removed = 0;
        for (int i = spawnedProps.Count - 1; i >= 0; i--)
        {
            GameObject go = spawnedProps[i];
            if (go)
            {
                Destroy(go);
                removed++;
            }
        }
        spawnedProps.Clear();
        LogOk($"Cleared {removed} console-spawned prop(s)/item(s).");
    }

    private void CmdKillAll(string[] args)
    {
        int killed = KillAllActiveEnemies();
        LogOk($"Obliterated {killed} enemy/enemies!");
    }

    private int KillAllActiveEnemies()
    {
        var list = EnemyStateManager.AllActiveEnemies;
        int count = list.Count;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            if (list[i])
                list[i].KillEnemy(false);
        }
        return count;
    }

    private void CmdFreezeAI(string[] args)
    {
        bool enable =
            args.Length > 0 ? ParseToggle(args[0], !EnemyStateManager.FreezeAllAI) : !EnemyStateManager.FreezeAllAI;
        EnemyStateManager.FreezeAllAI = enable;
        LogOk($"Enemy AI {(enable ? "FROZEN" : "UNFROZEN")}.");
    }

    private void CmdEnemyScale(string[] args)
    {
        float scale = args.Length > 0 && TryParseFloat(args[0], out float s) ? Mathf.Clamp(s, 0.3f, 4.0f) : 2.0f;
        var list = EnemyStateManager.AllActiveEnemies;
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i])
                list[i].transform.localScale = Vector3.one * scale;
        }
        LogOk($"Scaled {list.Count} alive enemy/enemies to {scale:0.##}x.");
    }

    private void CmdHorde(string[] args)
    {
        int count = args.Length > 0 && TryParseInt(args[0], out int c) ? Mathf.Clamp(c, 1, MaxEnemySpawnCount) : 9;
        int spawned = 0;
        string[] types = { "mago", "runner", "rambo" };
        for (int i = 0; i < count; i++)
        {
            if (
                SpawnEnemyType(
                    types[i % types.Length],
                    1,
                    silent: true,
                    extraSpread: Mathf.Clamp(Mathf.Sqrt(count) * 1.1f, 2.5f, 25f)
                ) > 0
            )
                spawned++;
        }
        LogOk($"Spawned mixed horde of {spawned} enemies!");
    }

    private void CmdWin(string[] args)
    {
        WaveSpawner ws = FindAnyObjectByType<WaveSpawner>();
        if (!ws)
        {
            LogError("WaveSpawner not found.");
            return;
        }
        SetOpen(false);
        ws.TriggerWinFromConsole();
    }

    private void CmdRestart(string[] args)
    {
        SetOpen(false);
        Time.timeScale = 1f;
        SceneLoader.LoadScene("Arena");
    }

    private void CmdSpawn(string[] args)
    {
        if (args.Length == 0)
        {
            CmdProps(Array.Empty<string>());
            return;
        }

        string entity = args[0].ToLowerInvariant();
        int rawCount = 1;
        if (args.Length >= 2 && TryParseInt(args[1], out int parsedCount))
            rawCount = Mathf.Max(1, parsedCount);

        // Enemies
        if (entity == "mago" || entity == "runner" || entity == "rambo")
        {
            SpawnEnemyType(entity, Mathf.Clamp(rawCount, 1, MaxEnemySpawnCount), silent: false);
            return;
        }

        int count = Mathf.Clamp(rawCount, 1, MaxPropSpawnCount);

        // Beers
        if (entity == "beer" || entity == "piwo")
        {
            string[] beerArgs = new string[args.Length - 1];
            Array.Copy(args, 1, beerArgs, 0, beerArgs.Length);
            CmdBeer(beerArgs);
            return;
        }
        if (entity == "healthbeer" || entity == "healthpiwo")
        {
            SpawnBeerKind("health", count);
            return;
        }
        if (entity == "ragebeer" || entity == "ragepiwo")
        {
            SpawnBeerKind("rage", count);
            return;
        }
        if (entity == "speedbeer" || entity == "speedpiwo")
        {
            SpawnBeerKind("speed", count);
            return;
        }

        // Ammo
        if (entity == "ammo" || entity == "ammopack")
        {
            if (!ammoTemplate)
            {
                LogError("Ammo template not found in scene.");
                return;
            }
            SpawnClonedProp(ammoTemplate, "AmmoPack", count, 0f);
            return;
        }

        // Radios
        if (entity == "radio" || entity == "danika" || entity == "danikahouse")
        {
            SpawnRadio(count, danikaHouse: true);
            return;
        }
        if (entity == "radiostatic")
        {
            SpawnRadio(count, danikaHouse: false);
            return;
        }

        // Friendly aliases for user-requested meme props
        string propKey = ResolvePropAlias(entity);
        if (propTemplates.TryGetValue(propKey, out GameObject template) && template)
        {
            SpawnClonedProp(template, propKey, count, 0f);
            return;
        }

        LogError($"Unknown spawn entity '{entity}'. Type 'spawn' with no args to list all.");
    }

    private void CmdBeer(string[] args)
    {
        string kind = "all";
        int count = 1;

        if (args.Length >= 1)
        {
            if (TryParseInt(args[0], out int c))
            {
                count = Mathf.Clamp(c, 1, MaxPropSpawnCount);
            }
            else
            {
                kind = args[0].ToLowerInvariant();
                if (args.Length >= 2 && TryParseInt(args[1], out int c2))
                    count = Mathf.Clamp(c2, 1, MaxPropSpawnCount);
            }
        }

        SpawnBeerKind(kind, count);
    }

    private void SpawnBeerKind(string kind, int count)
    {
        if (kind == "all")
        {
            int spawned = 0;
            Vector3 basePos = GetSpawnPositionInFront(3.2f, 0.35f);
            Vector3 right = GetPlayerFlatRight();
            Vector3 fwd = GetPlayerFlatForward();
            float spread = count > 3 ? Mathf.Clamp(Mathf.Sqrt(count) * 0.65f, 1.5f, 18f) : 0f;
            for (int c = 0; c < count; c++)
            {
                Vector3 rowOffset =
                    count <= 3
                        ? fwd * (c * 1.1f)
                        : new Vector3(
                            UnityEngine.Random.Range(-spread, spread),
                            Mathf.Min(c * 0.03f, 8f),
                            UnityEngine.Random.Range(-spread, spread)
                        );
                if (healthBeerTemplate)
                {
                    InstantiateTrackedProp(healthBeerTemplate, basePos - right * 1.1f + rowOffset, Quaternion.identity);
                    spawned++;
                }
                if (rageBeerTemplate)
                {
                    InstantiateTrackedProp(rageBeerTemplate, basePos + rowOffset, Quaternion.identity);
                    spawned++;
                }
                if (speedBeerTemplate)
                {
                    InstantiateTrackedProp(speedBeerTemplate, basePos + right * 1.1f + rowOffset, Quaternion.identity);
                    spawned++;
                }
            }
            LogOk($"Spawned {spawned} Piwo beer pickup(s) (Health, Rage, Speed)!");
            return;
        }

        GameObject tpl = kind switch
        {
            "health" or "hp" or "heal" => healthBeerTemplate,
            "rage" or "dmg" or "damage" => rageBeerTemplate,
            "speed" or "fast" => speedBeerTemplate,
            _ => null,
        };

        if (!tpl)
        {
            LogError($"Unknown beer type '{kind}'. Use: health, rage, speed, or all.");
            return;
        }

        SpawnClonedProp(tpl, $"{kind} beer", count, 0f);
    }

    private void CmdDanika(string[] args)
    {
        int count = args.Length > 0 && TryParseInt(args[0], out int c) ? Mathf.Clamp(c, 1, MaxPropSpawnCount) : 1;
        SpawnRadio(count, danikaHouse: true);
    }

    private void SpawnRadio(int count, bool danikaHouse)
    {
        if (!propTemplates.TryGetValue("radio", out GameObject radioTpl) || !radioTpl)
        {
            LogError("Radio template not found in scene.");
            return;
        }

        Vector3 basePos = GetSpawnPositionInFront(2.8f, 0.6f);
        float spread = Mathf.Clamp(Mathf.Sqrt(count) * 0.55f, 1.2f, 22f);
        Quaternion rot = Quaternion.LookRotation(-GetPlayerFlatForward(), Vector3.up);
        for (int i = 0; i < count; i++)
        {
            Vector3 offset =
                count > 1
                    ? new Vector3(
                        UnityEngine.Random.Range(-spread, spread),
                        Mathf.Min(i * 0.06f, 12f),
                        UnityEngine.Random.Range(-spread, spread)
                    )
                    : Vector3.zero;
            GameObject clone = InstantiateTrackedProp(radioTpl, basePos + offset, rot);
            if (clone && clone.TryGetComponent<RadioSound>(out var rs))
            {
                if (danikaHouse)
                    rs.PlayDanikaHouse();
                else
                    rs.PlayStatic();
            }
        }

        LogOk(danikaHouse ? $"Spawned {count} Radio(s) blasting DANIKA HOUSE!" : $"Spawned {count} static Radio(s).");
    }

    private void CmdLaunch(string[] args)
    {
        if (args.Length == 0)
        {
            LogError("Usage: launch <prop> [force] [count] (type 'props' to list all)");
            return;
        }

        string key = ResolvePropAlias(args[0].ToLowerInvariant());
        float force = args.Length >= 2 && TryParseFloat(args[1], out float f) ? Mathf.Clamp(f, 2f, 200f) : 28f;
        int count = args.Length >= 3 && TryParseInt(args[2], out int c) ? Mathf.Clamp(c, 1, MaxPropSpawnCount) : 1;

        if (!propTemplates.TryGetValue(key, out GameObject tpl) || !tpl)
        {
            LogError($"Prop '{args[0]}' not found for launch. Type 'props' to list all.");
            return;
        }

        Camera cam = SceneCache.PlayerCamera ? SceneCache.PlayerCamera : Camera.main;
        Vector3 dir = cam ? cam.transform.forward : Vector3.forward;
        Vector3 right = cam ? cam.transform.right : Vector3.right;
        Vector3 up = cam ? cam.transform.up : Vector3.up;
        Vector3 origin = (cam ? cam.transform.position : Vector3.zero) + dir * 1.8f;

        for (int i = 0; i < count; i++)
        {
            Vector3 jitter =
                count > 1
                    ? right * UnityEngine.Random.Range(-0.8f, 0.8f)
                        + up * UnityEngine.Random.Range(-0.5f, 0.5f)
                        + dir * UnityEngine.Random.Range(0f, Mathf.Min(count * 0.05f, 6f))
                    : Vector3.zero;
            Vector3 shotDir =
                count > 1
                    ? (
                        dir
                        + right * UnityEngine.Random.Range(-0.18f, 0.18f)
                        + up * UnityEngine.Random.Range(-0.12f, 0.15f)
                    ).normalized
                    : dir;

            GameObject clone = InstantiateTrackedProp(tpl, origin + jitter, Quaternion.LookRotation(shotDir));
            if (key == "radio" && clone.TryGetComponent<RadioSound>(out var rs))
                rs.PlayDanikaHouse();

            if (!clone.TryGetComponent<Rigidbody>(out var rb))
                rb = clone.AddComponent<Rigidbody>();

            rb.isKinematic = false;
            rb.useGravity = true;
            rb.AddForce(shotDir * force, ForceMode.VelocityChange);
            rb.AddTorque(UnityEngine.Random.insideUnitSphere * 8f, ForceMode.VelocityChange);
        }

        LogOk($"Launched {count} '{key}'(s) at force {force:0.#}!");
    }

    private void CmdBuff(string[] args)
    {
        if (args.Length == 0)
        {
            LogError("Usage: buff <rage|speed|both> [seconds]");
            return;
        }

        string kind = args[0].ToLowerInvariant();
        float duration = args.Length >= 2 && TryParseFloat(args[1], out float d) ? Mathf.Clamp(d, 1f, 600f) : 30f;

        PiwoBuffHUD hud = PiwoBuffHUD.EnsureInitialized(piwoIndicatorObj);
        if (!hud)
        {
            LogError("PiwoBuffHUD could not initialize in this scene.");
            return;
        }

        bool didAny = false;
        if (kind == "rage" || kind == "both" || kind == "all")
        {
            Weapon w = SceneCache.WeaponManager ? SceneCache.WeaponManager.heldWeapon : null;
            if (hud.IsBuffActive(PiwoBuffType.Rage))
            {
                hud.ActivateOrRefreshBuff(PiwoBuffType.Rage, rageBeerIcon, duration, null);
            }
            else
            {
                int bonus = w ? w.damage : 0;
                if (w)
                    w.damage += bonus;
                Weapon capW = w;
                int capBonus = bonus;
                hud.ActivateOrRefreshBuff(PiwoBuffType.Rage, rageBeerIcon, duration, () =>
                {
                    if (capW)
                        capW.damage -= capBonus;
                });
            }
            didAny = true;
        }

        if (kind == "speed" || kind == "both" || kind == "all")
        {
            PlayerMovement pm = SceneCache.PlayerMovement;
            if (pm)
            {
                if (hud.IsBuffActive(PiwoBuffType.Speed))
                {
                    hud.ActivateOrRefreshBuff(PiwoBuffType.Speed, speedBeerIcon, duration, null);
                }
                else
                {
                    float savedWalk = pm.walkSpeed;
                    float savedJump = pm.jumpForce;
                    pm.walkSpeed = Mathf.Max(pm.walkSpeed * 1.5f, 18f);
                    pm.desiredMoveSpeed = pm.walkSpeed;
                    pm.jumpForce = Mathf.Max(pm.jumpForce * 1.4f, 14f);
                    PlayerMovement capPm = pm;
                    hud.ActivateOrRefreshBuff(PiwoBuffType.Speed, speedBeerIcon, duration, () =>
                    {
                        if (capPm)
                        {
                            capPm.walkSpeed = savedWalk;
                            capPm.jumpForce = savedJump;
                        }
                    });
                }
                didAny = true;
            }
        }

        if (didAny)
            LogOk($"Activated {kind.ToUpperInvariant()} Piwo buff for {duration:0.#}s!");
        else
            LogError("Usage: buff <rage|speed|both> [seconds]");
    }

    private void CmdParty(string[] args)
    {
        SpawnRadio(1, danikaHouse: true);
        SpawnBeerKind("all", 1);
        if (propTemplates.TryGetValue("petokutka", out GameObject box) && box)
            SpawnClonedProp(box, "PetoKutka", 1, 0f);
        if (propTemplates.TryGetValue("capybara", out GameObject capy) && capy)
            SpawnClonedProp(capy, "Capybara", 1, 0f);
        Log("<color=#FF77FF><b>DANIKA HOUSE PARTY STARTED!</b></color>");
    }

    private void CmdExplode(string[] args)
    {
        float radius = args.Length >= 1 && TryParseFloat(args[0], out float r) ? Mathf.Clamp(r, 2f, 80f) : 16f;
        float force = args.Length >= 2 && TryParseFloat(args[1], out float f) ? Mathf.Clamp(f, 5f, 150f) : 35f;

        Vector3 center = GetSpawnPositionInFront(6f, 0.5f);
        Collider[] hits = Physics.OverlapSphere(center, radius);
        int blastedProps = 0;
        int blastedEnemies = 0;
        var seenEnemies = new HashSet<EnemyStateManager>();

        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i];
            if (!c)
                continue;

            EnemyStateManager enemy = c.GetComponentInParent<EnemyStateManager>();
            if (enemy && seenEnemies.Add(enemy))
            {
                enemy.KillEnemy(false);
                blastedEnemies++;
                continue;
            }

            Rigidbody rb = c.attachedRigidbody;
            if (rb && !rb.isKinematic && rb != SceneCache.PlayerRb)
            {
                rb.AddExplosionForce(force, center, radius, 1.5f, ForceMode.VelocityChange);
                blastedProps++;
            }
        }

        if (SceneCache.BloodExplosion)
            ObjectPoolManager.SpawnParticle(SceneCache.BloodExplosion, center, Quaternion.identity, 1f);

        LogOk(
            $"BOOM! Blasted {blastedProps} prop(s) and obliterated {blastedEnemies} enemy/enemies (radius {radius:0.#}m)."
        );
    }

    private void CmdRain(string[] args)
    {
        RainChance rc = FindAnyObjectByType<RainChance>(FindObjectsInactive.Include);
        if (!rc)
        {
            LogError("Rain object not found in this scene.");
            return;
        }

        bool enable = args.Length > 0 ? ParseToggle(args[0], !rc.IsRaining) : !rc.IsRaining;
        rc.SetRain(enable);
        LogOk(
            $"Rain {(enable ? "ENABLED (wind shifted to storm profile)" : "DISABLED (wind shifted to clear profile)")}."
        );
    }

    private void CmdWind(string[] args)
    {
        PsxPineWindController wind = FindAnyObjectByType<PsxPineWindController>(FindObjectsInactive.Include);
        if (!wind)
        {
            LogError("PSXTreeWind controller not found in this scene.");
            return;
        }

        wind.EnsureDefaultProfiles();
        if (args.Length == 0)
        {
            LogInfo(
                $"Active Wind: [{(int)wind.activeProfile}] {wind.activeProfile} | LiveStrength={wind.CurrentLiveWind:0.00} | Yaw={wind.transform.eulerAngles.y:0}°"
            );
            LogInfo("Profiles: 0=calm, 1=light, 2=breeze, 3=strong, 4=storm, or 'wind random'");
            return;
        }

        string key = args[0].ToLowerInvariant();
        if (key == "random" || key == "rand")
        {
            RainChance rc = FindAnyObjectByType<RainChance>(FindObjectsInactive.Include);
            wind.RandomizeDirection();
            wind.RollWeatherProfile(rc && rc.IsRaining, instant: false);
            LogOk(
                $"Randomized wind -> [{(int)wind.activeProfile}] {wind.activeProfile}, Yaw={wind.transform.eulerAngles.y:0}°."
            );
            return;
        }

        int idx = -1;
        if (int.TryParse(key, out int parsed) && parsed >= 0 && parsed <= 4)
            idx = parsed;
        else if (key.Contains("calm"))
            idx = 0;
        else if (key.Contains("light"))
            idx = 1;
        else if (key.Contains("mod") || key.Contains("breeze"))
            idx = 2;
        else if (key.Contains("strong") || key.Contains("gust"))
            idx = 3;
        else if (key.Contains("storm") || key.Contains("rain") || key.Contains("heavy"))
            idx = 4;

        if (idx < 0)
        {
            LogError("Unknown wind profile. Use 0..4, calm, light, breeze, strong, storm, or random.");
            return;
        }

        wind.ApplyProfile(idx, instant: false);
        LogOk($"Blending wind to profile [{idx}] {wind.profiles[idx].name}.");
    }

    private void CmdTimeScale(string[] args)
    {
        if (args.Length == 0 || !TryParseFloat(args[0], out float ts))
        {
            LogInfo($"Current timeScale: {activeTimeScale:0.##}. Usage: timescale <0.1..5>");
            return;
        }

        activeTimeScale = Mathf.Clamp(ts, 0.1f, 5.0f);
        savedTimeScale = activeTimeScale;
        if (!isOpen)
            Time.timeScale = activeTimeScale;
        LogOk($"TimeScale set to {activeTimeScale:0.##}x (applies when console closes).");
    }

    private void CmdSecretDoor(string[] args)
    {
        WaveSpawner ws = FindAnyObjectByType<WaveSpawner>();
        GameObject door = ws ? ws.SecretDoor : GameObject.Find("SecretDoor");
        if (!door)
        {
            LogError("SecretDoor not found in scene.");
            return;
        }

        bool open =
            args.Length > 0
                ? (args[0].Equals("open", StringComparison.OrdinalIgnoreCase) || ParseToggle(args[0], door.activeSelf))
                : door.activeSelf;

        door.SetActive(!open);
        LogOk($"Secret Malorian door {(open ? "OPENED" : "CLOSED")}.");
    }

    private void CmdAbilities(string[] args)
    {
        WaveSpawner ws = FindAnyObjectByType<WaveSpawner>();
        GameObject ab = ws ? ws.AbilitiesObject : null;
        if (!ab)
        {
            LogError("Abilities object not found in scene.");
            return;
        }

        bool enable = args.Length > 0 ? ParseToggle(args[0], !ab.activeSelf) : !ab.activeSelf;
        ab.SetActive(enable);
        LogOk($"Upgrade pedestals {(enable ? "SHOWN" : "HIDDEN")}.");
    }

    private void CmdMusic(string[] args)
    {
        AudioManager am = SceneCache.AudioManager;
        if (!am)
        {
            LogError("AudioManager not found.");
            return;
        }
        if (args.Length == 0)
        {
            LogError("Usage: music <arena|start|win|death|stop>");
            return;
        }

        switch (args[0].ToLowerInvariant())
        {
            case "arena":
                am.PlayArenaMusic();
                LogOk("Playing Arena soundtrack.");
                break;
            case "start":
                am.PlayStartMusic();
                LogOk("Playing Start soundtrack.");
                break;
            case "win":
                am.StopMusic();
                am.PlayWinMusic();
                LogOk("Playing Win music.");
                break;
            case "death":
                am.StopMusic();
                am.PlayDeathMusic();
                LogOk("Playing Death music.");
                break;
            case "stop":
                am.StopMusic();
                LogOk("Stopped music.");
                break;
            default:
                LogError("Usage: music <arena|start|win|death|stop>");
                break;
        }
    }

    // -------------------------------------------------------------------------
    // Spawning Helpers
    // -------------------------------------------------------------------------
    private int SpawnEnemyType(string type, int count, bool silent, float extraSpread = -1f)
    {
        WaveSpawner ws = FindAnyObjectByType<WaveSpawner>();
        if (!ws)
        {
            if (!silent)
                LogError("WaveSpawner not found in scene.");
            return 0;
        }

        GameObject prefab = type switch
        {
            "mago" => ws.MagoPrefab,
            "runner" => ws.RunnerPrefab,
            "rambo" => ws.RamboPrefab,
            _ => null,
        };

        if (!prefab)
        {
            if (!silent)
                LogError($"Enemy prefab '{type}' missing on WaveSpawner.");
            return 0;
        }

        Vector3 basePos = GetSpawnPositionInFront(6.5f, 0f);
        float spreadRange = extraSpread > 0f ? extraSpread : Mathf.Clamp(Mathf.Sqrt(count) * 1.25f, 2.5f, 28f);
        int spawned = 0;

        for (int i = 0; i < count; i++)
        {
            Vector3 spread =
                (count > 1 || extraSpread > 0f)
                    ? new Vector3(
                        UnityEngine.Random.Range(-spreadRange, spreadRange),
                        0f,
                        UnityEngine.Random.Range(-spreadRange, spreadRange)
                    )
                    : Vector3.zero;
            Vector3 desired = basePos + spread;

            Vector3 spawnPos = desired;
            if (NavMesh.SamplePosition(desired, out NavMeshHit hit, 12f, NavMesh.AllAreas))
                spawnPos = hit.position;

            if (ws.SpawnEnemyFromConsole(prefab, spawnPos, Quaternion.identity))
                spawned++;
        }

        if (!silent)
            LogOk($"Spawned {spawned} {type}(s) in front of you.");
        return spawned;
    }

    private void SpawnClonedProp(GameObject template, string label, int count, float forwardImpulse)
    {
        Vector3 basePos = GetSpawnPositionInFront(3.0f, 0.7f);
        float spread = Mathf.Clamp(Mathf.Sqrt(count) * 0.55f, 1.2f, 22f);
        for (int i = 0; i < count; i++)
        {
            Vector3 jitter =
                count > 1
                    ? new Vector3(
                        UnityEngine.Random.Range(-spread, spread),
                        Mathf.Min(i * 0.045f, 14f),
                        UnityEngine.Random.Range(-spread, spread)
                    )
                    : Vector3.zero;

            GameObject clone = InstantiateTrackedProp(template, basePos + jitter, template.transform.rotation);
            if (forwardImpulse > 0f && clone && clone.TryGetComponent<Rigidbody>(out var rb))
                rb.AddForce(GetPlayerFlatForward() * forwardImpulse, ForceMode.VelocityChange);
        }

        LogOk($"Spawned {count} {label}(s).");
    }

    private GameObject InstantiateTrackedProp(GameObject template, Vector3 position, Quaternion rotation)
    {
        GameObject clone = InstantiateClean(template, position, rotation);
        if (clone)
            spawnedProps.Add(clone);
        return clone;
    }

    private static GameObject InstantiateClean(GameObject template, Vector3 position, Quaternion rotation)
    {
        GameObject clone = Instantiate(template, position, rotation);
        clone.transform.localScale = template.transform.lossyScale;
        if (!clone.activeSelf)
            clone.SetActive(true);

        if (clone.TryGetComponent<Rigidbody>(out var rb) && !rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        if (clone.TryGetComponent<Secret>(out var secret))
            secret.ResetSecret();

        return clone;
    }

    private static string ResolvePropAlias(string key)
    {
        return key switch
        {
            "petokutkabox" or "kutka" or "peto" or "box" => "petokutka",
            "poo" or "hovno" or "shit" or "turd" => "poop",
            "cola" or "coca" or "soda" or "coke" => "cocacola",
            "capy" => "capybara",
            "tp" or "paper" => "toiletpaper",
            "trash" or "bag" => "garbage",
            _ => key,
        };
    }

    private Vector3 GetSpawnPositionInFront(float distance, float yOffset)
    {
        Camera cam = SceneCache.PlayerCamera ? SceneCache.PlayerCamera : Camera.main;
        if (cam)
        {
            Ray ray = new(cam.transform.position, cam.transform.forward);
            int mask = ~((1 << 2) | (1 << 3) | (1 << 5) | (1 << 7) | (1 << 8) | (1 << 9));
            if (Physics.Raycast(ray, out RaycastHit hit, distance, mask, QueryTriggerInteraction.Ignore))
                return hit.point - cam.transform.forward * 0.65f + Vector3.up * yOffset;

            return cam.transform.position + cam.transform.forward * distance + Vector3.up * (yOffset * 0.5f);
        }

        GameObject playerRoot = SceneCache.PlayerRoot;
        if (playerRoot)
            return playerRoot.transform.position + playerRoot.transform.forward * distance + Vector3.up * yOffset;

        return Vector3.up * yOffset;
    }

    private Vector3 GetPlayerFlatForward()
    {
        Camera cam = SceneCache.PlayerCamera ? SceneCache.PlayerCamera : Camera.main;
        Vector3 fwd = cam ? cam.transform.forward : Vector3.forward;
        fwd.y = 0f;
        return fwd.sqrMagnitude > 0.001f ? fwd.normalized : Vector3.forward;
    }

    private Vector3 GetPlayerFlatRight()
    {
        return Vector3.Cross(Vector3.up, GetPlayerFlatForward()).normalized;
    }

    // -------------------------------------------------------------------------
    // Parsing & Logging Helpers
    // -------------------------------------------------------------------------
    private static bool ParseToggle(string token, bool fallback)
    {
        string t = token.ToLowerInvariant();
        if (t == "1" || t == "on" || t == "true" || t == "yes" || t == "enable")
            return true;
        if (t == "0" || t == "off" || t == "false" || t == "no" || t == "disable")
            return false;
        return fallback;
    }

    private static bool TryParseInt(string s, out int value) =>
        int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

    private static bool TryParseFloat(string s, out float value) =>
        float.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    private static string EscapeRichText(string s) => s.Replace("<", "&lt;").Replace(">", "&gt;");

    private void Log(string richLine)
    {
        logLines.Add(richLine);
        while (logLines.Count > MaxLogLines)
            logLines.RemoveAt(0);
        RefreshLogText();
    }

    private void LogOk(string msg) => Log($"<color=#7CFC8A>{EscapeRichText(msg)}</color>");

    private void LogInfo(string msg) => Log($"<color=#7FD8FF>{EscapeRichText(msg)}</color>");

    private void LogWarn(string msg) => Log($"<color=#FFB84D>{EscapeRichText(msg)}</color>");

    private void LogError(string msg) => Log($"<color=#FF5C5C>{EscapeRichText(msg)}</color>");

    private void RefreshLogText()
    {
        if (!logText)
            return;
        var sb = new StringBuilder(logLines.Count * 48);
        for (int i = 0; i < logLines.Count; i++)
        {
            if (i > 0)
                sb.Append('\n');
            sb.Append(logLines[i]);
        }
        logText.text = sb.ToString();
        ScrollToBottom();
    }

    private void ScrollToBottom()
    {
        if (!logScrollRect)
            return;
        Canvas.ForceUpdateCanvases();
        logScrollRect.verticalNormalizedPosition = 0f;
    }

    // -------------------------------------------------------------------------
    // Runtime Console UI Construction (matches LELDOOM retro crimson/dark theme)
    // -------------------------------------------------------------------------
    private void BuildUI()
    {
        consoleFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");

        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;

        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(2560f, 1440f);
        scaler.matchWidthOrHeight = 0.5f;

        gameObject.AddComponent<GraphicRaycaster>();

        // Drop-down panel covering top 50% of screen
        panelRoot = new GameObject("ConsolePanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panelRoot.transform.SetParent(transform, false);
        RectTransform panelRt = panelRoot.GetComponent<RectTransform>();
        panelRt.anchorMin = new Vector2(0f, 0.50f);
        panelRt.anchorMax = new Vector2(1f, 1f);
        panelRt.offsetMin = Vector2.zero;
        panelRt.offsetMax = Vector2.zero;

        Image panelBg = panelRoot.GetComponent<Image>();
        panelBg.color = new Color(0.05f, 0.02f, 0.02f, 0.92f);

        // Bottom crimson accent border
        var borderObj = new GameObject("BottomBorder", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        borderObj.transform.SetParent(panelRoot.transform, false);
        RectTransform borderRt = borderObj.GetComponent<RectTransform>();
        borderRt.anchorMin = new Vector2(0f, 0f);
        borderRt.anchorMax = new Vector2(1f, 0f);
        borderRt.pivot = new Vector2(0.5f, 0f);
        borderRt.sizeDelta = new Vector2(0f, 4f);
        borderObj.GetComponent<Image>().color = new Color(0.78f, 0.14f, 0.10f, 0.95f);

        // Header bar
        var headerObj = new GameObject("Header", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        headerObj.transform.SetParent(panelRoot.transform, false);
        RectTransform headerRt = headerObj.GetComponent<RectTransform>();
        headerRt.anchorMin = new Vector2(0f, 1f);
        headerRt.anchorMax = new Vector2(1f, 1f);
        headerRt.pivot = new Vector2(0.5f, 1f);
        headerRt.sizeDelta = new Vector2(0f, 46f);
        headerObj.GetComponent<Image>().color = new Color(0.14f, 0.03f, 0.02f, 0.96f);

        var headerTxtObj = new GameObject(
            "HeaderText",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI)
        );
        headerTxtObj.transform.SetParent(headerObj.transform, false);
        RectTransform hTxtRt = headerTxtObj.GetComponent<RectTransform>();
        hTxtRt.anchorMin = Vector2.zero;
        hTxtRt.anchorMax = Vector2.one;
        hTxtRt.offsetMin = new Vector2(24f, 0f);
        hTxtRt.offsetMax = new Vector2(-24f, 0f);
        TextMeshProUGUI hTmp = headerTxtObj.GetComponent<TextMeshProUGUI>();
        if (consoleFont)
            hTmp.font = consoleFont;
        hTmp.fontSize = 22f;
        hTmp.fontStyle = FontStyles.Bold;
        hTmp.color = new Color(0.95f, 0.85f, 0.78f, 0.95f);
        hTmp.alignment = TextAlignmentOptions.MidlineLeft;
        hTmp.text =
            "LELDOOM DEVELOPER CONSOLE   |   'help' = COMMANDS   |   TAB = AUTOCOMPLETE   |   UP/DOWN = HISTORY   |   F1 / ESC = CLOSE";

        // Scrollable output area
        var scrollObj = new GameObject("LogScroll", typeof(RectTransform), typeof(ScrollRect));
        scrollObj.transform.SetParent(panelRoot.transform, false);
        RectTransform scrollRt = scrollObj.GetComponent<RectTransform>();
        scrollRt.anchorMin = new Vector2(0f, 0f);
        scrollRt.anchorMax = new Vector2(1f, 1f);
        scrollRt.offsetMin = new Vector2(20f, 76f);
        scrollRt.offsetMax = new Vector2(-20f, -54f);

        var viewportObj = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
        viewportObj.transform.SetParent(scrollObj.transform, false);
        RectTransform vpRt = viewportObj.GetComponent<RectTransform>();
        vpRt.anchorMin = Vector2.zero;
        vpRt.anchorMax = Vector2.one;
        vpRt.offsetMin = Vector2.zero;
        vpRt.offsetMax = Vector2.zero;
        viewportObj.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);

        var contentObj = new GameObject(
            "Content",
            typeof(RectTransform),
            typeof(ContentSizeFitter),
            typeof(VerticalLayoutGroup)
        );
        contentObj.transform.SetParent(viewportObj.transform, false);
        RectTransform contentRt = contentObj.GetComponent<RectTransform>();
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0f, 1f);
        contentRt.offsetMin = Vector2.zero;
        contentRt.offsetMax = Vector2.zero;

        ContentSizeFitter csf = contentObj.GetComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        VerticalLayoutGroup vlg = contentObj.GetComponent<VerticalLayoutGroup>();
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        vlg.padding = new RectOffset(8, 8, 6, 8);

        var logTxtObj = new GameObject(
            "LogText",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI)
        );
        logTxtObj.transform.SetParent(contentObj.transform, false);
        TextMeshProUGUI lTmp = logTxtObj.GetComponent<TextMeshProUGUI>();
        if (consoleFont)
            lTmp.font = consoleFont;
        lTmp.fontSize = 24f;
        lTmp.color = new Color(0.94f, 0.92f, 0.88f, 1f);
        lTmp.alignment = TextAlignmentOptions.TopLeft;
        lTmp.textWrappingMode = TextWrappingModes.Normal;
        lTmp.richText = true;
        lTmp.raycastTarget = false;
        logText = lTmp;

        logScrollRect = scrollObj.GetComponent<ScrollRect>();
        logScrollRect.viewport = vpRt;
        logScrollRect.content = contentRt;
        logScrollRect.horizontal = false;
        logScrollRect.vertical = true;
        logScrollRect.movementType = ScrollRect.MovementType.Clamped;
        logScrollRect.scrollSensitivity = 35f;

        // Input bar at bottom of console panel
        var inputBar = new GameObject(
            "InputBar",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(TMP_InputField)
        );
        inputBar.transform.SetParent(panelRoot.transform, false);
        RectTransform barRt = inputBar.GetComponent<RectTransform>();
        barRt.anchorMin = new Vector2(0f, 0f);
        barRt.anchorMax = new Vector2(1f, 0f);
        barRt.pivot = new Vector2(0.5f, 0f);
        barRt.anchoredPosition = new Vector2(0f, 10f);
        barRt.sizeDelta = new Vector2(-40f, 56f);
        inputBar.GetComponent<Image>().color = new Color(0.11f, 0.04f, 0.04f, 0.98f);

        // Prompt ">"
        var promptObj = new GameObject(
            "Prompt",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI)
        );
        promptObj.transform.SetParent(inputBar.transform, false);
        RectTransform pRt = promptObj.GetComponent<RectTransform>();
        pRt.anchorMin = new Vector2(0f, 0f);
        pRt.anchorMax = new Vector2(0f, 1f);
        pRt.pivot = new Vector2(0f, 0.5f);
        pRt.sizeDelta = new Vector2(42f, 0f);
        pRt.anchoredPosition = new Vector2(10f, 0f);
        TextMeshProUGUI pTmp = promptObj.GetComponent<TextMeshProUGUI>();
        if (consoleFont)
            pTmp.font = consoleFont;
        pTmp.fontSize = 30f;
        pTmp.fontStyle = FontStyles.Bold;
        pTmp.color = new Color(0.95f, 0.25f, 0.18f, 1f);
        pTmp.alignment = TextAlignmentOptions.Center;
        pTmp.text = ">";
        pTmp.raycastTarget = false;

        // Text Area inside InputField
        var textArea = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
        textArea.transform.SetParent(inputBar.transform, false);
        RectTransform taRt = textArea.GetComponent<RectTransform>();
        taRt.anchorMin = Vector2.zero;
        taRt.anchorMax = Vector2.one;
        taRt.offsetMin = new Vector2(54f, 6f);
        taRt.offsetMax = new Vector2(-18f, -6f);

        var placeholderObj = new GameObject(
            "Placeholder",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI)
        );
        placeholderObj.transform.SetParent(textArea.transform, false);
        RectTransform phRt = placeholderObj.GetComponent<RectTransform>();
        phRt.anchorMin = Vector2.zero;
        phRt.anchorMax = Vector2.one;
        phRt.offsetMin = Vector2.zero;
        phRt.offsetMax = Vector2.zero;
        TextMeshProUGUI phTmp = placeholderObj.GetComponent<TextMeshProUGUI>();
        if (consoleFont)
            phTmp.font = consoleFont;
        phTmp.fontSize = 26f;
        phTmp.fontStyle = FontStyles.Italic;
        phTmp.color = new Color(0.75f, 0.68f, 0.65f, 0.45f);
        phTmp.alignment = TextAlignmentOptions.MidlineLeft;
        phTmp.text = "Enter command... (e.g. help, god, give all, spawn radio, spawn petokutka, party)";

        var inputTextObj = new GameObject(
            "Text",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI)
        );
        inputTextObj.transform.SetParent(textArea.transform, false);
        RectTransform itRt = inputTextObj.GetComponent<RectTransform>();
        itRt.anchorMin = Vector2.zero;
        itRt.anchorMax = Vector2.one;
        itRt.offsetMin = Vector2.zero;
        itRt.offsetMax = Vector2.zero;
        TextMeshProUGUI itTmp = inputTextObj.GetComponent<TextMeshProUGUI>();
        if (consoleFont)
            itTmp.font = consoleFont;
        itTmp.fontSize = 26f;
        itTmp.color = new Color(0.98f, 0.96f, 0.92f, 1f);
        itTmp.alignment = TextAlignmentOptions.MidlineLeft;

        inputField = inputBar.GetComponent<TMP_InputField>();
        inputField.textViewport = taRt;
        inputField.textComponent = itTmp;
        inputField.placeholder = phTmp;
        if (consoleFont)
            inputField.fontAsset = consoleFont;
        inputField.pointSize = 26f;
        inputField.lineType = TMP_InputField.LineType.SingleLine;
        inputField.caretColor = new Color(1f, 0.35f, 0.25f, 1f);
        inputField.selectionColor = new Color(0.85f, 0.2f, 0.15f, 0.45f);
        inputField.caretWidth = 3;
        inputField.resetOnDeActivation = false;
        inputField.restoreOriginalTextOnEscape = false;

        panelRoot.SetActive(false);
    }
}
