using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Mono.Cecil;
using Waila;

int checks = 0;
string defaults = HudSettings.Defaults.ToXml().ToString();

CheckHealth(100, 0, 100, 1f);
CheckHealth(1000, 350, 650, 0.65f);
CheckHealth(100, 100, 0, 0f);
CheckHealth(100, 101, 0, 0f);
CheckHealth(0, 0, 0, 0f);
CheckHealth(int.MaxValue, int.MaxValue - 1, 1, 1f / int.MaxValue);
Throws<ArgumentOutOfRangeException>(() => TargetHealth.FromDamage(-1, 0));
Throws<ArgumentOutOfRangeException>(() => TargetHealth.FromDamage(100, -1));
Throws<ArgumentOutOfRangeException>(() => TargetHealth.FromCurrent(-1, 100));
Throws<ArgumentOutOfRangeException>(() => TargetHealth.FromCurrent(10, -1));
Throws<ArgumentOutOfRangeException>(() => TargetHealth.FromDamage(int.MinValue, 1));
Check(TargetHealth.FromCurrent(150, 100).Fill == 1f && TargetHealth.FromCurrent(150, 100).Current == 150,
    "A health buff can exceed the base maximum without overflowing its bar.");
Check(!TargetHealth.FromDamage(0, 0).HasHealth, "Zero durability has no HP bar.");
Check(!TargetHealth.FromDamage(100, 20).Equals(TargetHealth.FromDamage(200, 120)), "Equal remaining HP with a changed maximum refreshes the HUD.");

HudDefinition definition = new HudDefinition();
LocalUiChecks.Run(definition, Check);
Check(definition.Defaults.MaxDistance > 0 && definition.Defaults.UpdateInterval > 0, "Default polling settings are valid.");

foreach (string value in new[] { "0", "-1", "31", "NaN", "Infinity", "1,5", "not-a-number" })
    InvalidSetting("max_distance", value);
foreach (string value in new[] { "0", "0.01", "2", "NaN", "Infinity" })
    InvalidSetting("update_interval", value);
foreach (string key in new[] { "enabled", "show_health_numbers", "show_health_bar", "include_terrain",
    "show_blocks", "show_entities", "show_creatures", "show_players", "show_vehicles", "show_drones", "show_turrets", "show_target_name" })
    InvalidSetting(key, "yes");

XDocument missing = XDocument.Parse(defaults);
missing.Root!.Attribute("max_distance")!.Remove();
Throws<FormatException>(() => Load(missing.ToString()));
XDocument unknown = XDocument.Parse(defaults);
unknown.Root!.SetAttributeValue("max_distnace", "5");
Throws<FormatException>(() => Load(unknown.ToString()));
XDocument nested = XDocument.Parse(defaults);
nested.Root!.Add(new XElement("window"));
Throws<FormatException>(() => Load(nested.ToString()));
foreach (string value in new[] { "0", "Unknown", "CenterTop" })
    InvalidSetting("anchor", value);
foreach (string value in new[] { "0", "Unknown", "Bar,Name,Health" })
    InvalidSetting("element_order", value);
XDocument namespacedSetting = XDocument.Parse(defaults);
namespacedSetting.Root!.SetAttributeValue(XName.Get("enabled", "urn:unknown"), "true");
Throws<FormatException>(() => Load(namespacedSetting.ToString()));
Throws<XmlException>(() => Load("<!DOCTYPE wailaSettings [<!ENTITY external SYSTEM 'file:///etc/passwd'>]>" + defaults));
foreach (int invalidSize in new[] { 0, -1, 4001 })
    Throws<FormatException>(() => NativeUi.ValidateSize(invalidSize, 64));

CultureInfo previousCulture = CultureInfo.CurrentCulture;
try
{
    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
    Check(Load(defaults).UpdateInterval == 0.1f, "Configuration decimals are independent of the user's locale.");
}
finally
{
    CultureInfo.CurrentCulture = previousCulture;
}

