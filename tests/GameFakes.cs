using System;
using System.Collections.Generic;

// Minimal game contracts for exercising production code without Unity. API checks
// separately resolve the distributed DLL against the real game assemblies.
public class XUiController
{
    private readonly Dictionary<string, XUiController> children = new Dictionary<string, XUiController>(StringComparer.OrdinalIgnoreCase);
    public List<XUiController> Children { get; } = new List<XUiController>();
#if MODERN_UI_ATTRIBUTES
    public Dictionary<string, object> CustomAttributes = new Dictionary<string, object>();
#else
    public Dictionary<string, string> CustomAttributes = new Dictionary<string, string>();
#endif

    public XUiView ViewComponent { get; set; } = null!;
    public XUiWindowGroup WindowGroup { get; set; } = null!;
    public XUi? xui { get; set; }
    public bool IsOpen { get; private set; }
    public bool IsDirty;
    public bool GetBindingValue(ref string value, string name) => GetBindingValueInternal(ref value, name);
    public virtual bool GetBindingValueInternal(ref string value, string name) => false;
    public void AddView(string id, XUiView view) => AddController(id, new XUiController { ViewComponent = view });
    public void AddController(string id, XUiController controller)
    {
        controller.AssignGroup(WindowGroup);
        children.Add(id, controller);
        Children.Add(controller);
        if (ViewComponent != null && controller.ViewComponent != null)
            controller.ViewComponent.UiTransform.parent = ViewComponent.UiTransform;
    }
    private void AssignGroup(XUiWindowGroup group)
    {
        WindowGroup = group;
        foreach (XUiController child in children.Values)
            child.AssignGroup(group);
    }
    public XUiController? GetChildById(string id)
    {
        if (children.TryGetValue(id, out XUiController? child))
            return child;
        foreach (XUiController candidate in children.Values)
        {
            XUiController? match = candidate.GetChildById(id);
            if (match != null)
                return match;
        }
        return null;
    }
    public event XUiEvent_OnPressEventHandler? OnPress;
    public event XUiEvent_OnHoverEventHandler? OnHover;
    public int HoverSubscribers => OnHover?.GetInvocationList().Length ?? 0;
    public void Hovered(bool isOver) => OnHover?.Invoke(this, isOver);
    public void Pressed(int mouseButton)
    {
        // XUi forwards only NGUI's primary mouse ID to OnPress.
        if (mouseButton == -1)
            OnPress?.Invoke(this, mouseButton);
    }
    public int FocusSelections { get; private set; }
    public bool SelectCursorElement(bool withDelay, bool overrideCursorMode) { FocusSelections++; return true; }
    public virtual void Init()
    {
        foreach (XUiController child in children.Values)
            child.Init();
    }
    public virtual void Update(float deltaTime)
    {
        foreach (XUiController child in children.Values)
            child.Update(deltaTime);
    }
    public virtual void Cleanup()
    {
        foreach (XUiController child in children.Values)
            child.Cleanup();
    }

    public virtual void OnOpen()
    {
        IsOpen = true;
        foreach (XUiController child in children.Values)
            child.OnOpen();
        if (ViewComponent != null)
            ViewComponent.IsVisible = true;
    }

    public virtual void OnClose()
    {
        IsOpen = false;
        foreach (XUiController child in children.Values)
            child.OnClose();
        if (ViewComponent != null)
            ViewComponent.IsVisible = false;
    }
}

public sealed class XUiC_InGameMenuWindow : XUiController { }

public class XUiView
{
    public bool Enabled { get; set; } = true;
    public string ToolTip { get; set; } = string.Empty;
    public string ID { get; set; } = string.Empty;
    private bool visible = true;
    public int VisibilityWrites { get; private set; }
    public bool IsVisible { get => visible; set { visible = value; VisibilityWrites++; UiTransform.gameObject.SetActive(value); } }
    public UnityEngine.Transform UiTransform { get; } = new UnityEngine.Transform();
    public UnityEngine.Transform? rootNode;
    public bool isDirty;
    private Vector2i position;
    private Vector2i size;
    public int PositionWrites { get; private set; }
    public int SizeWrites { get; private set; }
    public Vector2i Position { get => position; set { position = value; PositionWrites++; } }
    public Vector2i Size { get => size; set { size = value; SizeWrites++; } }
}

