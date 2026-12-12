using System;
using System.IO;
using UnityEngine;
using Waila;

internal static class HudBehaviorChecks
{
    public static void Run(HudDefinition defaults, HudDefinition hiddenHealth, HudDefinition noTerrain, Action<bool, string> check)
    {
        CheckBlockNames(defaults, check);
        using (HudFixture fixture = new HudFixture(defaults))
        {
            fixture.Poll();
            check(fixture.Content.IsVisible && fixture.Name.Text == "Stone" && fixture.Health.Text == "100 / 100" && fixture.Fill.Fill == 1f,
                "The first update shows an intact block without waiting for the polling interval.");
            int reads = fixture.World.Reads;
            fixture.Hud.Update(0f);
            check(fixture.World.Reads == reads, "Intermediate frames do not read the world.");
            int writes = fixture.Health.Writes;
            fixture.Poll();
            check(fixture.NameReads == 1 && fixture.Health.Writes == writes, "Unchanged targets do not resolve names or rewrite health text.");

            fixture.World.SetBlock(fixture.Position, new BlockValue(fixture.Block, 25));
            fixture.Poll();
            check(fixture.Health.Text == "75 / 100" && fixture.Fill.Fill == 0.75f && fixture.NameReads == 1,
                "Damage is read from the live world even when the aim snapshot is unchanged.");
            fixture.World.SetBlock(fixture.Position, new BlockValue(fixture.Block));
            fixture.Poll();
            check(fixture.Health.Text == "100 / 100", "Repairs refresh durability.");
            fixture.Block.Maximum = 200;
            fixture.Poll();
            check(fixture.Health.Text == "200 / 200", "A changed maximum refreshes durability for the same block type.");

            fixture.Player.HitInfo!.bHitValid = false;
            fixture.Poll();
            check(!fixture.Content.IsVisible, "Losing the target hides the content.");
            fixture.Player.HitInfo.bHitValid = true;
            fixture.Poll();
            check(fixture.Content.IsVisible && fixture.NameReads == 1, "Reacquiring an unchanged target restores the cached display.");

            fixture.Ui.windowManager.ModalOpen = true;
            fixture.Hud.Update(0f);
            check(!fixture.Content.IsVisible, "A modal window hides the HUD before the next polling interval.");
            fixture.Ui.windowManager.ModalOpen = false;
            fixture.Hud.Update(0f);
            check(fixture.Content.IsVisible, "Closing a modal window polls immediately.");
            fixture.Ui.windowManager.HudEnabled = false;
            fixture.Hud.Update(0f);
            check(!fixture.Content.IsVisible, "The native HUD toggle hides Waila.");
            fixture.Ui.windowManager.HudEnabled = true;
            fixture.Player.Alive = false;
            fixture.Poll();
            check(!fixture.Content.IsVisible, "Dead players do not see block information.");
            fixture.Player.Alive = true;
            fixture.Hud.Update(0f);
            check(fixture.Content.IsVisible, "Respawning restores block information immediately.");

            fixture.Block.Name = "Localized Stone";
            Localization.SelectLanguage("de");
            fixture.Poll();
            check(fixture.Name.Text == "Localized Stone" && fixture.NameReads == 2, "Language selection invalidates Waila's name cache.");

            fixture.Block.Maximum = 0;
            fixture.Poll();
            check(!fixture.Health.IsVisible && !fixture.Bar.IsVisible && fixture.Content.IsVisible,
                "Zero maximum durability shows only the name.");
            fixture.Hud.OnClose();
            reads = fixture.World.Reads;
            fixture.Poll();
            check(fixture.World.Reads == reads && !fixture.Content.IsVisible,
                "A closed HUD does not poll the world or restore its hidden content.");
            fixture.Hud.OnOpen();
            fixture.Hud.Update(0f);
            check(!fixture.Health.IsVisible && !fixture.Bar.IsVisible, "Reopening the UI preserves name-only blocks.");

            fixture.World.ReadFailure = new InvalidOperationException("World read failed.");
            fixture.Poll();
            fixture.Poll();
            check(!fixture.Content.IsVisible && ModApi.Failures.Count == 1,
                "Unexpected failures hide the HUD and log once per instance.");
        }
        check(Localization.Subscribers == 0, "Destroyed HUDs unsubscribe from localization events.");

        using (HudFixture fixture = new HudFixture(hiddenHealth))
        {
            fixture.Poll();
            check(fixture.Content.IsVisible && !fixture.Health.IsVisible && !fixture.Bar.IsVisible,
                "Health display flags are respected by a new HUD after another instance fails.");
            fixture.Hud.OnClose();
            fixture.Hud.OnOpen();
            fixture.Hud.Update(0f);
            check(!fixture.Health.IsVisible && !fixture.Bar.IsVisible, "Reopening the UI reapplies disabled health display flags.");
        }

        using (HudFixture fixture = new HudFixture(defaults))
        {
            WorldRayHitInfo hit = fixture.Player.HitInfo!;
            foreach (float distance in new[] { -1f, float.NaN, float.PositiveInfinity, defaults.Defaults.MaxDistance * defaults.Defaults.MaxDistance + 1f })
            {
                hit.hit.distanceSq = distance;
                check(!TargetReader.TryRead(fixture.Player, defaults.Defaults, out _), "Invalid and out-of-range distances are ignored.");
            }
            check(fixture.World.Reads == 0, "Rejected aim results perform no world reads.");
            hit.hit.distanceSq = defaults.Defaults.MaxDistance * defaults.Defaults.MaxDistance;
            check(TargetReader.TryRead(fixture.Player, defaults.Defaults, out _), "The configured distance limit is inclusive.");
            hit.tag = "E_BP_Head";
            check(!TargetReader.TryRead(fixture.Player, defaults.Defaults, out _), "An entity hit without a transform is excluded.");
            hit.tag = "B_Mesh";
            fixture.World.SetBlock(fixture.Position, new BlockValue(new Block(2, "Replacement", 100)));
            check(!TargetReader.TryRead(fixture.Player, defaults.Defaults, out _), "A stale hit cannot display a replacement block.");

            Block terrain = new Block(3, "Terrain", 500, terrain: true);
            fixture.Focus(new BlockValue(terrain));
            check(TargetReader.TryRead(fixture.Player, defaults.Defaults, out _) && !TargetReader.TryRead(fixture.Player, noTerrain.Defaults, out _),
                "Terrain filtering follows configuration.");

            fixture.Block.multiBlockPos.ParentPosition = new Vector3i(1, 0, 0);
            fixture.Focus(new BlockValue(fixture.Block, child: true));
            check(!TargetReader.TryRead(fixture.Player, defaults.Defaults, out _), "An unloaded or missing multiblock parent is ignored.");
            fixture.World.SetBlock(fixture.Block.multiBlockPos.ParentPosition, new BlockValue(new Block(2, "Unrelated parent", 100)));
            check(!TargetReader.TryRead(fixture.Player, defaults.Defaults, out _), "A multiblock child cannot display an unrelated parent block.");
            fixture.World.SetBlock(fixture.Block.multiBlockPos.ParentPosition, new BlockValue(fixture.Block, 60));
            check(TargetReader.TryRead(fixture.Player, defaults.Defaults, out TargetSnapshot parent) && parent.Health.Current == 40 && ReferenceEquals(parent.Block, fixture.Block),
                "Multiblock targets use the parent's durability.");

            fixture.Focus(default);
            check(!TargetReader.TryRead(fixture.Player, defaults.Defaults, out _), "Air is excluded.");
            fixture.Player.HitInfo = null;
            check(!TargetReader.TryRead(fixture.Player, defaults.Defaults, out _), "A missing aim result is ignored.");
            fixture.Player.world = null;
            check(!TargetReader.TryRead(fixture.Player, defaults.Defaults, out _), "An unavailable world is ignored.");
        }
    }

