using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.Loader;
using System.Text;
using System.Xml.Linq;
using Microsoft.VisualBasic.FileIO;
using Waila;

internal static class LocalizationChecks
{
    internal static void Run(HudDefinition definition, Action<bool, string> check)
    {
        Dictionary<string, Dictionary<string, string>> catalogues = ReadCatalogue(check);
        foreach ((string key, string english) in catalogues["english"])
            check(Text.Get(key) == english, "An absent native Waila entry uses the embedded English catalogue.");
        catalogues.Add("test", catalogues["english"].ToDictionary(entry => entry.Key, entry => "【" + entry.Value + "】", StringComparer.Ordinal));
        foreach ((string language, Dictionary<string, string> entries) in catalogues.Where(entry => entry.Key != "english"))
            foreach ((string key, string value) in entries)
                Localization.SetTranslation(language, key, value);
        try
        {
            foreach (UiTheme theme in Enum.GetValues<UiTheme>())
                foreach ((string language, Dictionary<string, string> entries) in catalogues.Where(entry => entry.Key != "english"))
                    CheckUi(definition, theme, language, entries, check);
            CheckLiteralTranslations(definition, check);
            CheckFailures(definition, check);
            CheckOwnerIsolation(definition, check);
            bool rejected = false;
            try { Text.Get("wailaUnknownKey"); }
            catch (ArgumentException) { rejected = true; }
            check(rejected, "Unknown internal translation keys fail explicitly.");
            rejected = false;
            try { Text.Enum((HudAnchor)999); }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            check(rejected, "Invalid named display choices fail explicitly.");
        }
        finally
        {
            Localization.ClearTranslations();
        }
        check(Localization.Subscribers == 0, "Localisation adds no permanent subscriptions or retained player UIs.");
    }

    private static Dictionary<string, Dictionary<string, string>> ReadCatalogue(Action<bool, string> check)
    {
        using Stream stream = typeof(LocalizationChecks).Assembly.GetManifestResourceStream("Waila.Localization.csv")!;
        using TextFieldParser parser = Csv(stream);
        string[] header = parser.ReadFields()!;
        int column = Array.IndexOf(header, "english");
        check(column >= 1, "The catalogue keeps an embedded English fallback column.");
        string[] languages = header.Skip(column).ToArray();
        check(languages.Distinct(StringComparer.Ordinal).Count() == languages.Length, "Language columns are unique.");
        Dictionary<string, Dictionary<string, string>> catalogues = languages.ToDictionary(language => language,
            _ => new Dictionary<string, string>(StringComparer.Ordinal), StringComparer.Ordinal);
        object[] markers = { "\uE000zero\uE001", "\uE000one\uE001", "\uE000two\uE001" };
        while (!parser.EndOfData)
        {
            string[] row = parser.ReadFields()!;
            check(row.Length == header.Length, "Every catalogue row has exactly one cell per column.");
            string english = string.Format(CultureInfo.InvariantCulture, row[column], markers);
            for (int index = column; index < header.Length; index++)
            {
                string value = row[index];
                check(!string.IsNullOrWhiteSpace(value), $"{header[index]} has a translation for {row[0]}.");
                string formatted = string.Format(CultureInfo.InvariantCulture, value, markers);
                check(markers.Cast<string>().All(marker => formatted.Contains(marker, StringComparison.Ordinal) ==
                    english.Contains(marker, StringComparison.Ordinal)), $"{header[index]} preserves every placeholder in {row[0]}.");
                catalogues[header[index]].Add(row[0], value);
            }
        }
        return catalogues;
    }