public sealed class XUiV_Button : XUiView
{
    public bool Selected { get; set; }
}

public delegate void XUiEvent_OnPressEventHandler(XUiController sender, int mouseButton);
public delegate void XUiEvent_OnHoverEventHandler(XUiController sender, bool isOver);
public readonly record struct Vector2i(int x, int y);

public sealed class XUiV_Window : XUiView
{
    public string Anchor { get; set; } = string.Empty;
}

public sealed class XUiV_Label : XUiView
{
    private UnityEngine.Color color = new UnityEngine.Color(1f, 1f, 1f, 1f);
    public int ColourWrites { get; private set; }
    public UnityEngine.Color Color { get => color; set { color = value; ColourWrites++; } }
    private string text = string.Empty;
    public int Writes { get; private set; }
    public string Text
    {
        get => text;
        set { text = value; Writes++; }
    }
}

public sealed class XUiV_Sprite : XUiView
{
    private UnityEngine.Color color = new UnityEngine.Color(1f, 1f, 1f, 1f);
    public int ColourWrites { get; private set; }
    public UnityEngine.Color Color { get => color; set { color = value; ColourWrites++; } }
    public float fillAmount;
    public float Fill
    {
        get => fillAmount;
        set
        {
            // The legacy native setter filters relative changes of 0.5% or less.
            if (fillAmount != value && Math.Abs((value - fillAmount) / value) > 0.005f)
            {
                fillAmount = Math.Clamp(value, 0f, 1f);
                isDirty = true;
            }
        }
    }
}

public sealed class XUiV_Grid : XUiView
{
    public XUiV_Grid() => UiTransform.AddComponent(Grid);
    public int CellWidth { get; set; } = 58;
    public int CellHeight { get; set; } = 58;
    public UIGrid Grid { get; } = new UIGrid();
}

public sealed class UIGrid : UnityEngine.MonoBehaviour
{
    public int Repositions { get; private set; }
    public Exception? RepositionFailure { get; set; }
    public void Reposition()
    {
        Repositions++;
        if (RepositionFailure != null)
            throw RepositionFailure;
    }
}

public class UIWidget : UnityEngine.MonoBehaviour
{
    public string Artwork = string.Empty;
    public UnityEngine.Color Colour;
    public float Fill;
}

public sealed class UIPanel : UnityEngine.MonoBehaviour { }
public sealed class UIEventListener : UnityEngine.MonoBehaviour { }

public sealed class UIAnchor : UnityEngine.Object
{
    public enum Side { BottomLeft, Left, TopLeft, Top, TopRight, Right, BottomRight, Bottom, Center }
    public UnityEngine.Transform transform { get; } = new UnityEngine.Transform();
}