    private static void CheckBlockNames(HudDefinition definition, Action<bool, string> check)
    {
        foreach ((string source, string expected) in new[]
        {
            ("= Construction Shipping Crate = Random Helper", "Construction Shipping Crate"),
            ("= Baustelle, Versandkiste = Zufälliger Helfer", "Baustelle, Versandkiste"),
            ("= 建築貨物クレート = ランダムヘルパー", "建築貨物クレート"),
            ("＝キングサイズベッド＝ランダムヘルパー", "キングサイズベッド"),
            ("= Quest Loot = No PH = Random Helper", "Quest Loot = No PH"),
            ("Sealed Shipping Crate", "Sealed Shipping Crate"),
            ("Construction Site Box", "Construction Site Box"),
            ("Door (Lockpicked)", "Door (Lockpicked)"),
            ("Crate = Supplies", "Crate = Supplies"),
            ("=", "="), ("= Crate", "= Crate"), ("= Crate =", "= Crate ="), ("=  = Helper", "=  = Helper"), ("", "")
        })
        {
            using HudFixture fixture = new HudFixture(definition);
            fixture.Block.Name = source;
            fixture.Poll();
            check(fixture.Name.Text == expected && fixture.Block.Name == source && fixture.Health.Text == "100 / 100",
                "Block labels remove localized editor wrappers while preserving ordinary names, qualifiers, durability and block data.");
            if (source == expected)
                check(ReferenceEquals(fixture.Name.Text, source), "Ordinary and malformed block names reuse the original string.");
        }
        using HudFixture cached = new HudFixture(definition);
        cached.Block.Name = "= Construction Shipping Crate = Random Helper";
        for (int index = 0; index < 128; index++)
            cached.Poll();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int index = 0; index < 1000; index++)
            cached.Poll();
        check(GC.GetAllocatedBytesForCurrentThread() == before && cached.NameReads == 1,
            "Cleaned helper names are cached without per-poll name reads or allocations.");
        cached.Block.Name = "= Baustelle, Versandkiste = Zufälliger Helfer";
        Localization.SelectLanguage("de");
        cached.Poll();
        check(cached.Name.Text == "Baustelle, Versandkiste" && cached.NameReads == 2,
            "Language changes refresh cleaned block names through the existing native name provider.");
        const string playerName = "= Builder = Random Helper";
        cached.Focus(new EntityPlayer { PlayerDisplayName = playerName });
        cached.Poll();
        check(cached.Name.Text == playerName, "Editor-label cleanup never changes player names.");
    }

    internal sealed class HudFixture : IDisposable
    {
        private readonly HudDefinition definition;
        public BlockHud Hud { get; }
        public World World { get; } = new World();
        public EntityPlayerLocal Player { get; } = new EntityPlayerLocal();
        public LocalPlayerUI Ui { get; } = new LocalPlayerUI { xui = new XUi() };
        public Block Block { get; } = new Block(1, "Stone", 100);
        public Vector3i Position { get; } = new Vector3i(0, 0, 0);
        public XUiView Content { get; }
        public XUiV_Label Name { get; }
        public XUiV_Label Health { get; }
        public XUiView Bar { get; }
        public XUiV_Sprite Fill { get; }
        public XUiV_Sprite Background { get; }
        public int NameReads { get; private set; }
        public int EntityNameReads { get; private set; }

        public HudFixture(HudDefinition definition, Color? nameColour = null, Color? healthColour = null, Color? fillColour = null)
        {
            UnityEngine.Physics.Reset();
            Origin.position = default;
            this.definition = definition;
            ModApi.Definition = definition;
            ModApi.NamedEntities = null;
            ModApi.Preferences = new SettingsStore(Path.Combine(Path.GetTempPath(), "waila-tests", Guid.NewGuid().ToString("N"), "Settings.xml"), definition.Defaults);
            ModApi.Failures.Clear();
            ModApi.BlockName = block => { NameReads++; return block.Name; };
            Func<EntityAlive, string> entityName = EntityNames.Resolve();
            ModApi.EntityName = entity => { EntityNameReads++; return entityName(entity); };
            Player.world = World;
            Player.HitInfo = new WorldRayHitInfo();
            Ui.entityPlayer = Player;
            XUiWindowGroup group = new XUiWindowGroup { playerUI = Ui };
            group.Controller.WindowGroup = group;
            Hud = (BlockHud)TestUi.CreateController(definition.CreateWindow("Waila.BlockHud, Waila", false));
            group.Controller.AddController(definition.WindowName, Hud);
            Content = Hud.RequiredView<XUiView>(HudDefinition.ContentId);
            Background = Hud.RequiredView<XUiV_Sprite>(HudDefinition.FrameId);
            Name = Hud.RequiredView<XUiV_Label>(HudDefinition.NameId);
            Health = Hud.RequiredView<XUiV_Label>(HudDefinition.HealthId);
            Bar = Hud.RequiredView<XUiView>(HudDefinition.BarId);
            Fill = Hud.RequiredView<XUiV_Sprite>(HudDefinition.FillId);
            if (nameColour.HasValue)
                Name.Color = nameColour.Value;
            if (healthColour.HasValue)
                Health.Color = healthColour.Value;
            if (fillColour.HasValue)
                Fill.Color = fillColour.Value;
            Focus(new BlockValue(Block));
            Hud.Init();
            Hud.OnOpen();
        }

        public void Poll() => Hud.Update(definition.Defaults.UpdateInterval);

        public void Focus(BlockValue value)
        {
            World.SetBlock(Position, value);
            WorldRayHitInfo hit = Player.HitInfo ??= new WorldRayHitInfo();
            hit.bHitValid = true;
            hit.tag = "B_Mesh";
            hit.transform = null;
            hit.hit.blockValue = value;
            hit.hit.blockPos = Position;
        }

        public void Focus(Entity entity, string tag = "E_BP_Head")
        {
            entity.world = World;
            UnityEngine.Transform transform = new UnityEngine.Transform();
            transform.AddComponent(entity);
            Player.HitInfo = new WorldRayHitInfo { tag = tag, transform = transform };
        }

        public void Dispose()
        {
            UnityEngine.Physics.Reset();
            Origin.position = default;
            Hud.Cleanup();
            ModApi.Definition = null;
            ModApi.Preferences = null;
            ModApi.PreviewOwner = null;
            ModApi.BlockName = block => block.Name;
            ModApi.EntityName = EntityNames.Resolve();
            ModApi.NamedEntities = null;
        }
    }
}
