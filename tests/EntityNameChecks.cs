using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Waila;
using HudFixture = HudBehaviorChecks.HudFixture;

internal static class EntityNameChecks
{
    internal delegate void NamePostfix(object instance, ref string value, string bindingName, ref bool result);

    public static void Run(HudDefinition definition, Action<bool, string> check)
    {
        CheckAssignedNames(definition, check);
        CheckBinding(definition, check);
        CheckBindingFailures(definition, check);
        CheckProviderSelection(check);
        CheckSteadyPolling(definition, check);
        CheckHiddenNames(definition, check);
        CheckHiddenPlayerNames(definition, check);
    }

    public static void VerifyEko(string assemblyPath, HudDefinition definition, Action<bool, string> check)
    {
        Type provider = Assembly.LoadFrom(assemblyPath).GetType("EkoZombieNamesUL", throwOnError: true)!;
        FieldInfo names = provider.GetField("supporterNames", BindingFlags.Static | BindingFlags.NonPublic)!;
        FieldInfo nextCheck = provider.GetField("nextFileCheckUtc", BindingFlags.Static | BindingFlags.NonPublic)!;
        object? originalNames = names.GetValue(null);
        object? originalNextCheck = nextCheck.GetValue(null);
        try
        {
            // Keep the real mod's file loading and game initialization out of the headless test.
            List<string> supporters = new List<string> { "Chosen by Eko" };
            names.SetValue(null, supporters);
            nextCheck.SetValue(null, DateTime.MaxValue);
            XUiC_ULM_TargetHealthBar.Postfix = (NamePostfix)provider.GetMethod("TargetBarNamePostfix", BindingFlags.Static | BindingFlags.NonPublic)!
                .CreateDelegate(typeof(NamePostfix));
            using HudFixture fixture = new HudFixture(definition);
            EntityZombie zombie = new ModdedZombie { EntityName = nameof(EntityZombie) };
            XUiC_ULM_TargetHealthBar native = new XUiC_ULM_TargetHealthBar { WindowGroup = fixture.Hud.WindowGroup, CurrentTarget = zombie };
            string nativeName = string.Empty;
            check(native.GetBindingValue(ref nativeName, "name") && nativeName == "Chosen by Eko", "The installed Eko postfix names the fake native widget's creature.");
            supporters[0] = "New Eko name";
            ModApi.NamedEntities = new TargetNameBinding(typeof(XUiC_ULM_TargetHealthBar), "target", useAssignedFallback: true);
            fixture.Focus(zombie);
            fixture.Poll();
            check(fixture.Name.Text == nativeName && zombie.EntityName == nameof(EntityZombie),
                "Waila reads the installed Eko mod's existing per-creature choice without rerolling it or changing EntityName.");
            zombie.EntityName = "Assigned by another mod";
            fixture.Poll();
            check(fixture.Name.Text == nativeName && zombie.EntityName == "Assigned by another mod",
                "Eko's actual UI name takes precedence over an existing instance name without changing that instance name.");
            fixture.Focus(new EntityAnimal { EntityName = nameof(EntityAnimal) });
            fixture.Poll();
            check(fixture.Name.Text == "New Eko name", "The installed Eko mod can assign an animal's name through Waila's binding context.");
            fixture.Focus(zombie);
            fixture.Poll();
            check(fixture.Name.Text == nativeName && native.CurrentTarget == zombie && ModApi.Failures.Count == 0,
                "Eko's cached name survives target switching while the live native controller is unchanged.");
            supporters.Clear();
            fixture.Poll();
            check(fixture.Name.Text == zombie.EntityName, "An empty Eko name list restores the assigned-name fallback when its binding returns UL's ordinary class label.");
        }
        finally
        {
            XUiC_ULM_TargetHealthBar.Postfix = null;
            names.SetValue(null, originalNames);
            nextCheck.SetValue(null, originalNextCheck);
        }
        Console.WriteLine("Installed Eko name provider verified with its actual postfix and per-entity cache.");
    }

