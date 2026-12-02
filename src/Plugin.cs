using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace HudRemover
{
    [BepInPlugin("NoSlopAllowed.ThePlanetCrafter.HudRemover", "(UI) Hud Remover", "1.0.0")]
    public sealed partial class Plugin : BaseUnityPlugin
    {
        private ConfigEntry<bool> _showOtherHud = null!;
        private ConfigEntry<bool> _showCrosshair = null!;
        private ConfigEntry<bool> _showCompass = null!;
        private ConfigEntry<bool> _showToxins = null!;
        private ConfigEntry<bool> _showHealth = null!;
        private ConfigEntry<bool> _showStamina = null!;
        private ConfigEntry<bool> _showTemperature = null!;
        private ConfigEntry<bool> _showOxygen = null!;
        private ConfigEntry<bool> _showWater = null!;
        private ConfigEntry<bool> _showFood = null!;
        private ConfigEntry<bool> _showHudInInventory = null!;
        private ConfigEntry<bool> _showTerraformationIndex = null!;
        private ConfigEntry<float> _lowThreshold = null!;
        private ConfigEntry<float> _crosshairIdleTimeout = null!;

        private readonly Dictionary<Graphic, GraphicState> _graphicStates = new Dictionary<Graphic, GraphicState>();
        private readonly List<Transform> _hudRoots = new List<Transform>();
        private readonly List<InventoryRootState> _inventoryRoots = new List<InventoryRootState>();
        private readonly List<Transform> _terraformationRoots = new List<Transform>();
        private readonly List<MonoBehaviour> _sceneComponents = new List<MonoBehaviour>();
        private readonly HashSet<string> _missingGaugeWarnings = new HashSet<string>();
        private readonly HashSet<string> _textReadWarnings = new HashSet<string>();
        private readonly Dictionary<HudCategory, GaugeReadResult> _gaugeReadings = new Dictionary<HudCategory, GaugeReadResult>();
        private float _refreshAt;
        private float _nextInventoryCheckTime;
        private float _lastInputTime;
        private bool _warnedNoHud;
        private bool _inventoryOpen;
        private bool _refreshPending = true;
        private int _gaugeReadFrame = -1;

        private sealed class GraphicState
        {
            public bool OriginalEnabled;
            public bool LastAppliedEnabled;
            public HudCategory Category;
            public Image? FillImage;
        }

        private sealed class GaugeReadResult
        {
            public bool Found;
            public float Ratio;
        }

        private sealed class InventoryRootState
        {
            public Transform Root = null!;
            public readonly List<InventoryGraphicState> Graphics = new List<InventoryGraphicState>();
        }

        private sealed class InventoryGraphicState
        {
            public Graphic Graphic = null!;
            public CanvasGroup[] CanvasGroups = Array.Empty<CanvasGroup>();
            public Canvas[] Canvases = Array.Empty<Canvas>();
        }

        private enum HudCategory
        {
            Crosshair,
            Oxygen,
            Water,
            Food,
            Compass,
            Toxins,
            Health,
            Stamina,
            Temperature,
            TerraformationIndex,
            Inventory,
            Menu,
            Other
        }

        private void Awake()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            _refreshAt = Time.unscaledTime + 1.5f;
            _lastInputTime = Time.unscaledTime;

            _showOtherHud = Config.Bind("HUD", "Show Other HUD", false, "Show HUD elements not covered by the specific options below.");
            _showCrosshair = Config.Bind("HUD", "Show Crosshair", true, "Show the crosshair.");
            _crosshairIdleTimeout = Config.Bind(
                "HUD",
                "Crosshair Idle Timeout",
                0f,
                new ConfigDescription("Hide the crosshair after this many seconds without input. Set to 0 to disable idle hiding.", new AcceptableValueRange<float>(0f, 3600f)));
            _showCompass = Config.Bind("HUD", "Show Compass", false, "Show the compass.");
            _showToxins = Config.Bind("HUD", "Show Toxins", true, "Show the toxins indicator.");
            _showHealth = Config.Bind("HUD", "Show Health", false, "Show the health indicator.");
            _showStamina = Config.Bind("HUD", "Show Stamina", false, "Show the stamina indicator.");
            _showTemperature = Config.Bind("HUD", "Show Temperature", true, "Show the temperature indicator.");
            _showOxygen = Config.Bind("Survival Meters", "Show Oxygen When Low", true, "Show the oxygen meter only when its level is at or below the low threshold.");
            _showWater = Config.Bind("Survival Meters", "Show Water When Low", true, "Show the water/thirst meter only when its level is at or below the low threshold.");
            _showFood = Config.Bind("Survival Meters", "Show Food When Low", true, "Show the food/hunger meter only when its level is at or below the low threshold.");
            _showHudInInventory = Config.Bind("Survival Meters", "Show In Inventory", true, "Show the game's default HUD while the inventory is open.");
            _showTerraformationIndex = Config.Bind("HUD", "Show Terraformation Index", false, "Show the terraformation index HUD.");
            _lowThreshold = Config.Bind(
                "Survival Meters",
                "Low Threshold",
                0.25f,
                new ConfigDescription("Show a survival meter at or below this fraction of its maximum.", new AcceptableValueRange<float>(0f, 1f)));

            Logger.LogInfo("(UI) Hud Remover loaded.");
        }

        private void Update()
        {
            if (_crosshairIdleTimeout.Value > 0f && HasCurrentInput())
                _lastInputTime = Time.unscaledTime;

            if (Keyboard.current?.tabKey.wasPressedThisFrame == true)
            {
                _inventoryOpen = !_inventoryOpen;
                _nextInventoryCheckTime = Time.unscaledTime + (_inventoryOpen ? 0.25f : 1.25f);
            }

            if (_refreshPending && Time.unscaledTime >= _refreshAt)
            {
                RefreshHudGraphics();
                _refreshPending = false;
            }

            if (Time.unscaledTime >= _nextInventoryCheckTime)
            {
                _inventoryOpen = IsInventoryOpen();
                _nextInventoryCheckTime = Time.unscaledTime + 0.02f;
            }

            ApplyVisibility();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            RestoreGraphics();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single)
                return;

            _refreshPending = true;
            _refreshAt = Time.unscaledTime + 1.5f;
        }

        private void RestoreGraphics()
        {
            foreach (var entry in _graphicStates)
            {
                var graphic = entry.Key;
                if (graphic != null && graphic.enabled == entry.Value.LastAppliedEnabled)
                    graphic.enabled = entry.Value.OriginalEnabled;
            }

            _graphicStates.Clear();
        }
    }
}