public sealed class XUi : UnityEngine.Object
{
    public readonly List<XUiWindowGroup> WindowGroups = new List<XUiWindowGroup>();
    public XUiWindowGroup? GetWindowGroupById(string name) => WindowGroups.Find(group => group.ID == name);
    internal static XUi Shared { get; } = new XUi();
    private readonly UIAnchor?[] anchors = new UIAnchor?[Enum.GetValues(typeof(UIAnchor.Side)).Length];
    private readonly UnityEngine.Transform anchorRoot;
    public UnityEngine.Transform transform { get; } = new UnityEngine.Transform();
    public XUi(bool nestedAnchors = false)
    {
        anchorRoot = nestedAnchors ? new UnityEngine.Transform { name = "Anchors", Parent = transform } : transform;
        ReplaceAnchor(UIAnchor.Side.TopLeft);
        ReplaceAnchor(UIAnchor.Side.BottomRight);
        SetViewport(1920, 1080);
    }
    public UIAnchor GetAnchor(UIAnchor.Side side) => anchors[(int)side]!;
    public void ReplaceAnchor(UIAnchor.Side side)
    {
        if (GetAnchor(side) is UIAnchor previous)
        {
            previous.Destroyed = true;
            previous.transform.Destroyed = true;
            previous.transform.Parent = null;
        }
        UIAnchor anchor = new UIAnchor();
        anchor.transform.name = side switch
        {
            UIAnchor.Side.TopLeft => "LeftTop",
            UIAnchor.Side.BottomRight => "RightBottom",
            _ => throw new ArgumentOutOfRangeException(nameof(side))
        };
        anchor.transform.Parent = anchorRoot;
        anchors[(int)side] = anchor;
    }
    public void SetViewport(int width, int height)
    {
        GetAnchor(UIAnchor.Side.TopLeft).transform.localPosition = new UnityEngine.Vector3(-width / 2f, height / 2f, 0);
        GetAnchor(UIAnchor.Side.BottomRight).transform.localPosition = new UnityEngine.Vector3(width / 2f, -height / 2f, 0);
    }
}

public sealed class XUiWindowGroup
{
    public string ID = string.Empty;
    public LocalPlayerUI? playerUI;
    public XUiController Controller = new XUiController();
}

public sealed class LocalPlayerUI : UnityEngine.Object
{
    public XUi xui { get; set; } = XUi.Shared;
    public EntityPlayerLocal? entityPlayer;
    public readonly GUIWindowManager windowManager = new GUIWindowManager();
}

public sealed class GUIWindowManager
{
    public bool HudEnabled { get; set; } = true;
    public bool ModalOpen { get; set; }
    public bool CursorOpen { get; set; }
    public bool InputActive { get; set; }
    public bool IsInputLocked;
    public bool IsHUDEnabled() => HudEnabled;
    public bool IsModalWindowOpen() => ModalOpen;
    public bool IsCursorWindowOpen() => CursorOpen;
    public bool IsInputActive() => InputActive;
}

public sealed class PlayerActionsBase
{
    private bool enabled = true;
    internal Action<bool>? BeforeEnabledChange { get; set; }
    public bool Enabled
    {
        get => enabled;
        set
        {
            BeforeEnabledChange?.Invoke(value);
            enabled = value;
        }
    }
}

public static class Localization
{
    private static readonly Dictionary<string, string> names = new Dictionary<string, string>();
    public static event Action<string>? LanguageSelected;
    public static int Subscribers => LanguageSelected?.GetInvocationList().Length ?? 0;
    private static string currentLanguage = "english";
    private static readonly Dictionary<string, Dictionary<string, string>> translations = new Dictionary<string, Dictionary<string, string>>();
    public static void SelectLanguage(string language)
    {
        currentLanguage = language;
        LanguageSelected?.Invoke(language);
    }
    public static void SetTranslation(string language, string key, string value)
    {
        if (!translations.TryGetValue(language, out Dictionary<string, string>? entries))
            translations.Add(language, entries = new Dictionary<string, string>());
        entries[key] = value;
    }
    public static void ClearTranslations() { translations.Clear(); SelectLanguage("english"); }
    public static string Get(string key, bool fallback)
    {
        if (key.StartsWith("waila", StringComparison.Ordinal))
            return translations.TryGetValue(currentLanguage, out Dictionary<string, string>? entries) && entries.TryGetValue(key, out string? value) ? value : key;
        if (!names.TryGetValue(key, out string? name))
        {
            name = "Localized " + key;
            names.Add(key, name);
        }
        return name;
    }
}

