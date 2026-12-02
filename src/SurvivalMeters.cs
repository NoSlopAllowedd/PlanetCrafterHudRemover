using System;
using System.Globalization;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace HudRemover
{
    public sealed partial class Plugin
    {
        private string? ReadText(Graphic graphic)
        {
            var property = graphic.GetType().GetProperty("text", BindingFlags.Instance | BindingFlags.Public);
            if (property == null || property.PropertyType != typeof(string) || !property.CanRead)
                return null;

            try
            {
                return property.GetValue(graphic, null) as string;
            }
            catch (TargetInvocationException exception)
            {
                string typeName = graphic.GetType().FullName ?? graphic.GetType().Name;
                if (_textReadWarnings.Add(typeName))
                    Logger.LogWarning($"Could not read UI text from {typeName}: {exception.InnerException?.Message ?? exception.Message}");
                return null;
            }
        }

        private bool IsMeterLow(Graphic graphic, HudCategory category)
        {
            if (TryGetFillRatio(graphic, out float fillRatio) ||
                TryGetTextRatio(graphic, out fillRatio) ||
                TryGetGaugeRatio(category, out fillRatio))
                return fillRatio <= _lowThreshold.Value;

            string name = category.ToString();
            if (_missingGaugeWarnings.Add(name))
                Logger.LogWarning($"Could not read the {name} meter level. Leaving that meter visible; share its HUD hierarchy or component name to add exact support.");
            return true;
        }

        private bool TryGetTextRatio(Graphic graphic, out float ratio)
        {
            ratio = 0f;
            string? text = ReadText(graphic);
            if (string.IsNullOrEmpty(text))
                return false;

            int percentIndex = text.IndexOf('%');
            if (percentIndex < 1)
                return false;

            int valueStart = percentIndex - 1;
            while (valueStart >= 0 &&
                   (char.IsDigit(text[valueStart]) || text[valueStart] == '.' || text[valueStart] == ','))
            {
                valueStart--;
            }

            string valueText = text.Substring(valueStart + 1, percentIndex - valueStart - 1).Replace(',', '.');
            if (!float.TryParse(valueText, NumberStyles.Float, CultureInfo.InvariantCulture, out float percentage))
                return false;

            ratio = Mathf.Clamp01(percentage / 100f);
            return true;
        }

        private Image? FindFillImage(Graphic graphic, HudCategory category)
        {
            if (graphic is Image currentImage && currentImage.type == Image.Type.Filled)
                return currentImage;

            Transform? root = null;
            foreach (var hudRoot in _hudRoots)
            {
                if (graphic.transform == hudRoot || graphic.transform.IsChildOf(hudRoot))
                {
                    root = hudRoot;
                    break;
                }
            }

            Transform? current = graphic.transform;
            while (current != null)
            {
                Image? bestImage = null;
                float bestArea = -1f;
                foreach (var image in current.GetComponentsInChildren<Image>(true))
                {
                    if (image == null || image.type != Image.Type.Filled ||
                        !_graphicStates.TryGetValue(image, out var imageState) ||
                        imageState.Category != category)
                        continue;

                    RectTransform? rect = image.rectTransform;
                    float area = rect == null ? 0f : rect.rect.width * rect.rect.height;
                    if (area > bestArea)
                    {
                        bestImage = image;
                        bestArea = area;
                    }
                }

                if (bestImage != null)
                    return bestImage;

                if (current == root)
                    break;
                current = current.parent;
            }

            return null;
        }

        private bool TryGetFillRatio(Graphic graphic, out float ratio)
        {
            if (_graphicStates.TryGetValue(graphic, out var state) && state.FillImage != null)
            {
                ratio = Mathf.Clamp01(state.FillImage.fillAmount);
                return true;
            }

            ratio = 0f;
            return false;
        }

        private bool TryGetGaugeRatio(HudCategory category, out float ratio)
        {
            if (_gaugeReadFrame != Time.frameCount)
            {
                _gaugeReadings.Clear();
                _gaugeReadFrame = Time.frameCount;
            }

            if (_gaugeReadings.TryGetValue(category, out var cachedResult))
            {
                ratio = cachedResult.Ratio;
                return cachedResult.Found;
            }

            var result = new GaugeReadResult();
            string gaugeToken;
            switch (category)
            {
                case HudCategory.Oxygen:
                    gaugeToken = "oxygen";
                    break;
                case HudCategory.Water:
                    gaugeToken = "thirst";
                    break;
                default:
                    _gaugeReadings[category] = result;
                    ratio = 0f;
                    return false;
            }

            foreach (var component in _sceneComponents)
            {
                if (component == null || component.GetType().Name.IndexOf(gaugeToken, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                if (TryReadGaugeValue(component, out float value, out float maximum))
                {
                    result.Found = true;
                    result.Ratio = Mathf.Clamp01(maximum > 0f ? value / maximum : value > 1f ? value / 100f : value);
                    _gaugeReadings[category] = result;
                    ratio = result.Ratio;
                    return true;
                }
            }

            _gaugeReadings[category] = result;
            ratio = 0f;
            return false;
        }

        private static bool TryReadGaugeValue(MonoBehaviour component, out float value, out float maximum)
        {
            value = 0f;
            maximum = 0f;
            bool foundValue = false;

            for (Type? type = component.GetType(); type != null; type = type.BaseType)
            {
                var fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                foreach (var field in fields)
                {
                    if (!IsNumeric(field.FieldType))
                        continue;

                    object? rawValue = field.GetValue(component);
                    if (rawValue == null)
                        continue;

                    float numericValue = Convert.ToSingle(rawValue);
                    string name = field.Name.ToLowerInvariant();
                    if (name.Contains("max"))
                    {
                        if (numericValue > maximum)
                            maximum = numericValue;
                    }
                    else if (name == "_gaugevalue" || name == "gaugevalue")
                    {
                        value = numericValue;
                        foundValue = true;
                    }
                    else if (!foundValue && (name == "_value" || name == "value"))
                    {
                        value = numericValue;
                        foundValue = true;
                    }
                }
            }

            return foundValue;
        }

        private static bool IsNumeric(Type type)
        {
            return type == typeof(byte) || type == typeof(sbyte) ||
                   type == typeof(short) || type == typeof(ushort) ||
                   type == typeof(int) || type == typeof(uint) ||
                   type == typeof(long) || type == typeof(ulong) ||
                   type == typeof(float) || type == typeof(double);
        }
    }
}