    internal static void VerifyCatalogue(string gameDirectory, byte[] data, Action<bool, string> check)
    {
        using Stream stream = typeof(LocalizationChecks).Assembly.GetManifestResourceStream("Waila.Localization.csv")!;
        using MemoryStream expected = new MemoryStream();
        stream.CopyTo(expected);
        check(data.AsSpan().SequenceEqual(expected.GetBuffer().AsSpan(0, (int)expected.Length)),
            "The release DLL's embedded catalogue must match the tested catalogue; rebuild a stale DLL before validation.");
        expected.Position = 0;
        using TextFieldParser catalogue = Csv(expected);
        string[] header = catalogue.ReadFields()!;
        string path = Path.Combine(gameDirectory, "Data/Config/Localization.csv");
        if (!File.Exists(path))
            path = Path.Combine(gameDirectory, "Data/Config/Localization.txt");
        using Stream nativeStream = File.OpenRead(path);
        using TextFieldParser native = Csv(nativeStream);
        string[] supported = native.ReadFields()!;
        foreach (string language in header.Skip(Array.IndexOf(header, "english")))
            check(supported.Contains(language, StringComparer.Ordinal), $"The installed game supports Waila's {language} locale identifier.");

        string managed = Path.GetFullPath(Path.Combine(gameDirectory, "7DaysToDie_Data/Managed"));
        AssemblyLoadContext context = new AssemblyLoadContext("Native CSV", isCollectible: true);
        context.Resolving += (_, name) => File.Exists(Path.Combine(managed, name.Name + ".dll"))
            ? context.LoadFromAssemblyPath(Path.Combine(managed, name.Name + ".dll")) : null;
        try
        {
            // The native reader shares a reusable row buffer; consume each row before reading the next.
            Assembly ngui = context.LoadFromAssemblyPath(Path.Combine(managed, "NGUI.dll"));
            Type type = ngui.GetType("ByteReader", throwOnError: true)!;
            object reader = Activator.CreateInstance(type, new object[] { data })!;
            MethodInfo read = type.GetMethod("ReadCSV", Type.EmptyTypes) ?? throw new MissingMethodException(type.FullName, "ReadCSV");
            FieldInfo buffer = read.ReturnType.GetField("buffer") ?? throw new MissingFieldException(read.ReturnType.FullName, "buffer");
            FieldInfo size = read.ReturnType.GetField("size") ?? throw new MissingFieldException(read.ReturnType.FullName, "size");
            string[]? row = header;
            do
            {
                object actual = read.Invoke(reader, null) ?? throw new FormatException("The native CSV reader ended before the catalogue.");
                string[] values = (string[])buffer.GetValue(actual)!;
                int count = (int)size.GetValue(actual)!;
                check(values.AsSpan(0, count).SequenceEqual(row), "Every catalogue cell must survive the installed game's CSV parser unchanged.");
                row = catalogue.EndOfData ? null : catalogue.ReadFields();
            } while (row != null);
            check(read.Invoke(reader, null) == null, "The native CSV reader must consume the complete catalogue without extra rows.");
        }
        finally
        {
            context.Unload();
        }
    }

    private static TextFieldParser Csv(Stream stream)
    {
        TextFieldParser parser = new TextFieldParser(stream, Encoding.UTF8);
        parser.SetDelimiters(",");
        parser.TrimWhiteSpace = false;
        return parser;
    }