public class Entity : UnityEngine.Object
{
    public World? world;
    public int entityClass;
    public bool Unloading { get; set; }
    public bool Dead { get; set; }
    public virtual string LocalizedEntityName => "Localized entity " + entityClass;
    public bool IsMarkedForUnload() => Unloading;
    public virtual bool IsDead() => Dead;
    public virtual bool IsAlive() => !Dead;
}

public class EntityAlive : Entity
{
    public string EntityName { get; set; } = "creature";
    public EntityStats? Stats { get; set; } = new EntityStats();
    public virtual int Health => (int)Stats!.Health!.Value;
    public int GetMaxHealth() => (int)Stats!.Health!.Max;
    public override string LocalizedEntityName => Localization.Get(EntityName, false);
}

public sealed class EntityStats
{
    public Stat? Health = new Stat();
}

public sealed class Stat
{
    public float Value = 100;
    public float Max = 100;
}

public class EntityPlayer : EntityAlive
{
    private string? displayName = "Player";
    public int DisplayNameReads { get; private set; }
    public string? PlayerDisplayName
    {
        get { DisplayNameReads++; return displayName; }
        set => displayName = value;
    }
}

public sealed class EntityPlayerLocal : EntityPlayer
{
    public WorldRayHitInfo? HitInfo { get; set; }
    public UnityEngine.Ray LookRay { get; set; } = new UnityEngine.Ray(new UnityEngine.Vector3(0f, 0f, 0f), new UnityEngine.Vector3(0f, 0f, 1f));
    public UnityEngine.Ray GetLookRay() => LookRay;
    public bool Alive { get; set; } = true;
    public override bool IsAlive() => Alive;
}

public class EntityNPC : EntityAlive { }
public class EntityZombie : EntityAlive
{
    public override string LocalizedEntityName => Localization.Get(EntityClass.GetEntityClassName(entityClass), false);
}
public class EntityAnimal : EntityAlive
{
    public override string LocalizedEntityName => Localization.Get(EntityClass.GetEntityClassName(entityClass), false);
}
public class EntityTrader : EntityNPC { }
public sealed class EntityDrone : EntityNPC { }
public sealed class EntityVehicle : EntityAlive { }
public sealed class EntityCar : EntityAlive { }
public sealed class EntitySupplyCrate : EntityAlive { }
public sealed class EntityTurret : EntityAlive
{
    public ItemValue? OriginalItemValue;
    public override int Health => Math.Max(1, OriginalItemValue!.MaxUseTimes - OriginalItemValue.UseTimes);
}
public sealed class ItemValue
{
    public int MaxUseTimes { get; set; }
    public int UseTimes { get; set; }
}
public sealed class EntityItem : Entity { }
public sealed class RootTransformRefEntity : UnityEngine.Object
{
    public UnityEngine.Transform? RootTransform;
}
public static class EntityClass
{
    private static readonly Dictionary<int, string> names = new Dictionary<int, string>();
    public static string GetEntityClassName(int entityClass)
    {
        if (!names.TryGetValue(entityClass, out string? name))
        {
            name = "entity" + entityClass;
            names.Add(entityClass, name);
        }
        return name;
    }
}

public sealed class WorldRayHitInfo
{
    public bool bHitValid = true;
    public string tag = "B_Mesh";
    public UnityEngine.Transform? transform;
    public HitInfoDetails hit;
}

public sealed class XmlFile
{
    public System.Xml.Linq.XDocument XmlDoc;
    public XmlFile(System.Xml.Linq.XDocument document) => XmlDoc = document;
    public XmlFile(XmlFile source) => XmlDoc = new System.Xml.Linq.XDocument(source.XmlDoc);
}

public struct HitInfoDetails
{
    public BlockValue blockValue;
    public Vector3i blockPos;
    public float distanceSq;
}