XDocument windows = XDocument.Parse("<windows><window name='windowToolbelt'/><window name='serverHud'/></windows>");
XDocument original = new XDocument(windows);
definition.Inject(windows, "Waila.BlockHud, Waila");
definition.Inject(windows, "Waila.BlockHud, Waila");
Check(windows.Root!.Elements().Count() == 3, "Repeated window loading adds exactly one HUD.");
Check(XNode.DeepEquals(original.Root!.Elements().Last(), windows.Root.Elements().ElementAt(1)), "Other HUDs are preserved.");
XElement injected = windows.Root.Elements().Last();
Check((string?)injected.Attribute("controller") == "Waila.BlockHud, Waila", "The controller is explicitly assembly-qualified.");
Check((string?)injected.Attribute("anchor") == "CenterTop", "The legacy HUD uses legacy anchor names.");
injected.SetAttributeValue("pos", "123,456");
XDocument fresh = new XDocument(original);
definition.Inject(fresh, "Waila.BlockHud, Waila");
Check((string?)fresh.Root!.Elements().Last().Attribute("pos") != "123,456", "UI reloads do not mutate the configuration template.");

XDocument groups = XDocument.Parse("<xui><ruleset name='default'><window_group name='toolbelt'><window name='serverHud'/></window_group></ruleset><ruleset name='alternate'><window_group name='toolbelt'/></ruleset></xui>");
definition.Inject(groups, "Waila.BlockHud, Waila");
definition.Inject(groups, "Waila.BlockHud, Waila");
Check(groups.Descendants("window").Count(window => (string?)window.Attribute("name") == definition.WindowName) == 2,
    "Each ruleset gets one HUD reference after server configuration loads.");
XDocument modernGroups = XDocument.Parse("<xui><window_group name='toolbelt'><window name='serverHud'/></window_group></xui>");
definition.Inject(modernGroups, "Waila.BlockHud, Waila", true);
definition.Inject(modernGroups, "Waila.BlockHud, Waila", true);
Check(modernGroups.Descendants("window").Count(window => (string?)window.Attribute("name") == definition.WindowName) == 1,
    "Modern flat window groups get exactly one HUD reference.");
XDocument modernWindows = new XDocument(original);
definition.Inject(modernWindows, "Waila.BlockHud, Waila", true);
Check((string?)modernWindows.Root!.Elements().Last().Attribute("anchor") == "Top", "Modern UI uses modern anchor names.");
Check(!modernWindows.Descendants("boxbg").Any() && !modernWindows.Descendants("headerbg").Any() &&
    !modernWindows.Descendants("ulmBackground").Any(), "The block HUD does not use menu panels or their header backgrounds.");
Throws<FormatException>(() => NativeUi.Frame(360, 30, 34, UiTheme.VanillaLegacy));
XDocument collision = new XDocument(original);
collision.Root!.Add(new XElement("window", new XAttribute("name", definition.WindowName), new XAttribute("controller", "AnotherHud")));
XDocument beforeCollision = new XDocument(collision);
Throws<FormatException>(() => definition.Inject(collision, "Waila.BlockHud, Waila"));
Check(XNode.DeepEquals(collision, beforeCollision), "A window-name collision does not change another mod's UI.");
collision.Root.Elements().Last().SetAttributeValue("name", definition.WindowName.ToUpperInvariant());
Throws<FormatException>(() => definition.Inject(collision, "Waila.BlockHud, Waila"));
collision.Root.Elements().Last().SetAttributeValue("controller", "Waila.BlockHud, Waila");
Throws<FormatException>(() => definition.Inject(collision, "Waila.BlockHud, Waila"));
foreach (string name in new[] { definition.WindowName, SettingsUi.PanelWindowId, SettingsUi.PreviewWindowId })
    foreach (bool differentCase in new[] { false, true })
    {
        XElement expected = new XElement("window", new XAttribute("name", name), new XAttribute("controller", "Waila.Controller, Waila"));
        XElement duplicate = new XElement(expected);
        if (differentCase)
            duplicate.SetAttributeValue("name", name.ToUpperInvariant());
        XElement root = new XElement("windows", new XElement(expected), duplicate);
        XElement before = new XElement(root);
        Throws<FormatException>(() => HudDefinition.AddWindow(root, expected));
        Check(XNode.DeepEquals(root, before), "Duplicate Waila window definitions are rejected before changing the UI.");
    }