    private static void CheckUi(HudDefinition definition, UiTheme theme, string language, Dictionary<string, string> catalogue, Action<bool, string> check)
    {
        Localization.SelectLanguage("english");
        XDocument document = Document(definition, theme);
        XUiController root = TestUi.CreateRoot(document);
        SetPreferences(definition);
        root.Init();
        root.OnOpen();
        SettingsPanel panel = (SettingsPanel)root.GetChildById(SettingsUi.PanelWindowId)!;
        BlockHud preview = (BlockHud)root.GetChildById(SettingsUi.PreviewWindowId)!;
        try
        {
            root.RequiredButton(SettingsUi.MenuButtonId).Pressed(-1);
            root.RequiredButton(SettingsUi.TabId(SettingsPage.Layout)).Pressed(-1);
            XUiController hovered = panel.GetChildById(SettingsUi.PositionButtonId(HudAnchor.BottomRight))!;
            hovered.Hovered(true);
            XElement saved = ModApi.Preferences!.Current.ToXml();
            HudSettings snapshot = ModApi.Preferences.Current;
            Localization.SelectLanguage(language);
            preview.Update(0f);
            foreach (XElement element in document.Descendants().Where(element => element.Attribute(Text.LabelAttribute) != null))
            {
                string id = element.Attribute("name")!.Value;
                if (id is SettingsUi.TitleId or SettingsUi.PositionHintId)
                    continue;
                string key = element.Attribute(Text.LabelAttribute)!.Value;
                check(root.RequiredView<XUiV_Label>(id).Text == catalogue[key],
                    "Every marked static label refreshes through the native translation lookup in every UI theme.");
            }
            foreach (string id in Enum.GetValues<SettingsPage>().Select(SettingsUi.TabId)
                .Concat(new[] { SettingsUi.MenuButtonId, SettingsUi.DoneId, SettingsUi.ResetId, SettingsUi.BindId, SettingsUi.ClearBindingId }))
                check(root.GetChildById(id)!.RequiredView<XUiV_Label>("btnLabel").Text == catalogue[id],
                    "Template and generated button captions follow language changes without changing their input controllers.");
            foreach (XElement element in document.Descendants().Where(element => element.Attribute(Text.TooltipAttribute) != null))
            {
                string key = element.Attribute(Text.TooltipAttribute)!.Value;
                check(root.GetChildById(element.Attribute("name")!.Value)!.ViewComponent.ToolTip == catalogue[key],
                    "All selector tooltips refresh with the selected language.");
            }
            check(panel.Page == SettingsPage.Layout && ReferenceEquals(ModApi.PreviewOwner, panel) &&
                panel.RequiredView<XUiV_Label>(SettingsUi.TitleId).Text == string.Format(CultureInfo.InvariantCulture,
                    catalogue["wailaPageTitle"], catalogue["wailaTabLayout"]) &&
                panel.RequiredView<XUiV_Label>(SettingsUi.PositionHintId).Text == string.Format(CultureInfo.InvariantCulture,
                    catalogue["wailaPositionHintSelected"], catalogue["wailaHudAnchorBottomRight"]) &&
                preview.RequiredView<XUiV_Label>(HudDefinition.NameId).Text == catalogue["wailaPreview"],
                "Language changes preserve the active page, hover and preview while refreshing their dynamic labels.");
            check(panel.RequiredView<XUiV_Label>(SettingsUi.ValueId(HudSetting.Enabled)).Text == catalogue["wailaOn"] &&
                panel.RequiredView<XUiV_Label>(SettingsUi.ValueId(HudSetting.ElementOrder)).Text == string.Format(CultureInfo.InvariantCulture,
                    catalogue["wailaElementOrder"], catalogue["wailaHudElementName"], catalogue["wailaHudElementHealth"], catalogue["wailaHudElementBar"]) &&
                panel.RequiredView<XUiV_Label>(SettingsUi.ValueId(HudSetting.Distance)).Text == string.Format(CultureInfo.InvariantCulture, catalogue["wailaDistance"], "6") &&
                panel.RequiredView<XUiV_Label>(SettingsUi.ValueId(HudSetting.CreaturesDistance)).Text == string.Format(CultureInfo.InvariantCulture,
                    catalogue["wailaGlobalDistance"], string.Format(CultureInfo.InvariantCulture, catalogue["wailaDistance"], "6")) &&
                panel.RequiredView<XUiV_Label>(SettingsUi.ValueId(HudSetting.ColourHigh)).Text == catalogue["wailaColourYellowGreen"],
                "Boolean, order, unit, range and colour option values are translated independently of persisted values.");
            check(ReferenceEquals(snapshot, ModApi.Preferences.Current) && !ModApi.Preferences.Dirty &&
                XNode.DeepEquals(saved, ModApi.Preferences.Current.ToXml()),
                "Localisation never changes settings, enum identifiers, serialized decimals or save state.");
            XUiV_Label label = panel.RequiredView<XUiV_Label>("wailaLabelEnabled");
            int writes = label.Writes;
            for (int index = 0; index < 128; index++)
                root.Update(0f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int index = 0; index < 1000; index++)
                root.Update(0f);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            check(allocated == 0 && label.Writes == writes && ModApi.Failures.Count == 0,
                $"Unchanged UI updates in {theme}/{language} allocated {allocated} bytes, rewrote {label.Writes - writes} labels, or logged {ModApi.Failures.Count} failures.");
            root.RequiredButton(SettingsUi.DoneId).Pressed(-1);
            Localization.SelectLanguage("english");
            check(!panel.ViewComponent.IsVisible && root.RequiredView<XUiV_Label>("wailaLabelEnabled").Text == "Show Waila" &&
                root.GetChildById(SettingsUi.MenuButtonId)!.RequiredView<XUiV_Label>("btnLabel").Text == "Waila settings",
                "Closed settings and their pause-menu button also refresh without reopening the preview.");
        }
        finally
        {
            root.Cleanup();
            ClearPreferences();
            Localization.SelectLanguage("english");
        }
    }

