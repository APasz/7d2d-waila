using System;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using HarmonyLib;

namespace Waila;

internal static class NativeTargetBar
{
    internal const string ControllerId = "ULM_TargetHealthBar";
    internal const string BarId = "wailaNativeTargetBar";
    internal const string EffectsId = "wailaTargetEffects";
    internal const string EffectsController = "Waila.TargetEffects, Waila";
    internal const string VisibilityBinding = "wailaNativeTargetBarVisible";
    private static readonly ConditionalWeakTable<LocalPlayerUI, BlockHud> huds = new ConditionalWeakTable<LocalPlayerUI, BlockHud>();
    private static Func<bool> blockTarget = () => false;
    internal static bool Installed { get; private set; }

    public static void Install(Harmony harmony, Assembly overhaul)
    {
        Type controller = overhaul.GetType("XUiC_" + ControllerId, throwOnError: true)!;
        MethodInfo method = controller.GetMethod("GetBindingValueInternal", new[] { typeof(string).MakeByRefType(), typeof(string) })
            ?? throw new MissingMethodException(controller.FullName, "GetBindingValueInternal");
        if (method.ReturnType != typeof(bool) || !typeof(XUiController).IsAssignableFrom(controller))
            throw new InvalidOperationException("Unsupported Undead Legacy target bar controller.");
        Type target = overhaul.GetType("ULM_Target", throwOnError: true)!;
        FieldInfo field = target.GetField("IsBlock", BindingFlags.Static | BindingFlags.Public)
            ?? throw new MissingFieldException(target.FullName, "IsBlock");
        blockTarget = Expression.Lambda<Func<bool>>(Expression.Field(null, field)).Compile();
        harmony.Patch(method, prefix: new HarmonyMethod(typeof(NativeTargetBar), nameof(BeforeBinding)));
        Installed = true;
    }

    /// <summary>Separates native name/health visuals from the original effects panel on a private UI copy.</summary>
    internal static bool Inject(XDocument document)
    {
        if (document.Root?.Name != "windows")
            return false;
        bool changed = false;
        foreach (XElement controller in document.Descendants().Where(IsTargetBar).ToArray())
        {
            XElement bar = RequiredPart(controller, "BarContent", "sprite");
            XElement text = RequiredPart(controller, "TextContent", "label");
            XElement effects = RequiredPart(controller, "TargetBuffs", "grid");
            XElement[] existing = controller.DescendantsAndSelf().Where(element => HudDefinition.HasName(element, BarId)).ToArray();
            if (existing.Length > 1 || (existing.Length == 1 &&
                (existing[0].Name != "rect" || (string?)existing[0].Attribute("visible") != "{" + VisibilityBinding + "}" ||
                !ReferenceEquals(bar.Parent, existing[0]) || !ReferenceEquals(text.Parent, existing[0]))))
                throw new FormatException("Waila's native target bar container conflicts with an existing UI element.");

            XElement? wrapper = existing.SingleOrDefault();
            XElement panel = (wrapper ?? bar).Parent ?? throw new FormatException("UL's target bar has no visual container.");
            if (!ReferenceEquals(text.Parent, wrapper ?? panel) || (string?)panel.Attribute("visible") != "{isVisible}")
                throw new FormatException("Unsupported UL target bar layout: name and health must share its visibility container.");
            XElement effectBranch = effects.AncestorsAndSelf().SingleOrDefault(element => ReferenceEquals(element.Parent, panel))
                ?? throw new FormatException("Unsupported UL target bar layout: effects must share its visibility container.");
            if (ReferenceEquals(effectBranch, bar) || ReferenceEquals(effectBranch, text) || ReferenceEquals(effectBranch, wrapper))
                throw new FormatException("Unsupported UL target bar layout: effects are nested inside its name or health display.");
            XElement[] effectContainers = controller.DescendantsAndSelf().Where(element => HudDefinition.HasName(element, EffectsId)).ToArray();
            if (effectContainers.Length > 1 || (effectContainers.Length == 1 &&
                (effectContainers[0].Name != "rect" || !ReferenceEquals(effectContainers[0], effectBranch) ||
                (string?)effectContainers[0].Attribute("controller") != EffectsController)))
                throw new FormatException("Waila's native effects container conflicts with an existing UI element.");

            if (wrapper == null)
            {
                XElement[] visuals = panel.Elements().Where(element => !ReferenceEquals(element, effectBranch)).ToArray();
                wrapper = new XElement("rect", new XAttribute("name", BarId), new XAttribute("pos", "0,0"),
                    new XAttribute("visible", "{" + VisibilityBinding + "}"));
                foreach (string dimension in new[] { "size", "width", "height" })
                    if (panel.Attribute(dimension) is XAttribute attribute)
                        wrapper.SetAttributeValue(attribute.Name, attribute.Value);
                visuals[0].AddBeforeSelf(wrapper);
                foreach (XElement visual in visuals)
                {
                    visual.Remove();
                    wrapper.Add(visual);
                }
                changed = true;
            }
            if (effectContainers.Length == 0)
            {
                XElement effectsWrapper = new XElement("rect", new XAttribute("name", EffectsId), new XAttribute("pos", "0,0"),
                    new XAttribute("controller", EffectsController));
                effectBranch.AddBeforeSelf(effectsWrapper);
                effectBranch.Remove();
                effectsWrapper.Add(effectBranch);
                changed = true;
            }
        }
        return changed;
    }

    private static bool IsTargetBar(XElement element) => XmlConfig.ControllerName(element) == ControllerId;

    private static XElement RequiredPart(XElement controller, string id, string type)
    {
        XElement[] matches = controller.Descendants().Where(element => HudDefinition.HasName(element, id)).ToArray();
        if (matches.Length != 1 || matches[0].Name != type)
            throw new FormatException($"UL's target bar must contain exactly one <{type} name=\"{id}\">.");
        return matches[0];
    }

    public static void Register(LocalPlayerUI playerUi, BlockHud hud)
    {
        huds.Remove(playerUi);
        huds.Add(playerUi, hud);
    }

    public static void Unregister(LocalPlayerUI? playerUi, BlockHud hud)
    {
        // Unity's destroyed objects still exist as managed weak-table keys.
        if (playerUi is not null && huds.TryGetValue(playerUi, out BlockHud? current) && ReferenceEquals(current, hud))
            huds.Remove(playerUi);
    }

    internal static BlockHud? FindHud(XUiController owner) =>
        owner.WindowGroup?.playerUI is LocalPlayerUI playerUi && huds.TryGetValue(playerUi, out BlockHud? hud) &&
        ReferenceEquals(hud.WindowGroup?.playerUI, playerUi) ? hud : null;

    internal static bool ShouldSuppress(XUiController owner, bool isBlock) => FindHud(owner)?.ReplacesNativeBar(isBlock) == true;

    internal static bool BeforeBinding(XUiController __instance, ref string __0, string __1, ref bool __result)
    {
        // UL's original isVisible binding also refreshes effects, so it must always run.
        if (__1 != VisibilityBinding)
            return true;
        __0 = ShouldSuppress(__instance, blockTarget()) ? "false" : "true";
        __result = true;
        return false;
    }
}
