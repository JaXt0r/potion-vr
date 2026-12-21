using System;
using System.Collections.Generic;
using System.Globalization;
using Il2Cpp;
using Il2CppCodeBase.Components.UI;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace PotionVR.UI
{
    /// <summary>
    /// The VR settings in the game's menus. A "VR" entry next to the Settings entry of the main menu and the pause menu
    /// (a copy of that entry: the game's highlight band, text style and sounds) opens the VR window: the game's own
    /// Stats window (frame, title bar, close button, open/close animation, Esc to close) with its rows replaced by the
    /// settings worth changing while playing. Each change applies at once and is saved to MelonPreferences.cfg, like
    /// an edit of the file. The laser pointer clicks it like any game menu.
    ///
    /// The approach (copied entry, re-dressed Stats window, rows and buttons cloned from the game's) follows the co-op
    /// mod's menu entry and window (A Place for Every Potion Coop Mod, csermet, MIT licence).
    /// </summary>
    internal static class VRSettingsPanel
    {
        public const string EntryName = "PotionVRButton";

        enum Kind { Number, Toggle, Choice }

        sealed class Item
        {
            public string Label, Id;
            public Kind Kind;
            public double Step, Min, Max;
            public string[] Choices;
            public string On = "On", Off = "Off";
            public Func<double, string> Format;
            public TMP_Text Value;
            public GameObject Less, More;
        }

        static readonly List<Item> Items = new()
        {
            Num("Belt height below the eyes", "BeltBelowHead", 0.02, 0.10, 0.90, Metres),
            Num("Belt distance in front", "BeltForward", 0.02, 0.15, 0.80, Metres),
            Num("Bottle size", "BottleScale", 0.1, 0.3, 2.0, v => $"{v:0.0}x"),
            new() { Label = "Turning", Id = "SnapTurn", Kind = Kind.Toggle, On = "Snap", Off = "Smooth" },
            Num("Snap turn angle", "SnapTurnDegrees", 15, 15, 90, v => $"{v:0}°"),
            Num("Smooth turn speed", "SmoothTurnDegreesPerSecond", 30, 30, 360, v => $"{v:0}°/s"),
            new() { Label = "Vignette when moving", Id = "Vignette", Kind = Kind.Choice, Choices = new[] { "off", "small", "medium", "high" } },
            Num("HUD width", "HudWidth", 5, 20, 120, v => $"{v:0}°"),
            Num("HUD height", "HudHeight", 5, 20, 120, v => $"{v:0}°"),
            Num("HUD vertical position", "HudOffset", 1, -20, 20, v => $"{v:+0;-0;0}°"),
            Num("HUD size", "HudScale", 0.1, 0.5, 2.0, v => $"{v:0.0}x"),
            Num("HUD distance", "HudDistance", 0.25, 0.5, 5.0, Metres),
            new() { Label = "Duck button (B)", Id = "DuckToggle", Kind = Kind.Toggle, On = "Toggle", Off = "Hold" },
            Num("Duck depth", "DuckHeight", 0.1, 0.1, 1.5, Metres),
            new() { Label = "Laser dot", Id = "LaserDot", Kind = Kind.Choice, Choices = new[] { "off", "subtle", "normal", "bold" } },
            new() { Label = "Outline what a hand grabs", Id = "HandHighlight", Kind = Kind.Toggle },
            Num("Vibration", "HapticStrength", 0.25, 0, 2, v => $"{v * 100:0}%"),
            new() { Label = "Left-handed", Id = "LeftHanded", Kind = Kind.Toggle },
            new() { Label = "Monitor shows", Id = "DesktopView", Kind = Kind.Choice, Choices = new[] { "mirror", "spectator", "off" } },
        };

        static Item Num(string label, string id, double step, double min, double max, Func<double, string> format) =>
            new() { Label = label, Id = id, Kind = Kind.Number, Step = step, Min = min, Max = max, Format = format };

        static string Metres(double v) => $"{v:0.00} m";

        static readonly Color ValueColor = Hex(0xF0E2BD);
        static readonly Color Muted = Hex(0x9A8567);

        const float RowHeight = 48f;

        static UIWindowFacade _window;
        static Transform _list;
        static RectTransform _panel;
        static GameObject _rowTemplate;
        static readonly List<GameObject> Built = new();
        static TMP_FontAsset _serif;
        static float _nextScan;
        static bool _reportedFailure;

        public static bool IsOpen => _window != null;

        /// <summary>Per frame while VR runs: posted clicks, the menu entries, the window's life.</summary>
        public static void Tick()
        {
            UiClone.Drain();
            AddEntries();
            if (_window == null && Built.Count > 0)
                Forget(); // closed by the game (X, Esc, game state change)
        }

        public static void Toggle()
        {
            if (IsOpen)
                Close();
            else
                Show();
        }

        // ---------- the menu entry ----------

        static void AddEntries()
        {
            if (GameState.Current is not (eGameState.Lobby or eGameState.Paused) || Time.realtimeSinceStartup < _nextScan)
                return;
            _nextScan = Time.realtimeSinceStartup + 0.2f;
            var canvas = GameObject.Find(UiClone.CanvasPath);
            if (canvas == null)
                return;
            foreach (var opener in canvas.GetComponentsInChildren<AdvancedButtonWindowOpener>(false))
            {
                if (opener._windowID != eUIWindow.Settings)
                    continue;
                UiClone.Remember(opener);
                var parent = opener.transform.parent;
                // Only lists laid out by the game; a free-placed button would cover another one.
                if (parent == null || parent.Find(EntryName) != null || parent.GetComponent<LayoutGroup>() == null)
                    continue;
                AddEntry(opener.gameObject);
            }
            if (GameState.Current == eGameState.Lobby)
                UiClone.EnsureButtonTemplate();
        }

        static void AddEntry(GameObject settingsEntry)
        {
            try
            {
                var entry = UiClone.CloneInactive(settingsEntry, settingsEntry.transform.parent);
                entry.name = EntryName;
                entry.transform.SetSiblingIndex(settingsEntry.transform.GetSiblingIndex() + 1);
                foreach (var text in entry.GetComponentsInChildren<TMP_Text>(true))
                    text.text = "VR";
                UiClone.OnClick(entry, Toggle);
                entry.SetActive(true);
                MakeRoom(settingsEntry);
                Log.Msg($"VR settings: entry added to {Describe(settingsEntry.transform)}");
            }
            catch (Exception e)
            {
                if (_reportedFailure)
                    return;
                _reportedFailure = true;
                Log.Error($"VR settings: could not add the menu entry: {e}");
            }
        }

        /// <summary>
        /// In a framed window (the pause menu) the list sits in a panel of fixed height: grow the list and the panel by
        /// one entry, or the last entry ends up below the frame. The main menu has no panel.
        /// </summary>
        static void MakeRoom(GameObject settingsEntry)
        {
            var list = settingsEntry.transform.parent;
            Transform panel = null;
            for (var t = list; t != null && t.GetComponent<Canvas>() == null; t = t.parent)
                if (t.name == "Panel")
                {
                    panel = t;
                    break;
                }
            if (panel == null)
                return;
            var layout = list.GetComponent<HorizontalOrVerticalLayoutGroup>();
            var height = settingsEntry.GetComponent<RectTransform>().rect.height + (layout != null ? layout.spacing : 0f);
            if (height <= 1f)
                return;
            for (var t = list; t != null; t = t.parent)
            {
                var rect = t.TryCast<RectTransform>();
                // Only boxes of fixed height: stretched ones follow their parent, fitted ones size themselves.
                if (rect != null && Mathf.Approximately(rect.anchorMin.y, rect.anchorMax.y) && t.GetComponent<ContentSizeFitter>() == null)
                    rect.sizeDelta += new Vector2(0f, height);
                if (t == panel)
                    break;
            }
        }

        static string Describe(Transform t)
        {
            var path = t.name;
            for (var p = t.parent; p != null && p.name != "WindowsContainerCanvas"; p = p.parent)
                path = p.name + "/" + path;
            return path;
        }

        // ---------- the window: the game's Stats window, re-dressed ----------

        static void Show()
        {
            if (IsOpen)
                return;
            var ui = UiClone.UiService;
            if (ui == null || UiClone.ButtonTemplate == null)
            {
                Log.Warn("VR settings: the game's menu is not ready yet");
                return;
            }
            try
            {
                _window = ui.OpenWindowSync(eUIWindow.Stats, false, false);
                if (_window == null)
                    throw new InvalidOperationException("the Stats window did not open");
                Dress();
                Build();
                Refresh();
                Log.Msg("VR settings: opened");
            }
            catch (Exception e)
            {
                Log.Error($"VR settings: the window could not be built: {e}");
                if (_window != null)
                    _window.Close(true, true, null);
                _window = null;
            }
        }

        static void Close()
        {
            if (_window == null)
                return;
            var window = _window;
            Forget();
            window.Close(false, true, null);
            Log.Msg("VR settings: closed");
        }

        /// <summary>The window is gone or going: drop our references.</summary>
        static void Forget()
        {
            foreach (var go in Built)
                UiClone.Forget(go);
            Built.Clear();
            foreach (var item in Items)
            {
                item.Value = null;
                item.Less = item.More = null;
            }
            _window = null;
        }

        /// <summary>The scene changed.</summary>
        public static void ForgetScene()
        {
            Forget();
            _nextScan = 0f;
        }

        static void Dress()
        {
            var panel = _window.transform.Find("Content/Panel");
            _panel = panel.GetComponent<RectTransform>();
            var titleBar = panel.Find("TitleBar");
            var title = titleBar.Find("TitleText").GetComponent<TMP_Text>();
            UiClone.Strip(title.gameObject, "LocalizedTextUpdater");
            title.text = "VR";

            _list = panel.Find("Body/List/Viewport/Content");
            UiClone.Strip(_list.gameObject, "AllTimeTotalRowRevealer", "AllTimeTotalUpdater", "LocalizedTextUpdater", "FontRoleApplier");

            // The first stats row is the pattern for ours; the others go.
            _rowTemplate = _list.GetChild(0).gameObject;
            _rowTemplate.SetActive(false);
            _rowTemplate.name = "VRRowTemplate";
            for (var i = _list.childCount - 1; i >= 1; i--)
            {
                var child = _list.GetChild(i).gameObject;
                child.SetActive(false);
                Object.Destroy(child);
            }
            _serif = _rowTemplate.transform.Find("Label").GetComponent<TMP_Text>().font;
        }

        static void Build()
        {
            var height = 52f;
            Note("Changes apply at once and are saved (UserData/MelonPreferences.cfg).");
            foreach (var item in Items)
            {
                var row = Row(item.Label, RowHeight);
                height += RowHeight;
                var it = item;
                item.More = Button(row, ">", () => Step(it, +1), 64f, 4f);
                item.Less = Button(row, "<", () => Step(it, -1), 64f, 288f);
                var value = row.Value;
                value.gameObject.SetActive(true);
                value.richText = false;
                value.font = _serif;
                value.fontSize = 24f;
                value.color = ValueColor;
                value.alignment = TextAlignmentOptions.Center;
                var rect = value.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(1f, 0.5f);
                rect.pivot = new Vector2(1f, 0.5f);
                rect.sizeDelta = new Vector2(210f, 40f);
                rect.anchoredPosition = new Vector2(-74f, 1f);
                item.Value = value;
            }
            // The stats window is 720 high; fit it to our rows (title bar and margins take 150).
            if (_panel != null)
                _panel.sizeDelta = new Vector2(_panel.sizeDelta.x, Mathf.Clamp(height + 170f, 420f, 1040f));
        }

        /// <summary>One click on a row's arrow: a step up or down, or the next choice.</summary>
        static void Step(Item item, int dir)
        {
            var v = Settings.Value(item.Id);
            switch (item.Kind)
            {
                case Kind.Toggle:
                    Settings.Set(item.Id, !(v is bool b && b));
                    break;
                case Kind.Choice:
                {
                    var current = (v as string ?? "").Trim().ToLowerInvariant();
                    var i = Array.IndexOf(item.Choices, current);
                    i = ((i < 0 ? 0 : i) + dir + item.Choices.Length) % item.Choices.Length;
                    Settings.Set(item.Id, item.Choices[i]);
                    break;
                }
                default:
                {
                    var d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
                    var next = Math.Round((d + dir * item.Step) / item.Step) * item.Step;
                    next = Math.Round(Math.Clamp(next, item.Min, item.Max), 3);
                    Settings.Set(item.Id, next);
                    break;
                }
            }
            Refresh();
        }

        static void Refresh()
        {
            foreach (var item in Items)
            {
                if (item.Value == null)
                    continue;
                var v = Settings.Value(item.Id);
                item.Value.text = item.Kind switch
                {
                    Kind.Toggle => v is bool b && b ? item.On : item.Off,
                    Kind.Choice => (v as string ?? "").Trim().ToLowerInvariant(),
                    _ => item.Format(Convert.ToDouble(v, CultureInfo.InvariantCulture)),
                };
            }
        }

        // ---------- rows made from the stats row, buttons from the game's framed button ----------

        sealed class RowParts
        {
            public GameObject Root;
            public TMP_Text Label;
            public TMP_Text Value;
        }

        static RowParts Row(string label, float height, bool divider = true)
        {
            var go = Object.Instantiate(_rowTemplate, _list, false);
            go.name = "VRRow";
            var element = go.GetComponent<LayoutElement>();
            if (element != null)
            {
                element.minHeight = height;
                element.preferredHeight = height;
            }
            go.transform.Find("Icon")?.gameObject.SetActive(false);
            go.transform.Find("Divider")?.gameObject.SetActive(divider);
            var parts = new RowParts
            {
                Root = go,
                Label = go.transform.Find("Label").GetComponent<TMP_Text>(),
                Value = go.transform.Find("Value").GetComponent<TMP_Text>(),
            };
            parts.Label.rectTransform.anchoredPosition = new Vector2(6f, 1f);
            parts.Label.richText = false;
            parts.Label.text = label;
            parts.Value.gameObject.SetActive(false);
            go.SetActive(true);
            Built.Add(go);
            return parts;
        }

        /// <summary>A muted italic line, like the game's window subtitles.</summary>
        static void Note(string text)
        {
            var row = Row(text, 52f, divider: false);
            var label = row.Label;
            label.fontStyle = FontStyles.Italic;
            label.fontSize = 22f;
            label.color = Muted;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            Stretch(label.rectTransform, 6f, 6f);
        }

        static GameObject Button(RowParts row, string text, Action click, float width, float right)
        {
            var button = UiClone.CloneInactive(UiClone.ButtonTemplate, row.Root.transform);
            button.name = "VRButton " + text;
            var rect = button.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.sizeDelta = new Vector2(width, 46f);
            rect.anchoredPosition = new Vector2(-right, 0f);
            button.transform.Find("Icon")?.gameObject.SetActive(false);
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                Stretch(label.rectTransform, 4f, 4f);
                label.enableAutoSizing = false;
                label.fontSize = 26f;
                label.characterSpacing = 0f;
                label.alignment = TextAlignmentOptions.Center;
                label.text = text;
            }
            UiClone.OnClick(button, click);
            button.SetActive(true);
            Built.Add(button);
            return button;
        }

        static void Stretch(RectTransform rect, float left, float right, float bottom = 0f, float top = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        static Color Hex(int rgb) => new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);

        // ---------- tests ----------

        /// <summary>Tests: the centre of the VR menu entry ("entry") or of a row's arrow, in the world (to point the laser at).</summary>
        public static bool TryGetButton(string id, int dir, out Vector3 world)
        {
            world = default;
            Transform t = null;
            if (id == "entry")
            {
                var canvas = GameObject.Find(UiClone.CanvasPath);
                if (canvas != null)
                    foreach (var tr in canvas.GetComponentsInChildren<Transform>(false))
                        if (tr.name == EntryName)
                        {
                            t = tr;
                            break;
                        }
            }
            else if (id == "close")
            {
                // The window's close (X) button in its title bar.
                t = _window != null ? _window.transform.Find("Content/Panel/TitleBar/CloseButton") : null;
            }
            else
                foreach (var item in Items)
                    if (string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase))
                    {
                        var go = dir < 0 ? item.Less : item.More;
                        t = go != null ? go.transform : null;
                    }
            if (t == null || !t.gameObject.activeInHierarchy)
                return false;
            var rt = t.GetComponent<RectTransform>();
            world = rt.TransformPoint(rt.rect.center);
            return true;
        }

        public static string Describe()
        {
            var sb = new System.Text.StringBuilder($"window {(IsOpen ? "open" : "closed")}, entry {(TryGetButton("entry", 0, out var e) ? $"at {e}" : "not shown")}");
            foreach (var item in Items)
                if (item.Value != null)
                    sb.Append($"; {item.Id}={item.Value.text}");
            if (_window != null)
                foreach (var c in _window.GetComponentsInChildren<Canvas>(true))
                    sb.Append($"\n  canvas {Describe(c.transform)} layer={c.sortingLayerName}({c.sortingLayerID}) order={c.sortingOrder} override={c.overrideSorting} root={c.isRootCanvas}");
            return sb.ToString();
        }
    }
}
