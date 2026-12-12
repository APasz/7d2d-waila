using System;
using System.Linq;
using System.Xml.Linq;
using Waila;

internal static class LocalUiChecks
{
    internal static void Run(HudDefinition definition, Action<bool, string> check)
    {
        foreach (bool modern in new[] { false, true })
            foreach (string xml in new[]
            {
                "<windows><window name='windowToolbelt'/><window name='ingameMenu'><grid name='buttons'><simplebutton name='btnOptions'/></grid></window></windows>",
                "<xui><window_group name='toolbelt'/><window_group name='ingameMenu'/></xui>",
                "<xui><ruleset name='default'><window_group name='toolbelt'/><window_group name='ingameMenu'/></ruleset></xui>"
            })
            {
                XmlFile shared = new XmlFile(XDocument.Parse(xml));
                XDocument before = new XDocument(shared.XmlDoc);
                XmlFile local = definition.InjectLocal(shared, modern, replaceNativeBar: false);
                check(!ReferenceEquals(local, shared) && !XNode.DeepEquals(local.XmlDoc, before) && XNode.DeepEquals(shared.XmlDoc, before),
                    "Successful HUD and settings injection changes only a private client copy of host/server XML.");
                check(ReferenceEquals(local, definition.InjectLocal(local, modern, replaceNativeBar: false)),
                    "An already injected UI is reused without duplicate controls or another published copy.");
                local.XmlDoc.Root!.SetAttributeValue("clientOnly", true);
                check(XNode.DeepEquals(shared.XmlDoc, before), "Later client UI changes cannot reach the host's shared document.");
            }
        foreach (string xml in new[] { "<windows><window name='windowMainMenu'/></windows>", "<unrelated/>" })
        {
            XmlFile shared = new XmlFile(XDocument.Parse(xml));
            check(ReferenceEquals(shared, definition.InjectLocal(shared, modernAnchors: true, replaceNativeBar: false)),
                "Unrelated documents retain their original wrapper.");
        }
        XmlFile broken = new XmlFile(XDocument.Parse("<windows><window name='windowToolbelt'/><window name='ingameMenu'/></windows>"));
        XDocument original = new XDocument(broken.XmlDoc);
        bool failed = false;
        try { definition.InjectLocal(broken, modernAnchors: true, replaceNativeBar: false); }
        catch (FormatException) { failed = true; }
        check(failed && XNode.DeepEquals(broken.XmlDoc, original),
            "A settings injection failure after HUD injection leaves the shared host/server XML completely unchanged.");
        foreach (bool valid in new[] { false, true })
        {
            XmlFile shared = new XmlFile(NativeTargetBarChecks.Create());
            shared.XmlDoc.Root!.Add(new XElement("window", new XAttribute("name", "windowToolbelt")));
            if (!valid)
                shared.XmlDoc.Descendants("grid").Single().Remove();
            XDocument before = new XDocument(shared.XmlDoc);
            XmlFile? local = null;
            bool rejected = false;
            try { local = definition.InjectLocal(shared, modernAnchors: false, replaceNativeBar: true); }
            catch (FormatException) { rejected = true; }
            check(XNode.DeepEquals(shared.XmlDoc, before) && (valid
                ? local!.XmlDoc.Descendants().Any(element => HudDefinition.HasName(element, NativeTargetBar.BarId))
                : rejected && local == null),
                "UL native-bar injection and failures preserve the host's shared XML, including earlier HUD changes in the private copy.");
        }
    }
}