    private static void CheckAssignedNames(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        foreach (EntityAlive entity in new EntityAlive[] { new ModdedZombie(), new EntityAnimal() })
        {
            entity.entityClass = 42;
            fixture.Focus(entity);
            foreach (string rawName in new[] { entity.GetType().Name, entity.GetType().FullName!, entity.GetType().BaseType!.Name, nameof(EntityAlive), "entity42", "", "  " })
            {
                entity.EntityName = rawName;
                fixture.Poll();
                check(fixture.Name.Text == "Localized entity42", "Internal creature names retain the localized entity-class label.");
            }
            entity.EntityName = "Apasz [Boss]";
            fixture.Poll();
            check(fixture.Name.Text == entity.EntityName, "Assigned zombie and animal names are displayed literally without localization.");
            int writes = fixture.Name.Writes;
            fixture.Poll();
            check(fixture.Name.Writes == writes, "An unchanged assigned name does not rewrite its label.");
            entity.EntityName = "New name";
            fixture.Poll();
            check(fixture.Name.Text == "New name", "Assigned names refresh while the same creature remains targeted.");
            entity.EntityName = "entity42";
            fixture.Poll();
            check(fixture.Name.Text == "Localized entity42", "Clearing an assigned name restores the class label.");
            entity.EntityName = null!;
            fixture.Poll();
            check(fixture.Name.Text == "Localized entity42", "A missing instance name retains the localized class label.");
        }
        foreach (EntityAlive entity in new EntityAlive[] { new EntityNPC(), new EntityPlayer(), new EntityDrone(), new EntityTurret(), new EntityVehicle() })
            check(EntityNames.AssignedName(entity, "Assigned name") == null, "Other entity groups retain their existing native naming rules.");

        fixture.Focus(new EntityZombie { EntityName = "First" });
        fixture.Poll();
        fixture.Focus(new EntityZombie { EntityName = "Second" });
        fixture.Poll();
        check(fixture.Name.Text == "Second", "Assigned names belong to each creature, not its class.");
    }