    private static void CheckFailures(HudDefinition definition, Action<bool, string> check)
    {
        Localization.SetTranslation("partial", "wailaSettingsButton", "Waila-Einstellungen");
        Localization.SetTranslation("partial", "wailaPreview", "预览");
        Localization.SetTranslation("partial", "wailaOff", "  ");
        Localization.SetTranslation("partial", "wailaOn", "UL_wailaOn");
        Localization.SetTranslation("partial", "wailaDistance", "{1} metres");
        Localization.SelectLanguage("partial");
        check(Text.Get(SettingsUi.MenuButtonId) == "Waila-Einstellungen" && Text.Get("wailaPreview") == "预览" &&
            Text.Get("wailaOn") == "On" && Text.Get("wailaOff") == "Off",
            "Partial translations, Unicode, missing cells and blank cells retain useful English fallbacks.");
        ModApi.Failures.Clear();
        int formattingFailures = 0;
        void CountFormattingFailure(object? sender, FirstChanceExceptionEventArgs args)
        {
            if (args.Exception is FormatException)
                formattingFailures++;
        }
        AppDomain.CurrentDomain.FirstChanceException += CountFormattingFailure;
        try
        {
            check(Text.Format("wailaDistance", "6") == "6 m" && Text.Format("wailaDistance", "6") == "6 m" && ModApi.Failures.Count == 1,
                "A malformed translation format logs once and falls back without disabling the HUD.");
            for (int index = 0; index < 100; index++)
                _ = Text.Format("wailaDistance", "6");
            check(formattingFailures == 1, "Repeated refreshes bypass a rejected translation instead of repeatedly throwing exceptions.");
            check(Text.Format("wailaDistance", "6", "7") == "7 metres",
                "A rejected format does not invalidate calls with a different argument count.");
            Localization.SetTranslation("partial", "wailaDistance", "{0} metres");
            check(Text.Format("wailaDistance", "6") == "6 metres" && formattingFailures == 1,
                "A corrected translation takes effect immediately without a language change or stale cached fallback.");
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= CountFormattingFailure;
        }
        int reports = ModApi.Failures.Count;
        bool invalidArguments = false;
        try { Text.Format("wailaPageTitle"); }
        catch (FormatException) { invalidArguments = true; }
        check(invalidArguments && ModApi.Failures.Count == reports && Text.Format("wailaPageTitle", "General") == "WAILA / General",
            "Invalid internal format arguments fail explicitly without blaming or caching an English translation.");
        string directory = Path.Combine(Path.GetTempPath(), "waila-localization-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "Settings.xml");
            File.WriteAllText(path, "invalid XML");
            SettingsStore invalid = new SettingsStore(path, definition.Defaults);
            string? english = invalid.Error;
            Localization.SetTranslation("test", "wailaSettingsErrorLoadFailed", "Unreadable translated settings");
            Localization.SelectLanguage("test");
            check(invalid.Error == "Unreadable translated settings" && !invalid.Dirty && File.ReadAllText(path) == "invalid XML",
                "Stored error state translates on demand while preserving the original preferences and recovery behavior.");
            Localization.SelectLanguage("english");
            check(invalid.Error == english, "Returning to English also refreshes an existing error message.");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
            Localization.SelectLanguage("english");
        }
    }

