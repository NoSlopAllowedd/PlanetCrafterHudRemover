using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

namespace HudRemover
{
    public sealed partial class Plugin
    {
        private void RefreshHudGraphics()
        {
            RestoreGraphics();
            _hudRoots.Clear();
            _inventoryRoots.Clear();
            _terraformationRoots.Clear();
            _sceneComponents.Clear();
            _gaugeReadings.Clear();
            _gaugeReadFrame = -1;

            var components = Resources.FindObjectsOfTypeAll<MonoBehaviour>();
            foreach (var component in components)
            {
                if (component == null || !component.gameObject.scene.IsValid())
                    continue;

                if (component.GetType().Name.IndexOf("InventoryDisplayer", StringComparison.OrdinalIgnoreCase) >= 0)
                    AddInventoryRoot(component.transform);

                if (!component.gameObject.activeInHierarchy)
                    continue;

                _sceneComponents.Add(component);
                if (component.GetType().Name.IndexOf("BaseHudHandler", StringComparison.OrdinalIgnoreCase) >= 0)
                    AddHudRoot(component.transform);
            }

            AddTerraformationRootsFromFields();

            var canvases = Resources.FindObjectsOfTypeAll<Canvas>();
            foreach (var canvas in canvases)
            {
                if (canvas == null || !canvas.gameObject.scene.IsValid())
                    continue;

                if (canvas.name.IndexOf("inventory", StringComparison.OrdinalIgnoreCase) >= 0)
                    AddInventoryRoot(canvas.transform);
            }

            if (_hudRoots.Count == 0)
            {
                foreach (var canvas in canvases)
                {
                    if (canvas == null || !canvas.gameObject.scene.IsValid() || !canvas.gameObject.activeInHierarchy)
                        continue;

                    if (canvas.name.IndexOf("hud", StringComparison.OrdinalIgnoreCase) >= 0)
                        AddHudRoot(canvas.transform);
                }
            }

            var sceneGraphics = Resources.FindObjectsOfTypeAll<Graphic>();
            foreach (var graphic in sceneGraphics)
            {
                if (graphic == null || !graphic.gameObject.scene.IsValid())
                    continue;

                string identifier = GetIdentifier(graphic, false);
                if (identifier.IndexOf("terraform", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                AddTerraformationRoot(FindNamedTerraformationRoot(graphic.transform));
            }

            CacheInventoryGraphics();
            var seen = new HashSet<Graphic>();
            foreach (var root in _hudRoots)
            {
                foreach (var graphic in root.GetComponentsInChildren<Graphic>(true))
                {
                    if (graphic == null || !seen.Add(graphic))
                        continue;

                    _graphicStates[graphic] = new GraphicState
                    {
                        OriginalEnabled = graphic.enabled,
                        LastAppliedEnabled = graphic.enabled,
                        Category = GetCategory(graphic)
                    };
                }
            }

            foreach (var entry in _graphicStates)
            {
                if (entry.Value.Category == HudCategory.Oxygen ||
                    entry.Value.Category == HudCategory.Water ||
                    entry.Value.Category == HudCategory.Food)
                {
                    entry.Value.FillImage = FindFillImage(entry.Key, entry.Value.Category);
                }
            }

            if (_hudRoots.Count == 0 && !_warnedNoHud)
            {
                Logger.LogWarning("No BaseHudHandler or HUD canvas was found. HUD visibility has not been changed.");
                _warnedNoHud = true;
            }

        }

        private void AddHudRoot(Transform root)
        {
            if (root != null && !_hudRoots.Contains(root))
                _hudRoots.Add(root);
        }

        private void AddInventoryRoot(Transform root)
        {
            if (root == null)
                return;

            foreach (var inventoryRoot in _inventoryRoots)
            {
                if (inventoryRoot.Root == root)
                    return;
            }

            _inventoryRoots.Add(new InventoryRootState { Root = root });
        }

        private void CacheInventoryGraphics()
        {
            foreach (var inventoryRoot in _inventoryRoots)
            {
                if (inventoryRoot.Root == null)
                    continue;

                foreach (var graphic in inventoryRoot.Root.GetComponentsInChildren<Graphic>(true))
                {
                    if (graphic == null)
                        continue;

                    var state = new InventoryGraphicState { Graphic = graphic };
                    var groups = new List<CanvasGroup>();
                    var canvases = new List<Canvas>();
                    Transform? current = graphic.transform;
                    while (current != null)
                    {
                        groups.AddRange(current.GetComponents<CanvasGroup>());
                        Canvas? canvas = current.GetComponent<Canvas>();
                        if (canvas != null)
                            canvases.Add(canvas);
                        if (current == inventoryRoot.Root)
                            break;
                        current = current.parent;
                    }

                    state.CanvasGroups = groups.ToArray();
                    state.Canvases = canvases.ToArray();
                    inventoryRoot.Graphics.Add(state);
                }
            }
        }

        private void AddTerraformationRootsFromFields()
        {
            foreach (var component in _sceneComponents)
            {
                for (Type? type = component.GetType(); type != null; type = type.BaseType)
                {
                    var fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    foreach (var field in fields)
                    {
                        if (field.Name.IndexOf("terraform", StringComparison.OrdinalIgnoreCase) < 0 ||
                            !typeof(UnityEngine.Object).IsAssignableFrom(field.FieldType))
                            continue;

                        object? referencedObject = field.GetValue(component);
                        Transform? target = referencedObject switch
                        {
                            GameObject gameObject => gameObject.transform,
                            Component componentReference => componentReference.transform,
                            _ => null
                        };

                        if (target == null)
                            continue;

                        AddTerraformationRoot(FindNamedTerraformationRoot(target));
                    }
                }
            }
        }

        private void AddTerraformationRoot(Transform root)
        {
            if (root == null || _terraformationRoots.Contains(root))
                return;

            _terraformationRoots.Add(root);
            AddHudRoot(root);
        }

        private static Transform FindNamedTerraformationRoot(Transform target)
        {
            Transform? current = target;
            while (current != null)
            {
                string name = current.name;
                if (name.IndexOf("terra", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("index", StringComparison.OrdinalIgnoreCase) >= 0)
                    return current;

                if (current.GetComponent<Canvas>() != null)
                    break;
                current = current.parent;
            }

            Transform? parent = target.parent;
            if (parent != null && parent.GetComponent<Canvas>() == null)
            {
                int graphicCount = parent.GetComponentsInChildren<Graphic>(true).Length;
                if (graphicCount > 1 && graphicCount <= 24)
                    return parent;
            }

            return target;
        }

        private bool IsInventoryOpen()
        {
            foreach (var inventoryRoot in _inventoryRoots)
            {
                Transform root = inventoryRoot.Root;
                if (root == null || !root.gameObject.activeInHierarchy)
                    continue;

                foreach (var state in inventoryRoot.Graphics)
                {
                    if (state.Graphic == null || !state.Graphic.isActiveAndEnabled)
                        continue;

                    bool hidden = false;
                    foreach (var canvasGroup in state.CanvasGroups)
                    {
                        if (canvasGroup != null && canvasGroup.isActiveAndEnabled && canvasGroup.alpha <= 0.01f)
                        {
                            hidden = true;
                            break;
                        }
                    }

                    if (hidden)
                        continue;

                    foreach (var canvas in state.Canvases)
                    {
                        if (canvas != null && !canvas.enabled)
                        {
                            hidden = true;
                            break;
                        }
                    }

                    if (!hidden)
                        return true;
                }
            }

            return false;
        }

        private void ApplyVisibility()
        {
            foreach (var entry in _graphicStates)
            {
                var graphic = entry.Key;
                if (graphic == null)
                    continue;

                var state = entry.Value;
                if (graphic.enabled != state.LastAppliedEnabled)
                    state.OriginalEnabled = graphic.enabled;

                bool enabled = state.OriginalEnabled && ShouldShow(graphic, state.Category);
                if (graphic.enabled != enabled)
                    graphic.enabled = enabled;
                state.LastAppliedEnabled = enabled;
            }
        }

        private bool ShouldShow(Graphic graphic, HudCategory category)
        {
            if (_inventoryOpen &&
                _showHudInInventory.Value &&
                category != HudCategory.Crosshair &&
                category != HudCategory.Inventory &&
                category != HudCategory.Menu)
                return true;

            switch (category)
            {
                case HudCategory.Crosshair:
                    return _showCrosshair.Value &&
                           (_crosshairIdleTimeout.Value <= 0f ||
                            Time.unscaledTime - _lastInputTime < _crosshairIdleTimeout.Value);
                case HudCategory.Oxygen:
                    return _showOxygen.Value && IsMeterLow(graphic, category);
                case HudCategory.Water:
                    return _showWater.Value && IsMeterLow(graphic, category);
                case HudCategory.Food:
                    return _showFood.Value && IsMeterLow(graphic, category);
                case HudCategory.Compass:
                    return _showCompass.Value;
                case HudCategory.Toxins:
                    return _showToxins.Value;
                case HudCategory.Health:
                    return _showHealth.Value;
                case HudCategory.Stamina:
                    return _showStamina.Value;
                case HudCategory.Temperature:
                    return _showTemperature.Value;
                case HudCategory.TerraformationIndex:
                    return _showTerraformationIndex.Value;
                case HudCategory.Inventory:
                case HudCategory.Menu:
                    return true;
                default:
                    return _showOtherHud.Value;
            }
        }

        private static bool HasCurrentInput()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.anyKey.isPressed)
                return true;

            var mouse = Mouse.current;
            if (mouse != null &&
                (mouse.delta.ReadValue().sqrMagnitude > 0.01f ||
                 mouse.scroll.ReadValue().sqrMagnitude > 0.01f ||
                 mouse.leftButton.isPressed ||
                 mouse.rightButton.isPressed ||
                 mouse.middleButton.isPressed))
                return true;

            var gamepads = Gamepad.all;
            for (int i = 0; i < gamepads.Count; i++)
            {
                var gamepad = gamepads[i];
                var controls = gamepad.allControls;
                for (int j = 0; j < controls.Count; j++)
                {
                    if (controls[j] is ButtonControl button && button.isPressed)
                        return true;
                }

                if (gamepad.leftStick.ReadValue().sqrMagnitude > 0.04f ||
                    gamepad.rightStick.ReadValue().sqrMagnitude > 0.04f)
                    return true;
            }

            return false;
        }

        private HudCategory GetCategory(Graphic graphic)
        {
            string identifier = GetIdentifier(graphic).ToLowerInvariant();

            if (identifier.Contains("crosshair") || identifier.Contains("cross hair") || identifier.Contains("reticle"))
                return HudCategory.Crosshair;
            if (identifier.Contains("options") || identifier.Contains("settings") ||
                identifier.Contains("modmanager") || identifier.Contains("mod manager") ||
                identifier.Contains("mods") || identifier.Contains("pause menu") ||
                identifier.Contains("pausemenu") || identifier.Contains("main menu") ||
                identifier.Contains("mainmenu"))
                return HudCategory.Menu;
            if (IsInsideInventoryRoot(graphic.transform))
                return HudCategory.Inventory;
            if (IsInsideTerraformationRoot(graphic.transform))
                return HudCategory.TerraformationIndex;
            if (identifier.Contains("inventory"))
                return HudCategory.Inventory;
            if (identifier.Contains("oxygen"))
                return HudCategory.Oxygen;
            if (identifier.Contains("thirst") || identifier.Contains("water"))
                return HudCategory.Water;
            if (identifier.Contains("hunger") || identifier.Contains("food") || identifier.Contains("nutrition"))
                return HudCategory.Food;
            if (identifier.Contains("compass") || identifier.Contains("direction"))
                return HudCategory.Compass;
            if (identifier.Contains("toxin") || identifier.Contains("toxic") || identifier.Contains("poison"))
                return HudCategory.Toxins;
            if (identifier.Contains("health"))
                return HudCategory.Health;
            if (identifier.Contains("stamina"))
                return HudCategory.Stamina;
            if (identifier.Contains("temperature") || identifier.Contains("warmth"))
                return HudCategory.Temperature;
            if (identifier.Contains("terraform") || identifier.Contains("terra index"))
                return HudCategory.TerraformationIndex;
            return HudCategory.Other;
        }

        private bool IsInsideInventoryRoot(Transform target)
        {
            foreach (var inventoryRoot in _inventoryRoots)
            {
                Transform root = inventoryRoot.Root;
                if (root != null && (target == root || target.IsChildOf(root)))
                    return true;
            }

            return false;
        }

        private bool IsInsideTerraformationRoot(Transform target)
        {
            foreach (var root in _terraformationRoots)
            {
                if (root != null && (target == root || target.IsChildOf(root)))
                    return true;
            }

            return false;
        }

        private string GetIdentifier(Graphic graphic, bool stopAtHudRoot = true)
        {
            var parts = new List<string>();
            Transform? current = graphic.transform;
            Transform? root = null;
            foreach (var hudRoot in _hudRoots)
            {
                if (graphic.transform == hudRoot || graphic.transform.IsChildOf(hudRoot))
                {
                    root = hudRoot;
                    break;
                }
            }

            while (current != null)
            {
                parts.Add(current.name);
                foreach (var component in current.GetComponents<MonoBehaviour>())
                {
                    if (component != null && ContainsHudCategoryName(component.GetType().Name))
                        parts.Add(component.GetType().Name);
                }

                if (stopAtHudRoot && current == root)
                    break;
                current = current.parent;
            }

            parts.Add(graphic.GetType().Name);
            string? text = ReadText(graphic);
            if (!string.IsNullOrEmpty(text))
                parts.Add(text);
            return string.Join(" ", parts);
        }

        private static bool ContainsHudCategoryName(string name)
        {
            return name.IndexOf("crosshair", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("reticle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("oxygen", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("thirst", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("water", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("hunger", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("food", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("compass", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("toxin", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("toxic", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("health", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("stamina", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("temperature", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("terraform", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("options", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("settings", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("modmanager", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("modmenu", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("pausemenu", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("mainmenu", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
