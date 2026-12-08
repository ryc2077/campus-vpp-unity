// UnityEngine.UI / Events 桩：仅供本地编译检查。
using System;
using UnityEngine;

namespace UnityEngine.Events
{
    public delegate void UnityAction();
    public delegate void UnityAction<T>(T arg);
    public class UnityEvent
    {
        public void AddListener(UnityAction call) { }
        public void RemoveListener(UnityAction call) { }
        public void Invoke() { }
    }
    public class UnityEvent<T>
    {
        public void AddListener(UnityAction<T> call) { }
        public void RemoveListener(UnityAction<T> call) { }
        public void Invoke(T arg) { }
    }
}

namespace UnityEngine.UI
{
    public enum RenderMode { ScreenSpaceOverlay, ScreenSpaceCamera, WorldSpace }

    public class Graphic : Behaviour
    {
        public Color color = Color.white;
        public bool raycastTarget = true;
    }

    public class Canvas : Behaviour
    {
        public RenderMode renderMode;
        public Camera worldCamera;
        public int sortingOrder;
        public bool overrideSorting;
    }

    public class CanvasScaler : Behaviour
    {
        public enum ScaleMode { ConstantPixelSize, ScaleWithScreenSize, ConstantPhysicalSize }
        public enum ScreenMatchMode { MatchWidthOrHeight, Expand, Shrink }
        public ScaleMode uiScaleMode;
        public Vector2 referenceResolution = new Vector2(1280, 720);
        public ScreenMatchMode screenMatchMode;
        public float matchWidthOrHeight;
        public float scaleFactor = 1f;
    }

    public class GraphicRaycaster : Behaviour { }

    public class Text : Graphic
    {
        public string text;
        public Font font;
        public int fontSize = 14;
        public FontStyle fontStyle;
        public TextAnchor alignment;
        public bool supportRichText;
        public bool resizeTextForBestFit;
        public int resizeTextMinSize;
        public int resizeTextMaxSize;
        public HorizontalWrapMode horizontalOverflow;
        public VerticalWrapMode verticalOverflow;
        public float lineSpacing = 1f;
    }

    public enum HorizontalWrapMode { Wrap, Overflow }
    public enum VerticalWrapMode { Truncate, Overflow }

    public class Image : Graphic
    {
        public enum Type { Simple, Sliced, Tiled, Filled }
        public enum FillMethod { Horizontal, Vertical, Radial90, Radial180, Radial360 }
        public Sprite sprite;
        public Type type;
        public FillMethod fillMethod;
        public float fillAmount = 1f;
        public bool preserveAspect;
    }

    public class RawImage : Graphic
    {
        public Texture texture;
        public Rect uvRect = new Rect(0, 0, 1, 1);
    }

    public class Selectable : Graphic
    {
        public enum Transition { None, ColorTint, SpriteSwap, Animation }
        public bool interactable = true;
        public Transition transition;
        public Graphic targetGraphic;
    }

    public class Button : Selectable
    {
        public class ButtonClickedEvent : UnityEngine.Events.UnityEvent { }
        public ButtonClickedEvent onClick = new ButtonClickedEvent();
        public Image image;
    }

    public class Slider : Selectable
    {
        public class SliderEvent : UnityEngine.Events.UnityEvent<float> { }
        public float value;
        public float minValue;
        public float maxValue = 1f;
        public bool wholeNumbers;
        public SliderEvent onValueChanged = new SliderEvent();
        public RectTransform fillRect;
        public RectTransform handleRect;
        public void SetValueWithoutNotify(float v) { value = v; }
    }

    public class Toggle : Selectable
    {
        public class ToggleEvent : UnityEngine.Events.UnityEvent<bool> { }
        public bool isOn;
        public ToggleEvent onValueChanged = new ToggleEvent();
        public Graphic graphic;
    }

    public class Dropdown : Selectable
    {
        public class OptionData
        {
            public string text;
            public Sprite image;
            public OptionData() { }
            public OptionData(string t) { text = t; }
            public OptionData(Sprite img) { image = img; }
            public OptionData(string t, Sprite img) { text = t; image = img; }
        }
        public class DropdownEvent : UnityEngine.Events.UnityEvent<int> { }
        public int value;
        public DropdownEvent onValueChanged = new DropdownEvent();
        public System.Collections.Generic.List<OptionData> options = new System.Collections.Generic.List<OptionData>();
        public Text captionText;
        public RectTransform template;
        public Text itemText;
        public void ClearOptions() { }
        public void AddOptions(System.Collections.Generic.List<string> o) { }
        public void AddOptions(System.Collections.Generic.List<OptionData> o) { }
        public void RefreshShownValue() { }
        public void SetValueWithoutNotify(int v) { value = v; }
    }

    public class ScrollRect : Behaviour
    {
        public RectTransform content;
        public RectTransform viewport;
        public bool horizontal = true;
        public bool vertical = true;
        public float scrollSensitivity = 1f;
        public float verticalNormalizedPosition = 1f;
        public float horizontalNormalizedPosition;
    }

    public class Mask : Behaviour
    {
        public bool showMaskGraphic = true;
    }

    public class RectOffset
    {
        public int left, right, top, bottom;
        public RectOffset() { }
        public RectOffset(int l, int r, int t, int b) { left = l; right = r; top = t; bottom = b; }
    }

    public class LayoutGroup : Behaviour
    {
        public RectOffset padding = new RectOffset();
        public float spacing;
        public TextAnchor childAlignment;
        public bool childForceExpandWidth = true;
        public bool childForceExpandHeight = true;
        public bool childControlWidth = true;
        public bool childControlHeight = true;
    }

    public class VerticalLayoutGroup : LayoutGroup { }
    public class HorizontalLayoutGroup : LayoutGroup { }
    public class GridLayoutGroup : LayoutGroup
    {
        public Vector2 cellSize = new Vector2(100, 100);
        public Vector2 spacing2;
        public enum Constraint { Flexible, FixedColumnCount, FixedRowCount }
        public Constraint constraint;
        public int constraintCount;
    }

    public class ContentSizeFitter : Behaviour
    {
        public enum FitMode { Unconstrained, MinSize, PreferredSize }
        public FitMode horizontalFit;
        public FitMode verticalFit;
    }

    public class LayoutElement : Behaviour
    {
        public float minWidth = -1;
        public float minHeight = -1;
        public float preferredWidth = -1;
        public float preferredHeight = -1;
        public float flexibleWidth = -1;
        public float flexibleHeight = -1;
    }
}

namespace UnityEngine.EventSystems
{
    public class EventSystem : MonoBehaviour
    {
        public static EventSystem current;
    }

    public class BaseInputModule : MonoBehaviour { }

    public class StandaloneInputModule : BaseInputModule { }

    public class PointerEventData
    {
        public Vector2 position;
        public Vector2 delta;
        public GameObject pointerEnter;
    }
    public interface IPointerClickHandler { void OnPointerClick(PointerEventData e); }
    public interface IPointerDownHandler { void OnPointerDown(PointerEventData e); }
    public interface IPointerUpHandler { void OnPointerUp(PointerEventData e); }
    public interface IBeginDragHandler { void OnBeginDrag(PointerEventData e); }
    public interface IDragHandler { void OnDrag(PointerEventData e); }
    public interface IEndDragHandler { void OnEndDrag(PointerEventData e); }
    public interface IScrollHandler { void OnScroll(PointerEventData e); }
}