    private static void CheckBinding(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        EntityZombie first = new EntityZombie { EntityName = nameof(EntityZombie), entityClass = 42 };
        EntityAnimal second = new EntityAnimal { EntityName = nameof(EntityAnimal) };
        TestNameController live = new TestNameController { WindowGroup = fixture.Hud.WindowGroup, Target = second };
        TargetNameBinding binding = CreateBinding(useAssignedFallback: true);
        TestNameController context = TestNameController.LastCreated;
        ModApi.NamedEntities = binding;
        context.Names.Add(first, new NameHolder("Eko name"));
        context.Names.Add(second, new NameHolder("Animal name"));
        fixture.Focus(first);
        fixture.Poll();
        check(fixture.Name.Text == "Eko name" && first.EntityName == nameof(EntityZombie),
            "UI-only names are read without changing the creature's EntityName.");
        check(context.SawOwner && context.Target == null && context.WindowGroup == null && context.xui == null,
            "The name provider receives both owning UI contexts only during its binding and releases them and the entity afterwards.");
        check(live.Target == second && live.WindowGroup == fixture.Hud.WindowGroup && live.Reads == 0,
            "Reading a name does not alter the live widget's target, UI or bindings.");
        check(context.LifecycleCalls == 0, "Name-only controllers never initialize, update or open a UI.");
        int writes = fixture.Name.Writes;
        fixture.Poll();
        check(context.Reads == 2 && fixture.Name.Writes == writes, "Provider names are polled without rewriting unchanged labels.");
        context.Names.GetValue(first, _ => throw new InvalidOperationException()).Name = "Renamed by mod";
        fixture.Poll();
        check(fixture.Name.Text == "Renamed by mod", "A UI-only rename invalidates the label even when EntityName is unchanged.");
        int reads = context.Reads;
        fixture.Hud.WindowGroup.playerUI = new LocalPlayerUI { entityPlayer = fixture.Player, xui = new XUi() };
        fixture.Hud.Update(0f);
        check(context.Reads == reads + 1 && context.SawOwner && context.xui == null && fixture.Name.Text == "Renamed by mod",
            "Replacing the player UI immediately polls the name binding with the new XUi context and releases it afterwards.");
        fixture.Focus(second);
        fixture.Poll();
        check(fixture.Name.Text == "Animal name", "Switching creatures reads the provider's independent name.");
        fixture.Focus(first);
        fixture.Poll();
        check(fixture.Name.Text == "Renamed by mod", "Reacquiring a creature reuses the provider's chosen name.");
        first.EntityName = "Assigned name";
        fixture.Poll();
        check(fixture.Name.Text == "Renamed by mod", "A UI naming mod takes precedence over a raw instance name, matching the native widget.");
        context.Names.GetValue(first, _ => throw new InvalidOperationException()).Name = "Localized entity42";
        fixture.Poll();
        check(fixture.Name.Text == "Assigned name", "UL's ordinary class label still falls back to a directly assigned creature name.");
        ModApi.NamedEntities = CreateBinding(useAssignedFallback: false);
        context = TestNameController.LastCreated;
        context.Names.Add(first, new NameHolder("Filtered display name"));
        fixture.Poll();
        check(fixture.Name.Text == "Filtered display name", "A REBIRTH-style provider's display rules take precedence over its raw assigned name.");

        foreach (string name in new[] { "", "   " })
        {
            context.Names.GetValue(first, _ => throw new InvalidOperationException()).Name = name;
            fixture.Poll();
            check(fixture.Name.Text == "Assigned name", "Empty provider names use the normal entity-name fallback.");
        }
        context.ReturnsName = false;
        fixture.Poll();
        check(fixture.Name.Text == "Assigned name", "Unhandled name bindings use the normal entity-name fallback.");
        reads = context.Reads;
        fixture.Focus(new EntityPlayer { PlayerDisplayName = "Player" });
        fixture.Poll();
        fixture.Focus(new BlockValue(fixture.Block));
        fixture.Poll();
        check(context.Reads == reads && fixture.Name.Text == "Stone", "Player and block names do not invoke a creature-name provider.");

        WeakReference unloaded = FocusAndUnload(fixture);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        check(!unloaded.IsAlive, "A name provider and hidden HUD do not retain an unloaded creature.");
    }

    private static void CheckBindingFailures(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        foreach (bool useAssignedFallback in new[] { false, true })
        {
            ModApi.Failures.Clear();
            ModApi.NamedEntities = CreateBinding(useAssignedFallback);
            TestNameController context = TestNameController.LastCreated;
            context.ThrowOnRead = true;
            fixture.Focus(new EntityZombie { EntityName = "Safe fallback" });
            fixture.Poll();
            fixture.Poll();
            check(fixture.Content.IsVisible && fixture.Name.Text == "Safe fallback" && ModApi.Failures.Count == 1 && context.Reads == 1,
                "A failed optional name provider logs once and leaves the HUD working with normal names.");
            check(context.Target == null && context.WindowGroup == null && context.xui == null,
                "A failing name binding also releases its entity and both UI contexts.");
        }
        foreach ((Type type, string field, Type exceptionType) in new[]
        {
            (typeof(string), "target", typeof(ArgumentException)),
            (typeof(TestNameController), "missing", typeof(MissingFieldException)),
            (typeof(InvalidNameController), nameof(InvalidNameController.WrongType), typeof(InvalidOperationException)),
            (typeof(InvalidNameController), nameof(InvalidNameController.ReadOnly), typeof(InvalidOperationException))
        })
        {
            Exception? failure = null;
            try { _ = new TargetNameBinding(type, field, false); }
            catch (Exception exception) { failure = exception; }
            check(failure?.GetType() == exceptionType, "Unsupported provider contracts fail explicitly during setup.");
        }
    }