XDocument menu = XDocument.Parse("<windows><window name='windowMainMenu'/></windows>");
XDocument menuBefore = new XDocument(menu);
definition.Inject(menu, "Waila.BlockHud, Waila");
Check(XNode.DeepEquals(menu, menuBefore), "The main menu is not modified.");
HudDefinition disabledDefinition = new HudDefinition(definition.Defaults.With(enabled: false));
XDocument untouched = new XDocument(original);
disabledDefinition.Inject(untouched, "Waila.BlockHud, Waila");
Check(untouched.Descendants("window").Any(element => (string?)element.Attribute("name") == definition.WindowName), "Disabled HUDs remain available for in-game re-enabling.");

HudBehaviorChecks.Run(definition, new HudDefinition(definition.Defaults.With(showHealthNumbers: false, showHealthBar: false)),
    new HudDefinition(definition.Defaults.With(includeTerrain: false)), Check);
EntityBehaviorChecks.Run(definition, Check);
EntityLingerChecks.Run(definition, Check);
EntityDistanceChecks.Run(definition, Check);
EntityNameChecks.Run(definition, Check);
HudInputChecks.Run(definition, Check);
HealthColourChecks.Run(definition, Check);
SettingsBehaviorChecks.Run(definition, Check);
SettingsHudPreviewChecks.Run(definition, Check);
PositionChecks.Run(definition, Check);
HudLayoutChecks.Run(definition, Check);
NativeTargetBarChecks.Run(Check);
EffectBehaviorChecks.Run(definition, Check);
LocalizationChecks.Run(definition, Check);
Check(UnityEngine.Application.FocusSubscribers == 0, "All HUD and settings focus handlers are released after cleanup.");

Console.WriteLine($"Passed {checks} behavior checks.");
if (args.Length > 0)
{
    if (args.Length < 2)
        throw new ArgumentException("Expected a Waila.dll followed by one or more game directories.");
    foreach (string gameDirectory in args.Skip(1))
        VerifyApi(args[0], gameDirectory);
}

void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
    checks++;
}

void Throws<T>(Action action) where T : Exception
{
    try
    {
        action();
    }
    catch (T)
    {
        checks++;
        return;
    }
    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}

HudSettings Load(string xml)
{
    using MemoryStream stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
    return SettingsStore.Read(stream, HudSettings.Defaults);
}

void InvalidSetting(string name, string value)
{
    XDocument document = XDocument.Parse(defaults);
    document.Root!.SetAttributeValue(name, value);
    Throws<FormatException>(() => Load(document.ToString()));
}

void CheckHealth(int maximum, int damage, int current, float fill)
{
    TargetHealth health = TargetHealth.FromDamage(maximum, damage);
    Check(health.Current == current && health.Maximum == maximum && Math.Abs(health.Fill - fill) < 0.000001f,
        $"Incorrect health for maximum={maximum}, damage={damage}.");
}

