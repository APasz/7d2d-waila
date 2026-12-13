using System;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace Waila;

public sealed class ModApi : IModApi
{
    internal static HudDefinition? Definition { get; private set; }
    internal static SettingsStore? Preferences { get; private set; }
    internal static SettingsPanel? PreviewOwner { get; set; }
    internal static Func<Block, string> BlockName { get; private set; } = block => block.GetLocalizedBlockName();
    internal static Func<EntityAlive, string> EntityName { get; private set; } = null!;
    internal static TargetNameBinding? NamedEntities { get; private set; }
    internal static bool ModernAnchors { get; } = typeof(XUiController).GetField(nameof(XUiController.xui)) != null;

    public void InitMod(Mod modInstance)
    {
        if (GameManager.IsDedicatedServer)
            return;

        try
        {
            HudDefinition definition = new HudDefinition();
            Preferences = new SettingsStore(Path.Combine(GameIO.GetUserGameDataDir(), "Waila", "Settings.xml"), definition.Defaults);
            BlockName = ResolveBlockName();
            EntityName = EntityNames.Resolve();
            Definition = definition;
            MethodInfo load = typeof(XUiFromXml).GetMethod(nameof(XUiFromXml.Load), new[] { typeof(XmlFile) })
                ?? throw new MissingMethodException(typeof(XUiFromXml).FullName, nameof(XUiFromXml.Load));
            Harmony harmony = new Harmony("apasz.waila");
            harmony.Patch(load, prefix: new HarmonyMethod(typeof(ModApi), nameof(BeforeLoadUi)));
            try { SettingsHudPreview.Install(harmony); }
            catch (Exception exception) { ReportFailure("Could not enable the native HUD preview in settings. Waila's target preview remains available.", exception); }
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name != "UndeadLegacy")
                    continue;
                try { NativeTargetBar.Install(harmony, assembly); }
                catch (Exception exception) { ReportFailure("Could not replace UL's target bar. Its native display remains available.", exception); }
            }
            Log.Out("[Waila] Loaded client block and entity HUD.");
        }
        catch (Exception exception)
        {
            Definition = null;
            ReportFailure("Could not initialize the HUD. Waila is disabled.", exception);
        }
    }

    private static void BeforeLoadUi(ref XmlFile _xmlFile)
    {
        HudDefinition? definition = Definition;
        if (definition == null)
            return;

        try
        {
            XmlFile localUi = definition.InjectLocal(_xmlFile, ModernAnchors, NativeTargetBar.Installed);
            if (localUi.XmlDoc.Root?.Name == "windows" && localUi.XmlDoc.Root.Elements("window").Any(element => HudDefinition.HasName(element, "windowToolbelt")))
                NamedEntities = EntityNames.ResolveBinding(localUi.XmlDoc);
            _xmlFile = localUi;
        }
        catch (Exception exception)
        {
            Definition = null;
            ReportFailure("Could not add the local HUD. Waila is disabled.", exception);
        }
    }

    internal static void ReportFailure(string message, Exception exception) =>
        Log.Error("[Waila] " + message + Environment.NewLine + exception);

    private static Func<Block, string> ResolveBlockName()
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.GetName().Name != "UndeadLegacy")
                continue;

            Type type = assembly.GetType("ULM_Blocks", throwOnError: true)!;
            MethodInfo method = type.GetMethod("GetLocalizedBlockInteractName", BindingFlags.Public | BindingFlags.Static,
                binder: null, types: new[] { typeof(Block) }, modifiers: null)
                ?? throw new MissingMethodException(type.FullName, "GetLocalizedBlockInteractName");
            return (Func<Block, string>)Delegate.CreateDelegate(typeof(Func<Block, string>), method);
        }

        return block => block.GetLocalizedBlockName();
    }
}