public static class GameUtils
{
    public static bool IsBlockOrTerrain(string tag) => tag == "B_Mesh" || tag == "T_Mesh";
    public static Entity? GetHitRootEntity(string tag, UnityEngine.Transform transform)
    {
        if (tag.StartsWith("E_BP_", StringComparison.Ordinal))
        {
            RootTransformRefEntity? root = transform.GetComponent<RootTransformRefEntity>();
            if (root)
                return root.RootTransform ? root.RootTransform.GetComponent<Entity>() : null;
            return transform.GetComponentInParent<Entity>();
        }
        return tag.StartsWith("E_Vehicle", StringComparison.Ordinal) ? transform.GetComponentInParent<Entity>() : null;
    }
}

public readonly record struct Vector3i(int X, int Y, int Z);

public static class Origin
{
    public static UnityEngine.Vector3 position;
}

public static class Constants
{
    public const int cLayerTerrainCollision = 16;
}

public sealed class World
{
    private readonly Dictionary<Vector3i, BlockValue> blocks = new Dictionary<Vector3i, BlockValue>();
    public int Reads { get; private set; }
    public Exception? ReadFailure { get; set; }
    public void SetBlock(Vector3i position, BlockValue value) => blocks[position] = value;
    public BlockValue GetBlock(Vector3i position)
    {
        Reads++;
        if (ReadFailure != null)
            throw ReadFailure;
        return blocks.TryGetValue(position, out BlockValue value) ? value : default;
    }
}

public struct BlockValue
{
    public BlockValue(Block block, int damage = 0, bool child = false)
    {
        Block = block;
        this.damage = damage;
        ischild = child;
    }

    public Block Block { get; }
    public int type => Block?.Id ?? 0;
    public bool isair => type == 0;
    public int damage;
    public bool ischild;
}

public sealed class Block
{
    public Block(int id, string name, int maximum, bool terrain = false)
    {
        Id = id;
        Name = name;
        Maximum = maximum;
        shape = new BlockShape(terrain);
    }

    public int Id { get; }
    public string Name { get; set; }
    public int Maximum { get; set; }
    public readonly BlockShape shape;
    public readonly MultiBlockArray multiBlockPos = new MultiBlockArray();
    public int GetShownMaxDamage() => Maximum;
}

public sealed class BlockShape
{
    private readonly bool terrain;
    public BlockShape(bool terrain) => this.terrain = terrain;
    public bool IsTerrain() => terrain;
}

public sealed class MultiBlockArray
{
    public Vector3i ParentPosition { get; set; }
    public Vector3i GetParentPos(Vector3i position, BlockValue value) => ParentPosition;
}

namespace Waila
{
    internal static class ModApi
    {
        internal static HudDefinition? Definition { get; set; }
        internal static SettingsStore? Preferences { get; set; }
        internal static bool ModernAnchors { get; set; }
        internal static SettingsPanel? PreviewOwner { get; set; }
        internal static Func<Block, string> BlockName { get; set; } = block => block.Name;
        internal static Func<EntityAlive, string> EntityName { get; set; } = EntityNames.Resolve();
        internal static TargetNameBinding? NamedEntities { get; set; }
        internal static List<Exception> Failures { get; } = new List<Exception>();
        internal static void ReportFailure(string message, Exception exception) => Failures.Add(exception);
    }
}

namespace UnityEngine
{
    public enum KeyCode
    {
        None = 0, Escape = 27, Space = 32, Alpha0 = 48, Alpha9 = 57, A = 97, H = 104, J = 106,
        RightShift = 303, LeftShift = 304, RightControl = 305, LeftControl = 306,
        RightAlt = 307, LeftAlt = 308, RightCommand = 309, LeftCommand = 310,
        LeftWindows = 311, RightWindows = 312, AltGr = 313,
        Mouse0 = 323, Mouse1, Mouse2, Mouse3, Mouse4, Mouse5, Mouse6,
        JoystickButton0 = 330
    }