    private static void CheckProviderSelection(Action<bool, string> check)
    {
        string assembly = typeof(EntityNameChecks).Assembly.GetName().Name!;
        XDocument document = XDocument.Parse("<windows><window name='windowTargetBar' controller='TargetBar'/></windows>");
        check(EntityNames.ResolveBinding(document) == null, "A vanilla target bar requires no mod-specific provider.");
        XElement window = document.Root!.Element("window")!;
        window.SetAttributeValue("controller", "TargetBarPatrons , " + assembly);
        check(EntityNames.ResolveBinding(document) != null, "The active REBIRTH controller is resolved with assembly qualification and optional whitespace.");
        window.SetAttributeValue("controller", "AnotherController");
        document.Root.Add(new XElement("rect", new XAttribute("controller", "ULM_TargetHealthBar, " + assembly)));
        check(EntityNames.ResolveBinding(document) != null, "UL's nested native target controller supplies a name binding.");
        int failures = ModApi.Failures.Count;
        window.SetAttributeValue("controller", "TargetBarPatrons, MissingWailaTestAssembly");
        check(EntityNames.ResolveBinding(document) == null && ModApi.Failures.Count == failures + 1,
            "An unavailable active provider reports its setup failure and preserves normal names.");
        ModApi.Failures.Clear();
    }