    private static void CheckLiteralTranslations(HudDefinition definition, Action<bool, string> check)
    {
        const string literal = "Translated {literal} — 中文, \"quoted\"";
        Localization.SetTranslation("literal", "wailaLabelEnabled", literal);
        Localization.SetTranslation("literal", SettingsUi.MenuButtonId, literal);
        Localization.SetTranslation("literal", "wailaHintEnabled", literal);
        Localization.SelectLanguage("literal");
        XDocument document = Document(definition, UiTheme.VanillaLegacy);
        check(document.Descendants().All(element => (string?)element.Attribute("text") != literal &&
            (string?)element.Attribute("caption") != literal),
            "Translated strings cannot become XML or XUi binding expressions during injection.");
        XUiController root = TestUi.CreateRoot(document);
        SetPreferences(definition);
        try
        {
            root.Init();
            root.OnOpen();
            check(root.RequiredView<XUiV_Label>("wailaLabelEnabled").Text == literal &&
                root.GetChildById(SettingsUi.MenuButtonId)!.RequiredView<XUiV_Label>("btnLabel").Text == literal &&
                root.GetChildById(SettingsUi.ButtonId(HudSetting.Enabled, Adjustment.Increase))!.ViewComponent.ToolTip == literal,
                "Braces, quotes, punctuation and Unicode display literally through native labels, button captions and tooltips.");
        }
        finally
        {
            root.Cleanup();
            ClearPreferences();
            Localization.SelectLanguage("english");
        }
    }

    private static void CheckOwnerIsolation(HudDefinition definition, Action<bool, string> check)
    {
        XDocument document = Document(definition, UiTheme.VanillaLegacy);
        XUiController first = TestUi.CreateRoot(document);
        XUiController second = TestUi.CreateRoot(document);
        SetPreferences(definition);
        first.Init();
        second.Init();
        first.OnOpen();
        second.OnOpen();
        first.RequiredButton(SettingsUi.MenuButtonId).Pressed(-1);
        second.RequiredButton(SettingsUi.MenuButtonId).Pressed(-1);
        SettingsPanel owner = (SettingsPanel)second.GetChildById(SettingsUi.PanelWindowId)!;
        Localization.SelectLanguage("test");
        check(ReferenceEquals(ModApi.PreviewOwner, owner) && !ModApi.Preferences!.Dirty &&
            first.RequiredView<XUiV_Label>("wailaLabelEnabled").Text == second.RequiredView<XUiV_Label>("wailaLabelEnabled").Text,
            "Each local UI refreshes its own views without stealing preview ownership or modifying shared preferences.");
        first.Cleanup();
        XUiV_Label oldLabel = first.RequiredView<XUiV_Label>("wailaLabelEnabled");
        int writes = oldLabel.Writes;
        Localization.SelectLanguage("english");
        check(oldLabel.Writes == writes && ReferenceEquals(ModApi.PreviewOwner, owner),
            "Destroying a replaced UI removes its language handler without affecting its successor.");
        second.Cleanup();
        ClearPreferences();
    }

    private static XDocument Document(HudDefinition definition, UiTheme theme)
    {
        string template = theme == UiTheme.UndeadLegacy ? "ulmMenuButton" : "simplebutton";
        XDocument document = XDocument.Parse($"<windows><window name='windowToolbelt'/><window name='ingameMenu'><grid name='buttons' rows='1'><{template} name='btnOptions' caption_key='xuiMenuOptions'/></grid></window></windows>");
        definition.Inject(document, "Waila.BlockHud, Waila", theme == UiTheme.VanillaModern);
        SettingsUi.Inject(document, definition, "Waila.BlockHud, Waila", theme == UiTheme.VanillaModern);
        return document;
    }

    private static void SetPreferences(HudDefinition definition)
    {
        ModApi.Definition = definition;
        ModApi.Preferences = new SettingsStore(Path.Combine(Path.GetTempPath(), "waila-tests", Guid.NewGuid().ToString("N"), "Settings.xml"), definition.Defaults);
        ModApi.Failures.Clear();
    }

    private static void ClearPreferences()
    {
        ModApi.Definition = null;
        ModApi.Preferences = null;
        ModApi.PreviewOwner = null;
    }
}