void VerifyApi(string modPath, string gameDirectory)
{
    string managedDirectory = Path.Combine(gameDirectory, "7DaysToDie_Data/Managed");
    string harmonyDirectory = Path.Combine(gameDirectory, "BepInEx/core");
    if (!File.Exists(Path.Combine(harmonyDirectory, "0Harmony.dll")))
        harmonyDirectory = Path.Combine(gameDirectory, "Mods/0_TFP_Harmony");

    using DefaultAssemblyResolver resolver = new DefaultAssemblyResolver();
    resolver.AddSearchDirectory(managedDirectory);
    resolver.AddSearchDirectory(harmonyDirectory);
    using ModuleDefinition module = ModuleDefinition.ReadModule(modPath, new ReaderParameters { AssemblyResolver = resolver });
    using ModuleDefinition game = ModuleDefinition.ReadModule(Path.Combine(managedDirectory, "Assembly-CSharp.dll"),
        new ReaderParameters { AssemblyResolver = resolver });
    MethodDefinition xmlCopy = game.Types.Single(type => type.Name == "XmlFile").Methods.Single(method =>
        method.IsConstructor && method.Parameters.Count == 1 && method.Parameters[0].ParameterType.FullName == "XmlFile");
    Check(xmlCopy.Body.Instructions.Any(instruction => instruction.OpCode == Mono.Cecil.Cil.OpCodes.Newobj &&
        instruction.Operand is MethodReference method && method.DeclaringType.FullName == typeof(XDocument).FullName &&
        method.Parameters.Count == 1 && method.Parameters[0].ParameterType.FullName == typeof(XDocument).FullName),
        "The real XmlFile copy constructor must deep-copy its XDocument to preserve a host's shared UI XML.");
    MethodDefinition? localizedEntityName = game.Types.Single(type => type.Name == "Entity").Methods
        .SingleOrDefault(method => method.Name == "get_LocalizedEntityName");
    if (localizedEntityName != null)
        Check(localizedEntityName.IsPublic && localizedEntityName.IsVirtual && !localizedEntityName.IsStatic &&
            localizedEntityName.ReturnType.FullName == "System.String" && localizedEntityName.Parameters.Count == 0,
            "The cached entity-name delegate requires the native virtual string getter.");
    Check(game.Types.Single(type => type.FullName == "Constants").Fields.Any(field => field.Name == "cLayerTerrainCollision" &&
        field.IsPublic && field.HasConstant && Convert.ToInt32(field.Constant) == Constants.cLayerTerrainCollision),
        "The body fallback's inlined collision-layer index must match each game installation.");
    using ModuleDefinition ngui = ModuleDefinition.ReadModule(Path.Combine(managedDirectory, "NGUI.dll"));
    Check(module.Resources.OfType<EmbeddedResource>().Any(resource => resource.Name == "Waila.Localization.csv"),
        "The distributed assembly must retain its English catalogue independently of server localization data.");
    LocalizationChecks.VerifyCatalogue(gameDirectory,
        module.Resources.OfType<EmbeddedResource>().Single(resource => resource.Name == "Waila.Localization.csv").GetResourceData(), Check);
    MethodDefinition localizationPatch = game.Types.Single(type => type.Name == "Localization").Methods.Single(method => method.Name == "LoadPatchDictionaries");
    Check(localizationPatch.Body.Instructions.Any(instruction => instruction.Operand is string filename &&
        filename is "/Localization.txt" or "/Localization.csv"),
        "The universal package must cover each game's native localization filename.");
    MethodDefinition parseView = game.Types.Single(type => type.Name == "XUiView").Methods.Single(method => method.Name == "ParseAttributeViewAndController");
    Check(parseView.Body.Instructions.Any(instruction => instruction.Operand is FieldReference field &&
        field.DeclaringType.FullName == "XUiController" && field.Name == "CustomAttributes"),
        "Native XUi must preserve Waila's localization metadata without an additional controller or patch.");
    GenericInstanceType attributes = (GenericInstanceType)game.Types.Single(type => type.Name == "XUiController").Fields
        .Single(field => field.Name == "CustomAttributes").FieldType;
    Check(attributes.GenericArguments.Count == 2 && attributes.GenericArguments[0].FullName == "System.String" &&
        attributes.GenericArguments[1].FullName is "System.String" or "System.Object" &&
        attributes.Resolve().Methods.Any(method => method.IsPublic && method.Name == "TryGetValue" && method.ReturnType.FullName == "System.Boolean"),
        "The cached UI-attribute reader requires a native string-keyed dictionary with a public TryGetValue method.");
    TypeDefinition anchorSides = ngui.Types.Single(type => type.Name == "UIAnchor").NestedTypes.Single(type => type.Name == "Side");
    foreach (UIAnchor.Side side in new[] { UIAnchor.Side.TopLeft, UIAnchor.Side.BottomRight })
        Check(anchorSides.Fields.Any(field => field.Name == side.ToString() && field.HasConstant && Convert.ToInt32(field.Constant) == (int)side),
            "Native viewport-anchor indices must match across UI generations.");
    Check(game.Types.Single(type => type.Name == "Localization").Methods.Any(method => method.Name == "Get" &&
        method.IsPublic && method.IsStatic && method.ReturnType.FullName == "System.String" && method.Parameters.Count is 2 or 3 &&
        method.Parameters[0].ParameterType.FullName == "System.String" && method.Parameters[1].ParameterType.FullName == "System.Boolean" &&
        (method.Parameters.Count == 2 || method.Parameters[2].ParameterType.FullName == "System.String")),
        "Entity-name localization requires a supported cached two- or three-argument delegate.");
    Check(game.Types.Single(type => type.Name == "XUiFromXml").Methods.Any(method => method.Name == "Load" &&
        method.IsStatic && method.IsPublic && method.Parameters.Count == 1 && method.Parameters[0].ParameterType.FullName == "XmlFile"),
        "The Harmony UI-loading hook must exist with its expected signature.");
    MethodDefinition pauseOpen = game.Types.Single(type => type.Name == "XUiC_InGameMenuWindow").Methods.Single(method =>
        method.Name == "OnOpen" && !method.IsStatic && method.Parameters.Count == 0);
    Check(pauseOpen.IsPublic && pauseOpen.IsVirtual && pauseOpen.Body.Instructions.Any(instruction =>
        instruction.Operand is string name && name == "toolbelt") && pauseOpen.Body.Instructions.Any(instruction =>
        instruction.Operand is MethodReference method && method.DeclaringType.Name == "GUIWindowManager" && method.Name == "Close"),
        "The native pause prefix must run before the game's pause controller closes the real toolbelt HUD.");
    foreach ((string type, string field) in new[]
    {
        ("UIPanel", "widgets"), ("UIPanel", "drawCalls"), ("UIWidget", "panel"), ("UIWidget", "drawCall"), ("UIDrawCall", "mMesh")
    })
        Check(ngui.Types.Single(candidate => candidate.Name == type).Fields.Single(candidate => candidate.Name == field).IsNotSerialized,
            $"Native HUD snapshots must not clone NGUI's live render cache: {type}.{field}.");
    HashSet<string> runtimeAssemblies = new HashSet<string>(StringComparer.Ordinal)
    {
        "Assembly-CSharp", "UnityEngine.CoreModule", "UnityEngine.PhysicsModule", "UnityEngine.InputLegacyModule", "InControl", "NGUI", "LogLibrary", "0Harmony"
    };
    foreach (AssemblyNameReference reference in module.AssemblyReferences.Where(reference => runtimeAssemblies.Contains(reference.Name)))
    {
        AssemblyNameDefinition actual = resolver.Resolve(reference).Name;
        // Framework/Mono version binding is strict for strong names, not unsigned assemblies.
        // https://learn.microsoft.com/en-us/dotnet/framework/deployment/how-the-runtime-locates-assemblies
        Check(reference.Name == actual.Name && (reference.Culture ?? string.Empty) == (actual.Culture ?? string.Empty) &&
            reference.PublicKeyToken.SequenceEqual(actual.PublicKeyToken) &&
            (reference.PublicKeyToken.Length == 0 || reference.Version == actual.Version),
            $"Runtime assembly identity does not match {reference.FullName}: {actual.FullName}");
    }
    foreach (TypeReference reference in module.GetTypeReferences())
        if (reference.Scope is AssemblyNameReference scope && runtimeAssemblies.Contains(scope.Name))
            Check(reference.Resolve() != null, $"Missing runtime type: {reference.FullName}");
    foreach (TypeDefinition type in AllTypes(module.Types))
        foreach (MethodDefinition method in type.Methods.Where(method => method.HasBody))
            foreach (Mono.Cecil.Cil.Instruction instruction in method.Body.Instructions)
                // MethodSpec generic arguments are absent from the MemberRef table below.
                if (instruction.Operand is GenericInstanceMethod genericMethod)
                    foreach (TypeReference argument in genericMethod.GenericArguments)
                        CheckTypeRepresentation(argument);
    int members = 0;
    foreach (MemberReference member in module.GetMemberReferences())
    {
        if (member.DeclaringType.Scope is not AssemblyNameReference scope || !runtimeAssemblies.Contains(scope.Name))
            continue;

        switch (member)
        {
            case MethodReference method:
                CheckTypeRepresentation(method.ReturnType);
                foreach (ParameterDefinition parameter in method.Parameters)
                    CheckTypeRepresentation(parameter.ParameterType);
                MethodDefinition resolvedMethod = method.Resolve() ?? throw new MissingMethodException(method.FullName);
                Check(method.HasThis == resolvedMethod.HasThis, $"Runtime method static/instance mismatch: {method.FullName}");
                Check(resolvedMethod.IsPublic || resolvedMethod.IsFamily || resolvedMethod.IsFamilyOrAssembly,
                    $"Inaccessible runtime method: {method.FullName}");
                break;
            case FieldReference field:
                CheckTypeRepresentation(field.FieldType);
                FieldDefinition resolvedField = field.Resolve() ?? throw new MissingFieldException(field.FullName);
                Check(resolvedField.IsPublic || resolvedField.IsFamily || resolvedField.IsFamilyOrAssembly,
                    $"Inaccessible runtime field: {field.FullName}");
                break;
            default:
                throw new InvalidOperationException($"Unexpected runtime member: {member.FullName}");
        }
        members++;
    }

    bool modern = Directory.Exists(Path.Combine(gameDirectory, "Data/Config/XUi_InGame"));
    TypeDefinition uiController = game.Types.Single(type => type.Name == "XUiController");
    FieldDefinition? uiContextField = uiController.Fields.SingleOrDefault(field => field.Name == "xui");
    Check((uiContextField != null) == modern,
        "UI-generation detection must match the game's UI layout.");
    Check(uiContextField != null
        ? !uiContextField.IsStatic && !uiContextField.IsInitOnly && uiContextField.FieldType.FullName == "XUi"
        : uiController.Properties.Any(property => property.Name == "xui" && property.PropertyType.FullName == "XUi" &&
            property.SetMethod is { IsStatic: false }),
        "Isolated name bindings require a writable XUi context across the field/property API change.");
    if (!modern)
        Check(game.Types.Single(type => type.Name == "XUiView").Fields.Any(field =>
            field.Name == "rootNode" && field.FieldType.FullName == "UnityEngine.Transform"),
            "Legacy live anchor changes require the cached root transform.");
    else
    {
        foreach (string binding in new[] { "selected", "hovered" })
            Check(game.Types.Single(type => type.Name == "XUiC_SimpleButton").Properties.Any(property =>
                property.PropertyType.FullName == "System.Boolean" && property.GetMethod?.IsPublic == true &&
                property.CustomAttributes.Any(attribute => attribute.AttributeType.Name == "XuiXmlBindingAttribute" &&
                    (string?)attribute.ConstructorArguments[0].Value == binding)),
                $"Modern tab borders require SimpleButton's native boolean '{binding}' binding.");
        Check(game.Types.Single(type => type.Name == "XUiV_ImageBased").Properties.Any(property =>
            property.PropertyType.FullName == "System.Boolean" && property.SetMethod?.IsPublic == true &&
            property.CustomAttributes.Any(attribute => attribute.AttributeType.Name == "XuiXmlAttributeAttribute" &&
                (string?)attribute.ConstructorArguments[0].Value == "fillcenter")),
            "Modern button views must support the native fillcenter attribute used by selected and hovered tab borders.");
        MethodDefinition widgetVisibility = ngui.Types.Single(type => type.Name == "UIWidget").Methods.Single(method => method.Name == "get_isVisible");
        Check(widgetVisibility.Body.Instructions.Any(instruction => instruction.Operand is FieldReference field && field.Name == "finalAlpha") &&
            widgetVisibility.Body.Instructions.Any(instruction => instruction.OpCode == Mono.Cecil.Cil.OpCodes.Ldc_R4 &&
                instruction.Operand is float threshold && threshold == NativeUiChecks.MinimumWidgetAlpha),
            "Modern tab input visibility checks must match NGUI's native alpha threshold.");
    }
    string uiDirectory = Path.Combine(gameDirectory, "Data/Config", modern ? "XUi_InGame" : "XUi");
    foreach (string filename in new[] { "windows.xml", "xui.xml" })
    {
        XDocument document = XDocument.Load(Path.Combine(uiDirectory, filename));
        XElement[] nativeDisplays = document.Descendants("window").Where(window =>
            new[] { "windowTargetBar", "windowEntering", "windowCompass", "HUDLeftStatBars", "HUDRightStatBars", "toolTipPopups" }
                .Any(name => HudDefinition.HasName(window, name))).Select(window => new XElement(window)).ToArray();
        definition.Inject(document, "Waila.BlockHud, Waila", modern);
        SettingsUi.Inject(document, definition, "Waila.BlockHud, Waila", modern);
        foreach (XElement native in nativeDisplays)
            Check(document.Descendants("window").Any(window => XNode.DeepEquals(window, native)),
                $"Native target/boss bars, storm/area notices, compass and player stat displays must survive injection unchanged in {filename}.");
        Check(document.Descendants("window").Any(window => (string?)window.Attribute("name") == definition.WindowName),
            $"HUD was not added to {filename} in {gameDirectory}.");
        Check(document.Descendants("window").Any(window => (string?)window.Attribute("name") == SettingsUi.PanelWindowId),
            $"Settings were not added to {filename} in {gameDirectory}.");
        if (filename == "windows.xml")
        {
            NativeUiChecks.Run(document, definition, gameDirectory, modern, Check);
            XElement popup = nativeDisplays.Single(window => HudDefinition.HasName(window, "toolTipPopups"));
            XElement sample = document.Root!.Elements("window").Single(window => HudDefinition.HasName(window, SettingsHudPreview.NotificationId));
            XElement label = sample.Element("label")!;
            Check((string?)sample.Attribute("pos") == (string?)popup.Attribute("pos") &&
                (string?)sample.Attribute("anchor") == (string?)popup.Attribute("anchor") &&
                (string?)label.Attribute("font_size") == (string?)popup.Element("label")!.Attribute("font_size") &&
                (string?)label.Attribute("upper_case") == "true" && (string?)label.Attribute("effect") == "outline",
                "Notification samples must retain each installed vanilla version's exact native offset, anchor and text style.");
        }
    }

    string undeadLegacy = Path.Combine(gameDirectory, "Mods/UndeadLegacy/UndeadLegacy.dll");
    if (File.Exists(undeadLegacy))
    {
        XDocument overhaulUi = XDocument.Load(Path.Combine(gameDirectory, "Mods/UndeadLegacy/Config/XUi/windows.xml"));
        XElement pause = overhaulUi.Descendants("window").Single(window => HudDefinition.HasName(window, "ingameMenu"));
        XElement compass = overhaulUi.Descendants("window").Single(window => HudDefinition.HasName(window, "windowCompass"));
        XElement toolbelt = overhaulUi.Descendants("window").Single(window => HudDefinition.HasName(window, "windowToolbelt"));
        XElement stats = overhaulUi.Descendants("window").Single(window => HudDefinition.HasName(window, "windowHudLeft"));
        XElement notification = overhaulUi.Descendants("window").Single(window => HudDefinition.HasName(window, "windowToolbeltTooltip"));
        XDocument patchedWindows = new XDocument(new XElement("windows", new XElement(toolbelt), new XElement(stats),
            new XElement(pause), new XElement(compass), new XElement(notification)));
        definition.Inject(patchedWindows, "Waila.BlockHud, Waila", false);
        SettingsUi.Inject(patchedWindows, definition, "Waila.BlockHud, Waila", false);
        NativeTargetBarChecks.VerifyLayout(patchedWindows, Check);
        NativeUiChecks.Run(patchedWindows, definition, gameDirectory, false, Check);
        Check(patchedWindows.Descendants().Count(element => HudDefinition.HasName(element, SettingsUi.MenuButtonId)) == 1,
            "The settings button must also fit Undead Legacy's replacement pause menu.");
        using ModuleDefinition overhaul = ModuleDefinition.ReadModule(undeadLegacy);
        Check(overhaul.Types.Single(type => type.Name == "XUiC_ULM_InGameMenuWindow").Methods.Single(method => method.Name == "OnOpen")
            .Body.Instructions.Any(instruction => instruction.Operand is MethodReference method &&
                method.DeclaringType.Name == "XUiC_InGameMenuWindow" && method.Name == "OnOpen"),
            "UL's pause controller must call the native pause method so its real HUD is captured before being hidden.");
        Check(overhaul.Types.Single(type => type.Name == "ULM_Target").Fields.Any(field =>
            field.Name == "IsBlock" && field.IsPublic && field.IsStatic && field.FieldType.FullName == "System.Boolean"),
            "UL's cached block-target reader must be a public static boolean field.");
        TypeDefinition targetBar = overhaul.Types.Single(type => type.Name == "XUiC_ULM_TargetHealthBar");
        Check(targetBar.Fields.Any(field => field.Name == "target" && !field.IsStatic && !field.IsInitOnly && field.FieldType.FullName == "EntityAlive") &&
            targetBar.Methods.Any(method => method.IsConstructor && !method.IsStatic && method.IsPublic && method.Parameters.Count == 0),
            "UL's name-only controller requires a writable EntityAlive target and public parameterless constructor.");
        Check(targetBar.BaseType.FullName == "XUiController" && targetBar.Methods.Any(method => method.Name == "GetBindingValueInternal" &&
            method.IsPublic && !method.IsStatic && method.ReturnType.FullName == "System.Boolean" && method.Parameters.Count == 2 &&
            method.Parameters[0].ParameterType.FullName == "System.String&" && method.Parameters[1].ParameterType.FullName == "System.String"),
            "UL's native bar must expose the visibility binding hook with its expected signature.");
        Check(overhaul.Types.Single(type => type.Name == "ULM_Blocks").Methods.Any(method =>
            method.Name == "GetLocalizedBlockInteractName" && method.IsPublic && method.IsStatic &&
            method.ReturnType.FullName == "System.String" && method.Parameters.Count == 1 &&
            method.Parameters[0].ParameterType.FullName == "Block"), "Undead Legacy's name helper must match the cached delegate.");
        string ekoNames = Path.Combine(gameDirectory, "Mods/Eko_FamiliarFoes_UL/EkoZombieNames_UL.dll");
        if (File.Exists(ekoNames))
            EntityNameChecks.VerifyEko(ekoNames, definition, Check);
    }

    Console.WriteLine($"API compatible: {gameDirectory} ({members} runtime members, local XUi injection verified).");

    void CheckTypeRepresentation(TypeReference signatureType)
    {
        // Class/value-type markers are encoded in signatures, not in the TypeRef table.
        TypeReference reference = signatureType.GetElementType();
        if (reference is GenericParameter)
            return;
        if (signatureType is GenericInstanceType genericType)
            foreach (TypeReference argument in genericType.GenericArguments)
                CheckTypeRepresentation(argument);
        if (reference.Scope is not AssemblyNameReference scope || !runtimeAssemblies.Contains(scope.Name))
            return;

        TypeDefinition resolved = reference.Resolve() ?? throw new TypeLoadException(reference.FullName);
        Check(reference.IsValueType == resolved.IsValueType,
            $"Runtime class/struct representation changed: {reference.FullName}");
    }
}

IEnumerable<TypeDefinition> AllTypes(IEnumerable<TypeDefinition> types)
{
    foreach (TypeDefinition type in types)
    {
        yield return type;
        foreach (TypeDefinition nested in AllTypes(type.NestedTypes))
            yield return nested;
    }
}