    public static class Application
    {
        private static bool focused = true;
        public static event Action<bool>? focusChanged;
        internal static int FocusSubscribers => focusChanged?.GetInvocationList().Length ?? 0;
        public static bool isFocused
        {
            get => focused;
            set
            {
                if (focused == value)
                    return;
                focused = value;
                focusChanged?.Invoke(value);
            }
        }
    }

    public static class Input
    {
        internal static HashSet<KeyCode> HeldKeys { get; } = new HashSet<KeyCode>();
        internal static HashSet<KeyCode> PressedKeys { get; } = new HashSet<KeyCode>();
        internal static int KeyReads { get; private set; }
        public static bool anyKey => HeldKeys.Count != 0;
        public static bool anyKeyDown => PressedKeys.Count != 0;
        public static bool GetKey(KeyCode key)
        {
            KeyReads++;
            return HeldKeys.Contains(key);
        }
        public static bool GetKeyDown(KeyCode key) => PressedKeys.Contains(key);
    }

    public enum QueryTriggerInteraction { UseGlobal, Ignore, Collide }

    public readonly struct Ray
    {
        public Vector3 origin { get; }
        public Vector3 direction { get; }
        public Ray(Vector3 origin, Vector3 direction) { this.origin = origin; this.direction = direction; }
    }

    public struct RaycastHit
    {
        public Transform transform;
        public float distance;
    }

    public static class Physics
    {
        public static RaycastHit? Hit { get; set; }
        public static int Casts { get; private set; }
        public static Ray LastRay { get; private set; }
        public static float LastMaximum { get; private set; }
        public static int LastMask { get; private set; }
        public static QueryTriggerInteraction LastTriggers { get; private set; }

        public static bool Raycast(Ray ray, out RaycastHit hit, float maximum, int mask, QueryTriggerInteraction triggers)
        {
            Casts++;
            LastRay = ray;
            LastMaximum = maximum;
            LastMask = mask;
            LastTriggers = triggers;
            hit = Hit.GetValueOrDefault();
            return Hit.HasValue;
        }

        public static void Reset()
        {
            Hit = null;
            Casts = 0;
            LastRay = default;
            LastMaximum = 0f;
            LastMask = 0;
            LastTriggers = default;
        }
    }

    public static class Time
    {
        public static float unscaledDeltaTime { get; set; }
    }
    public readonly struct Color : IEquatable<Color>
    {
        public readonly float r;
        public readonly float g;
        public readonly float b;
        public readonly float a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color Lerp(Color start, Color end, float position)
        {
            position = Math.Clamp(position, 0f, 1f);
            return new Color(start.r + (end.r - start.r) * position, start.g + (end.g - start.g) * position,
                start.b + (end.b - start.b) * position, start.a + (end.a - start.a) * position);
        }
        public static bool operator ==(Color first, Color second) => first.Equals(second);
        public static bool operator !=(Color first, Color second) => !first.Equals(second);
        public bool Equals(Color other) => r == other.r && g == other.g && b == other.b && a == other.a;
        public override bool Equals(object? obj) => obj is Color other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(r, g, b, a);
    }
    public class Object
    {
        private static int nextInstanceId;
        private readonly int instanceId = System.Threading.Interlocked.Increment(ref nextInstanceId);
        public int GetInstanceID() => instanceId;
        public string name { get; set; } = string.Empty;
        public bool Destroyed { get; set; }
        public static GameObject Instantiate(GameObject original, Transform parent, bool worldPositionStays) => original.Clone(parent);
        public static void Destroy(Object value)
        {
            value.Destroyed = true;
            if (value is GameObject gameObject)
            {
                foreach (Component component in gameObject.GetComponentsInChildren<Component>(true))
                {
                    component.Destroyed = true;
                    component.gameObject.Destroyed = true;
                }
                gameObject.transform.Parent = null;
            }
        }
        public static implicit operator bool([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] Object? value) => value != null && !value.Destroyed;
        public static bool operator ==(Object? left, Object? right)
        {
            if (ReferenceEquals(left, null))
                return ReferenceEquals(right, null) || right!.Destroyed;
            if (ReferenceEquals(right, null))
                return left.Destroyed;
            return ReferenceEquals(left, right);
        }
        public static bool operator !=(Object? left, Object? right) => !(left == right);
        public override bool Equals(object? other) => other is Object value ? this == value : other is null && Destroyed;
        public override int GetHashCode() => instanceId;
    }