    private static void CheckSteadyPolling(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        EntityZombie entity = new EntityZombie { EntityName = "Assigned name" };
        fixture.Focus(entity);
        TargetNameBinding provider = CreateBinding(useAssignedFallback: false);
        TestNameController.LastCreated.Names.Add(entity, new NameHolder("Provider name"));
        TargetNameBinding fallback = CreateBinding(useAssignedFallback: true);
        TestNameController.LastCreated.Names.Add(entity, new NameHolder("Localized entity0"));
        foreach (TargetNameBinding? binding in new[] { null, provider, fallback })
        {
            ModApi.NamedEntities = binding;
            for (int index = 0; index < 128; index++)
                fixture.Poll();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int index = 0; index < 1000; index++)
                fixture.Poll();
            check(GC.GetAllocatedBytesForCurrentThread() == before,
                "Steady assigned-name and provider-name polling, including UL's assigned-name fallback, adds no allocations in Waila's headless path.");
        }
    }

    private static void CheckHiddenNames(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        EntityZombie entity = new EntityZombie();
        ModApi.NamedEntities = CreateBinding(useAssignedFallback: false);
        TestNameController context = TestNameController.LastCreated;
        NameHolder name = new NameHolder("Original provider name");
        context.Names.Add(entity, name);
        fixture.Focus(entity);
        fixture.Poll();
        int reads = context.Reads;
        ModApi.Preferences!.Update(definition.Defaults.With(showTargetName: false));
        fixture.Hud.Update(0f);
        for (int index = 0; index < 10; index++)
            fixture.Poll();
        check(!fixture.Name.IsVisible && context.Reads == reads,
            "Disabling target names avoids optional name-provider calls even while the target keeps polling.");
        name.Name = "Renamed while hidden";
        ModApi.Preferences.Update(definition.Defaults);
        fixture.Hud.Update(0f);
        check(fixture.Name.IsVisible && fixture.Name.Text == name.Name && context.Reads == reads + 1,
            "Re-enabling names immediately fetches the current provider name without relying on the hidden cache.");
        ModApi.Preferences.Update(definition.Defaults.With(showTargetName: false));
        fixture.Focus(new BlockValue(fixture.Block));
        reads = fixture.NameReads;
        fixture.Hud.Update(0f);
        check(fixture.NameReads == reads && fixture.Health.IsVisible && fixture.Bar.IsVisible,
            "Hidden block names skip localization without disabling HP display.");
        fixture.Focus(new EntityAnimal());
        ModApi.NamedEntities = null;
        reads = fixture.EntityNameReads;
        fixture.Poll();
        check(fixture.EntityNameReads == reads && fixture.Hud.HasEntityTarget && ModApi.Failures.Count == 0,
            "Hidden entity names skip the normal name resolver while still tracking entity targets for effects.");
        fixture.Focus(new BlockValue(fixture.Block));
        fixture.Poll();
        check(!fixture.Hud.HasEntityTarget && fixture.NameReads == 0,
            "Switching from an entity to a block with identical HP clears the entity target even with names disabled.");
    }

    private static TargetNameBinding CreateBinding(bool useAssignedFallback) =>
        new TargetNameBinding(typeof(TestNameController), "<Target>k__BackingField", useAssignedFallback);

    private static void CheckHiddenPlayerNames(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        EntityPlayer target = new EntityPlayer { PlayerDisplayName = "Before" };
        fixture.Focus(target);
        ModApi.Preferences!.Update(definition.Defaults.With(showTargetName: false));
        fixture.Poll();
        target.PlayerDisplayName = "After";
        fixture.Poll();
        check(target.DisplayNameReads == 0 && fixture.Health.Text == "100 / 100" && fixture.Hud.HasEntityTarget,
            "Hidden player names skip the native persistent-name getter while health and entity targeting continue.");
        ModApi.Preferences.Update(definition.Defaults);
        fixture.Hud.Update(0f);
        check(target.DisplayNameReads == 1 && fixture.Name.Text == "After",
            "Re-enabling player names immediately reads the current replicated display name once.");
        int writes = fixture.Name.Writes;
        fixture.Focus(new EntityPlayer { PlayerDisplayName = "After" });
        fixture.Poll();
        check(fixture.Name.Writes == writes, "Switching players with identical labels does not rewrite native text.");
        ModApi.Preferences.Update(definition.Defaults.With(maxDistance: 7f));
        fixture.Hud.Update(0f);
        check(fixture.Name.Writes == writes, "Unrelated settings changes do not rewrite unchanged native text.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference FocusAndUnload(HudFixture fixture)
    {
        EntityZombie entity = new EntityZombie { EntityName = nameof(EntityZombie) };
        fixture.Focus(entity);
        fixture.Poll();
        entity.Unloading = true;
        fixture.Poll();
        fixture.Player.HitInfo = null;
        return new WeakReference(entity);
    }

    private sealed class ModdedZombie : EntityZombie { }

    internal sealed class NameHolder
    {
        public NameHolder(string name) => Name = name;
        public string Name { get; set; }
    }

    public sealed class TestNameController : XUiController
    {
        public static TestNameController LastCreated { get; private set; } = null!;
        public TestNameController() => LastCreated = this;
        public EntityAlive? Target { get; set; }
        internal ConditionalWeakTable<EntityAlive, NameHolder> Names { get; } = new ConditionalWeakTable<EntityAlive, NameHolder>();
        public bool ReturnsName { get; set; } = true;
        public bool ThrowOnRead { get; set; }
        public bool SawOwner { get; private set; }
        public int Reads { get; private set; }
        public int LifecycleCalls { get; private set; }
        public override void Init() => LifecycleCalls++;
        public override void Update(float deltaTime) => LifecycleCalls++;
        public override void OnOpen() => LifecycleCalls++;
        public override bool GetBindingValueInternal(ref string value, string name)
        {
            Reads++;
            SawOwner = WindowGroup?.playerUI != null && ReferenceEquals(xui, WindowGroup.playerUI.xui);
            if (ThrowOnRead)
                throw new InvalidOperationException("Provider failure");
            if (!ReturnsName || name != "name" || Target == null || !Names.TryGetValue(Target, out NameHolder? holder))
                return false;
            value = holder.Name;
            return true;
        }
    }

    public sealed class InvalidNameController : XUiController
    {
        public readonly EntityAlive ReadOnly = new EntityAlive();
        public string WrongType = string.Empty;
    }
}

public sealed class XUiC_TargetBarPatrons : XUiController
{
    public EntityAlive? Target { get; set; }
}

public sealed class XUiC_ULM_TargetHealthBar : XUiController
{
    private EntityAlive? target = null;
    internal static EntityNameChecks.NamePostfix? Postfix { get; set; }
    public EntityAlive? CurrentTarget { get => target; set => target = value; }
    public override bool GetBindingValueInternal(ref string value, string name)
    {
        value = target == null ? string.Empty : Localization.Get(EntityClass.GetEntityClassName(target.entityClass), false);
        bool result = name == "name";
        Postfix?.Invoke(this, ref value, name, ref result);
        return result;
    }
}
