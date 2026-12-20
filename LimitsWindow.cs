using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCraft;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AutoCrafterLimits
{
    /// <summary>The limits window, opened by the "Limits" button of the Auto-Crafter screen.</summary>
    internal sealed class LimitsWindow : MonoBehaviour, IDragHandler
    {
        private const string ButtonName = "AutoCrafterLimitsButton";
        private const int MaxAmount = 99999;

        private static readonly Color PanelColor = new Color32(10, 22, 32, 255);
        private static readonly Color LineColor = new Color32(207, 227, 238, 255);
        private static readonly Color FieldColor = new Color32(4, 10, 15, 255);
        private static readonly Color ButtonColor = new Color32(36, 54, 66, 255);
        private static readonly Color AccentColor = new Color32(60, 150, 180, 255);
        private static readonly Color DimColor = new Color32(143, 169, 184, 255);
        private static readonly Color WarningColor = new Color32(255, 177, 92, 255);

        private Canvas _canvas;
        private Sprite _frame;
        private TMP_FontAsset _font;
        private TMP_Text _status;
        private RectTransform _panel;
        private Vector2 _position = new Vector2(60f, -230f);
        private MachineAutoCrafter _crafter;
        private Group _output;
        private Action _refresh;
        private float _nextRefresh;

        private void Awake()
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 32000;
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(2560f, 1440f);
            scaler.matchWidthOrHeight = 1f;
            gameObject.AddComponent<GraphicRaycaster>();
            _frame = CreateFrame();
        }

        public void OnScreenOpened(UiWindowGroupSelector screen, MachineAutoCrafter crafter)
        {
            _crafter = crafter;
            if (crafter == null)
            {
                return;
            }

            if (_font == null)
            {
                _font = screen.GetComponentInChildren<TMP_Text>(true).font;
                _status = AddText(transform, "", 24f, WarningColor, TextAlignmentOptions.TopRight);
                _status.enableAutoSizing = true; // a long list shrinks to fit
                _status.fontSizeMin = 14f;
                _status.fontSizeMax = 24f;
                Place(_status.rectTransform, new Vector2(1f, 0f), new Vector2(-110f, 90f), new Vector2(900f, 260f));
            }

            Transform recipeImage = screen.loadingAutoCrafterImage.transform;
            if (recipeImage.Find(ButtonName) == null)
            {
                Image button = AddButton(recipeImage, "Limits", 18f, Toggle);
                button.name = ButtonName;
                button.sprite = _frame;
                button.type = Image.Type.Sliced;
                button.color = Color.white;
                button.rectTransform.pivot = new Vector2(1f, 0.5f);
                button.rectTransform.anchorMin = button.rectTransform.anchorMax = new Vector2(0f, 0.5f);
                button.rectTransform.anchoredPosition = new Vector2(-24f, 0f);
                button.rectTransform.sizeDelta = new Vector2(120f, 44f);
            }
        }

        public void OnScreenClosed()
        {
            Close();
            _crafter = null;
            if (_status != null)
            {
                _status.text = "";
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            _position += eventData.delta / _canvas.scaleFactor;
            _panel.anchoredPosition = _position;
        }

        private void Update()
        {
            if (_crafter == null || Time.unscaledTime < _nextRefresh)
            {
                return;
            }

            _nextRefresh = Time.unscaledTime + 0.5f;
            _status.text = ModRuntime.GetBlockReason(_crafter);
            if (_panel == null)
            {
                return;
            }

            ModRuntime.TryGetAutoCrafterData(_crafter, out int _, out Group output);
            if (output == _output)
            {
                _refresh();
            }
            else
            {
                Close();
                Open();
            }
        }

        private void Toggle()
        {
            if (_panel == null)
            {
                Open();
            }
            else
            {
                Close();
            }
        }

        private void Close()
        {
            if (_panel != null)
            {
                Destroy(_panel.gameObject);
                _panel = null;
            }
        }

        private void Open()
        {
            if (!ModRuntime.TryGetAutoCrafterData(_crafter, out int id, out _output) || _output == null)
            {
                return;
            }

            AutoCrafterLimitConfig config = ModRuntime.Store.GetOrCreate(id);
            config.ResetIfRecipeChanged(_output.GetId());
            List<Group> ingredients = _output.GetRecipe().GetIngredientsGroupInRecipe().Distinct().ToList();
            config.AdaptToRecipe(ingredients);
            _refresh = null;

            Image panel = AddImage(transform, Color.white);
            panel.sprite = _frame;
            panel.type = Image.Type.Sliced;
            _panel = panel.rectTransform;
            Place(_panel, new Vector2(0f, 1f), _position, new Vector2(800f, 0f));
            VerticalLayoutGroup layout = AddColumn(panel.gameObject, 6f);
            layout.padding = new RectOffset(32, 32, 16, 24);
            panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Transform header = AddRow(_panel, 46f);
            AddLabel(header, "AUTO-CRAFTER LIMITS", 24f);
            SetWidth(AddButton(header, "X", 20f, Close), 40f);

            AddSection("Stop when stock reaches", new List<Group> { _output },
                () => config.EnableOutputLimit, config.SetOutputLimitEnabled,
                () => config.OutputLimitCountsPlanetWide, v => config.OutputLimitCountsPlanetWide = v,
                group => config.TargetOutputAmount, (group, v) => config.TargetOutputAmount = v, false);

            AddSection("Keep ingredients in reserve", ingredients,
                () => config.EnableInputThreshold, config.SetInputThresholdEnabled,
                () => config.InputThresholdCountsPlanetWide, v => config.InputThresholdCountsPlanetWide = v,
                group => config.GetThreshold(group.GetId()), (group, v) => config.SetThreshold(group.GetId(), v), true);

            AddLine();
            Transform range = AddRow(_panel, 46f);
            AddLabel(range, "Range", 21f);
            AddChoice(range, "Global", "Custom", () => config.Range > 0, custom => SetRange(config, custom ? CurrentRange() : 0));
            CanvasGroup customRange = AddGroup(range);
            AddStepper(customRange.transform, 10, ModRuntime.MaxRange, CurrentRange, v => SetRange(config, Mathf.Max(1, v)));
            SetWidth(AddText(customRange.transform, "m", 19f, Color.white, TextAlignmentOptions.Center), 24f);
            _refresh += () => SetEnabled(customRange, config.Range > 0);

            _refresh();
        }

        private void AddSection(string title, List<Group> groups, Func<bool> isOn, Action<bool> setOn,
            Func<bool> isPlanetWide, Action<bool> setPlanetWide, Func<Group, int> getLimit, Action<Group, int> setLimit, bool warnBelowLimit)
        {
            AddLine();
            Transform head = AddRow(_panel, 42f);
            AddSwitch(head, isOn, setOn);
            AddLabel(head, title, 21f);
            CanvasGroup scope = AddGroup(head);
            AddChoice(scope.transform, "In range", "Whole planet", isPlanetWide, setPlanetWide);

            CanvasGroup rows = AddImage(_panel, Color.clear).gameObject.AddComponent<CanvasGroup>();
            AddColumn(rows.gameObject, 4f);
            foreach (Group group in groups)
            {
                Transform row = AddRow(rows.transform, 42f);
                Image icon = AddImage(row, Color.white);
                icon.sprite = group.GetImage();
                icon.preserveAspect = true;
                SetWidth(icon, 44f);
                AddLabel(row, Readable.GetGroupName(group), 19f);
                TMP_Text stock = AddText(row, "", 19f, DimColor, TextAlignmentOptions.Right);
                SetWidth(stock, 150f);
                AddStepper(row, 1, MaxAmount, () => getLimit(group), v => setLimit(group, v));

                _refresh += () =>
                {
                    Dictionary<string, int> counts = isPlanetWide() ? ModRuntime.GetCountsPlanetWide(_crafter) : ModRuntime.GetCurrentCounts(_crafter);
                    int count = ModRuntime.GetCount(counts, group.GetId());
                    stock.text = count + " in stock";
                    stock.color = warnBelowLimit && count < getLimit(group) ? WarningColor : DimColor;
                };
            }

            _refresh += () =>
            {
                SetEnabled(scope, isOn());
                SetEnabled(rows, isOn());
            };
        }

        private int CurrentRange()
        {
            return Mathf.RoundToInt(_crafter.GetRange());
        }

        private void SetRange(AutoCrafterLimitConfig config, int meters)
        {
            config.Range = meters;
            ModRuntime.CachedScans.Remove(config.OwnerId);
        }

        private void AddSwitch(Transform parent, Func<bool> isOn, Action<bool> set)
        {
            Image track = AddButton(parent, "", 1f, () => Change(() => set(!isOn())));
            SetWidth(track, 50f);
            Image knob = AddImage(track.transform, Color.white);
            knob.raycastTarget = false;
            _refresh += () =>
            {
                track.color = isOn() ? AccentColor : ButtonColor;
                Place(knob.rectTransform, new Vector2(isOn() ? 1f : 0f, 0.5f), new Vector2(isOn() ? -4f : 4f, 0f), new Vector2(20f, 20f));
            };
        }

        private void AddChoice(Transform parent, string first, string second, Func<bool> isSecond, Action<bool> set)
        {
            Image a = AddButton(parent, first, 16f, () => Change(() => set(false)));
            Image b = AddButton(parent, second, 16f, () => Change(() => set(true)));
            SetWidth(a, a.GetComponentInChildren<TMP_Text>().preferredWidth + 24f);
            SetWidth(b, b.GetComponentInChildren<TMP_Text>().preferredWidth + 24f);
            _refresh += () =>
            {
                a.color = isSecond() ? ButtonColor : AccentColor;
                b.color = isSecond() ? AccentColor : ButtonColor;
            };
        }

        private void AddStepper(Transform parent, int step, int max, Func<int> get, Action<int> set)
        {
            AddHoldButton(parent, "-", () => set(Mathf.Max(0, get() - step)));

            Image box = AddImage(parent, FieldColor);
            SetWidth(box, 84f);
            TMP_Text text = AddText(box.transform, "", 20f, Color.white, TextAlignmentOptions.Center);
            Stretch(text.rectTransform);
            box.gameObject.SetActive(false); // the input field reads its text component when it is enabled
            TMP_InputField field = box.gameObject.AddComponent<TMP_InputField>();
            field.textViewport = box.rectTransform;
            field.textComponent = text;
            field.contentType = TMP_InputField.ContentType.IntegerNumber;
            field.characterLimit = max.ToString().Length;
            box.gameObject.SetActive(true);
            field.onValueChanged.AddListener(value =>
            {
                int.TryParse(value, out int number);
                set(Mathf.Clamp(number, 0, max));
            });
            _refresh += () =>
            {
                if (!field.isFocused)
                {
                    field.SetTextWithoutNotify(get().ToString());
                }
            };

            AddHoldButton(parent, "+", () => set(Mathf.Min(max, get() + step)));
        }

        private void AddHoldButton(Transform parent, string label, Action step)
        {
            Image image = AddImage(parent, ButtonColor);
            SetWidth(image, 38f);
            Stretch(AddText(image.transform, label, 24f, Color.white, TextAlignmentOptions.Center).rectTransform);
            image.gameObject.AddComponent<HoldButton>().Step = () => Change(step);
        }

        private void Change(Action change)
        {
            change();
            _refresh();
            _status.text = ModRuntime.GetBlockReason(_crafter);
        }

        private Image AddButton(Transform parent, string label, float size, Action onClick)
        {
            Image image = AddImage(parent, ButtonColor);
            Stretch(AddText(image.transform, label, size, Color.white, TextAlignmentOptions.Center).rectTransform);
            image.gameObject.AddComponent<Button>().onClick.AddListener(() => onClick());
            return image;
        }

        private TMP_Text AddText(Transform parent, string value, float size, Color color, TextAlignmentOptions alignment)
        {
            TextMeshProUGUI text = new GameObject("Text").AddComponent<TextMeshProUGUI>();
            text.transform.SetParent(parent, false);
            text.font = _font;
            text.text = value;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            return text;
        }

        private void AddLabel(Transform parent, string value, float size)
        {
            TMP_Text text = AddText(parent, value, size, Color.white, TextAlignmentOptions.Left);
            text.overflowMode = TextOverflowModes.Ellipsis;
            LayoutElement layout = text.gameObject.AddComponent<LayoutElement>();
            layout.preferredWidth = 0f;
            layout.flexibleWidth = 1f;
        }

        private void AddLine()
        {
            Image line = AddImage(_panel, new Color(LineColor.r, LineColor.g, LineColor.b, 0.2f));
            line.gameObject.AddComponent<LayoutElement>().preferredHeight = 1f;
        }

        private static Image AddImage(Transform parent, Color color)
        {
            Image image = new GameObject("Image").AddComponent<Image>();
            image.transform.SetParent(parent, false);
            image.color = color;
            return image;
        }

        private static Transform AddRow(Transform parent, float height)
        {
            CanvasGroup group = AddGroup(parent);
            group.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            group.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset(0, 0, 5, 5);
            return group.transform;
        }

        private static CanvasGroup AddGroup(Transform parent)
        {
            GameObject row = new GameObject("Row", typeof(RectTransform));
            row.transform.SetParent(parent, false);
            HorizontalLayoutGroup layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 8f;
            layout.childForceExpandWidth = false;
            layout.childAlignment = TextAnchor.MiddleLeft;
            return row.AddComponent<CanvasGroup>();
        }

        private static VerticalLayoutGroup AddColumn(GameObject target, float spacing)
        {
            VerticalLayoutGroup layout = target.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childForceExpandHeight = false;
            return layout;
        }

        private static void SetWidth(Component target, float width)
        {
            LayoutElement layout = target.gameObject.AddComponent<LayoutElement>();
            layout.minWidth = width;
            layout.preferredWidth = width;
        }

        private static void SetEnabled(CanvasGroup group, bool enabled)
        {
            group.alpha = enabled ? 1f : 0.35f;
            group.blocksRaycasts = enabled;
        }

        private static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        /// <summary>A bordered box with two cut corners, like the game's own frames.</summary>
        private static Sprite CreateFrame()
        {
            const int size = 48, cut = 14, border = 2;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int right = size - 1 - x, top = size - 1 - y;
                    int inside = Mathf.Min(x, y, right, top, x + top - cut, right + y - cut);
                    texture.SetPixel(x, y, inside < 0 ? Color.clear : inside < border ? LineColor : PanelColor);
                }
            }

            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, Vector4.one * (cut + border));
        }
    }

    /// <summary>Steps once when pressed, then repeatedly while held.</summary>
    internal sealed class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public Action Step;
        private float _next = float.MaxValue;

        public void OnPointerDown(PointerEventData eventData)
        {
            Step();
            _next = Time.unscaledTime + 0.4f;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _next = float.MaxValue;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _next = float.MaxValue;
        }

        private void Update()
        {
            if (Time.unscaledTime >= _next)
            {
                Step();
                _next = Time.unscaledTime + 0.05f;
            }
        }
    }
}