    public class Component : Object
    {
        public GameObject gameObject { get; internal set; } = null!;
        public Transform transform => this as Transform ?? gameObject.transform;
    }

    public class Behaviour : Component
    {
        public bool enabled { get; set; } = true;
    }

    public class MonoBehaviour : Behaviour { }
    public sealed class Collider : Component { public bool enabled { get; set; } = true; }

    public sealed class GameObject : Object
    {
        public Transform transform { get; }
        public bool activeSelf { get; private set; } = true;
        public bool activeInHierarchy => !Destroyed && activeSelf && (transform.Parent?.gameObject.activeInHierarchy ?? true);
        public int ActivationWrites { get; private set; }
        public Exception? CloneFailure { get; set; }
        public GameObject(string name)
        {
            this.name = name;
            transform = new Transform(this);
        }
        internal GameObject(Transform transform) => this.transform = transform;
        public void SetActive(bool value) { activeSelf = value; ActivationWrites++; }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component
        {
            List<T> found = new List<T>();
            Visit(transform);
            return found.ToArray();
            void Visit(Transform node)
            {
                if (!includeInactive && !node.gameObject.activeInHierarchy)
                    return;
                if (node is T match && !match.Destroyed)
                    found.Add(match);
                foreach (Object component in node.Components)
                    if (component is T result && !result.Destroyed)
                        found.Add(result);
                for (int index = 0; index < node.childCount; index++)
                    Visit(node.GetChild(index));
            }
        }
        internal GameObject Clone(Transform parent)
        {
            if (CloneFailure != null)
                throw CloneFailure;
            GameObject clone = new GameObject(name);
            clone.activeSelf = activeSelf;
            clone.transform.Parent = parent;
            clone.transform.localPosition = transform.localPosition;
            clone.transform.localRotation = transform.localRotation;
            clone.transform.localScale = transform.localScale;
            foreach (Object source in transform.Components)
                if (source is Component component)
                {
                    Component copy = (Component)Activator.CreateInstance(component.GetType())!;
                    foreach (System.Reflection.FieldInfo field in component.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public))
                        if (!field.IsInitOnly)
                            field.SetValue(copy, field.GetValue(component));
                    if (component is Behaviour behaviour && copy is Behaviour copiedBehaviour)
                        copiedBehaviour.enabled = behaviour.enabled;
                    clone.transform.AddComponent(copy);
                }
            for (int index = 0; index < transform.childCount; index++)
                transform.GetChild(index).gameObject.Clone(clone.transform);
            return clone;
        }
    }
    public struct Vector3
    {
        public float x;
        public float y;
        public float z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator *(Vector3 vector, float scale) => new Vector3(vector.x * scale, vector.y * scale, vector.z * scale);
        public static bool operator ==(Vector3 a, Vector3 b) => (a - b).LengthSquared < 0.0000000001f;
        public static bool operator !=(Vector3 a, Vector3 b) => !(a == b);
        private float LengthSquared => x * x + y * y + z * z;
        public override bool Equals(object? obj) => obj is Vector3 value && x == value.x && y == value.y && z == value.z;
        public override int GetHashCode() => HashCode.Combine(x, y, z);
        internal System.Numerics.Vector3 Numerics => new System.Numerics.Vector3(x, y, z);
        internal static Vector3 From(System.Numerics.Vector3 value) => new Vector3(value.X, value.Y, value.Z);
    }

    public readonly struct Quaternion
    {
        private readonly System.Numerics.Quaternion value;
        private Quaternion(System.Numerics.Quaternion value) => this.value = value;
        public static Quaternion identity => new Quaternion(System.Numerics.Quaternion.Identity);
        public static Quaternion Euler(float x, float y, float z) => new Quaternion(System.Numerics.Quaternion.CreateFromYawPitchRoll(
            y * MathF.PI / 180, x * MathF.PI / 180, z * MathF.PI / 180));
        public static Quaternion Inverse(Quaternion value) => new Quaternion(System.Numerics.Quaternion.Inverse(value.value));
        public static Quaternion operator *(Quaternion a, Quaternion b) => new Quaternion(a.value * b.value);
        public static bool operator ==(Quaternion a, Quaternion b) => MathF.Abs(System.Numerics.Quaternion.Dot(a.value, b.value)) > 0.999999f;
        public static bool operator !=(Quaternion a, Quaternion b) => !(a == b);
        public override bool Equals(object? obj) => obj is Quaternion other && value.Equals(other.value);
        public override int GetHashCode() => value.GetHashCode();
        public static Vector3 operator *(Quaternion rotation, Vector3 point) => Vector3.From(System.Numerics.Vector3.Transform(point.Numerics, rotation.value));
    }

    public sealed class Transform : Component
    {
        public Transform() => gameObject = new GameObject(this);
        internal Transform(GameObject owner) => gameObject = owner;
        public string tag { get; set; } = string.Empty;
        public bool CompareTag(string value) => tag == value;
        private readonly List<Object> components = new List<Object>();
        private readonly List<Transform> children = new List<Transform>();
        internal IReadOnlyList<Object> Components => components;
        public int childCount => children.Count;
        public Transform GetChild(int index) => children[index];
        public void SetParent(Transform parent, bool worldPositionStays) => Parent = parent;
        private Transform? parentTransform;
        public Transform? Parent
        {
            get => parentTransform;
            set
            {
                parentTransform?.children.Remove(this);
                parentTransform = value;
                parentTransform?.children.Add(this);
            }
        }
        public Transform? Find(string name) => children.Find(child => child.name == name);
        public Transform parent { get => Parent!; set => Parent = value; }
        public Vector3 localPosition;
        public Vector3 localScale = new Vector3(1f, 1f, 1f);
        public Quaternion localRotation = Quaternion.identity;
        public Vector3 lossyScale => Parent is null ? localScale : Multiply(Parent.lossyScale, localScale);
        public Vector3 position
        {
            get => Parent?.TransformPoint(localPosition) ?? localPosition;
            set => localPosition = Parent?.InverseTransformPoint(value) ?? value;
        }
        public Quaternion rotation
        {
            get => Parent is null ? localRotation : Parent.rotation * localRotation;
            set => localRotation = Parent is null ? value : Quaternion.Inverse(Parent.rotation) * value;
        }
        public Vector3 TransformPoint(Vector3 point) => position + TransformVector(point);
        public Vector3 TransformVector(Vector3 vector) => rotation * Multiply(lossyScale, vector);
        public Vector3 InverseTransformPoint(Vector3 point) => InverseTransformVector(point - position);
        public Vector3 InverseTransformVector(Vector3 vector)
        {
            vector = Quaternion.Inverse(rotation) * vector;
            Vector3 scale = lossyScale;
            return new Vector3(vector.x / scale.x, vector.y / scale.y, vector.z / scale.z);
        }
        private static Vector3 Multiply(Vector3 a, Vector3 b) => new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);
        public void AddComponent(Object component)
        {
            components.Add(component);
            if (component is Component attached)
                attached.gameObject = gameObject;
        }
        public int ComponentReads { get; private set; }
        public T? GetComponent<T>() where T : class
        {
            ComponentReads++;
            foreach (Object component in components)
                if (component is T result)
                    return result;
            return null;
        }
        public T? GetComponentInParent<T>() where T : class => GetComponent<T>() ?? Parent?.GetComponentInParent<T>();
    }
}
