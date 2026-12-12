using System;
using System.Linq;
using System.Xml.Linq;
using Waila;

internal static class NativeTargetBarChecks
{
    internal static void Run(Action<bool, string> check)
    {
        VerifyLayout(Create(), check);
        XDocument qualified = Create();
        qualified.Descendants().Single(element => element.Attribute("controller") != null)
            .SetAttributeValue("controller", " " + NativeTargetBar.ControllerId + " , UndeadLegacy");
        VerifyLayout(qualified, check);

        foreach (string xml in new[]
        {
            "<windows><window name='windowTargetBar' controller='TargetBar'><rect visible='{isVisible}'/></window></windows>",
            "<xui><window_group name='toolbelt'/></xui>", "<windows/>"
        })
        {
            XDocument document = XDocument.Parse(xml);
            XDocument before = new XDocument(document);
            check(!NativeTargetBar.Inject(document) && XNode.DeepEquals(document, before),
                "Vanilla target widgets and unrelated UI documents are left untouched.");
        }

        Reject(document => Part(document, "TargetBuffs").Remove());
        Reject(document => Part(document, "TargetBuffs").Name = "rect");
        Reject(document => Part(document, "TextContent").Parent!.Add(new XElement(Part(document, "TextContent"))));
        Reject(document => Part(document, "BarContent").Parent!.SetAttributeValue("visible", "false"));
        Reject(document => MoveInto(Part(document, "TargetBuffs"), Part(document, "BarContent")));
        Reject(document => MoveInto(Part(document, "TargetBuffs"), document.Root!));
        Reject(document => Part(document, "BarContent").Parent!.Add(new XElement("rect", new XAttribute("name", NativeTargetBar.BarId))));
        Reject(document => Part(document, "BarContent").Parent!.Add(new XElement("rect", new XAttribute("name", NativeTargetBar.EffectsId))));
        Reject(document => Part(document, "TextContent").SetAttributeValue("name", NativeTargetBar.BarId));

        Reject(document => Part(document, NativeTargetBar.BarId).SetAttributeValue("visible", "{isVisible}"), injected: true);
        Reject(document => Part(document, NativeTargetBar.BarId).Parent!.SetAttributeValue("visible", "false"), injected: true);
        Reject(document => MoveInto(Part(document, "TargetBuffs"), Part(document, NativeTargetBar.BarId)), injected: true);
        Reject(document => MoveInto(Part(document, NativeTargetBar.BarId), document.Root!), injected: true);
        Reject(document => Part(document, NativeTargetBar.EffectsId).SetAttributeValue("controller", "OtherMod"), injected: true);

        void Reject(Action<XDocument> mutate, bool injected = false)
        {
            XDocument document = Create();
            if (injected)
                NativeTargetBar.Inject(document);
            mutate(document);
            XDocument before = new XDocument(document);
            bool rejected = false;
            try { NativeTargetBar.Inject(document); }
            catch (FormatException) { rejected = true; }
            check(rejected && XNode.DeepEquals(document, before),
                "Unsupported native layouts and reserved-name collisions fail before changing the target widget.");
        }
    }

    internal static void VerifyLayout(XDocument document, Action<bool, string> check)
    {
        XElement bar = Part(document, "BarContent");
        XElement text = Part(document, "TextContent");
        XElement effects = Part(document, "TargetBuffs");
        XElement panel = bar.Parent!;
        XElement effectBranch = effects.AncestorsAndSelf().Single(element => ReferenceEquals(element.Parent, panel));
        XElement beforeEffects = new XElement(effectBranch);
        XElement[] visuals = panel.Elements().Where(element => !ReferenceEquals(element, effectBranch)).ToArray();
        XElement[] beforeVisuals = visuals.Select(element => new XElement(element)).ToArray();
        (XName, string)[] attributes = panel.Attributes().Select(attribute => (attribute.Name, attribute.Value)).ToArray();
        int elements = document.Descendants().Count();

        check(NativeTargetBar.Inject(document), "UL's target name/health visuals receive a separate visibility container.");
        XElement wrapper = Part(document, NativeTargetBar.BarId);
        check(ReferenceEquals(bar.Parent, wrapper) && ReferenceEquals(text.Parent, wrapper) &&
            ReferenceEquals(wrapper.Parent, panel) && wrapper.Elements().SequenceEqual(visuals),
            "The original name, bar, background and visual order are preserved inside the new container.");
        check((string?)wrapper.Attribute("visible") == "{" + NativeTargetBar.VisibilityBinding + "}" &&
            (string?)wrapper.Attribute("pos") == "0,0" && (string?)wrapper.Attribute("size") == (string?)panel.Attribute("size"),
            "The container adds only Waila's visibility binding without shifting or resizing the native visuals.");
        XElement effectsWrapper = Part(document, NativeTargetBar.EffectsId);
        check(ReferenceEquals(effectBranch.Parent, effectsWrapper) && ReferenceEquals(effectsWrapper.Parent, panel) &&
            (string?)effectsWrapper.Attribute("controller") == NativeTargetBar.EffectsController && !effects.Ancestors().Contains(wrapper) &&
            XNode.DeepEquals(effectBranch, beforeEffects),
            "Native status effects retain their complete hierarchy, templates, bindings and layout outside the hidden bar.");
        check(attributes.SequenceEqual(panel.Attributes().Select(attribute => (attribute.Name, attribute.Value))) &&
            (string?)panel.Attribute("visible") == "{isVisible}" &&
            visuals.Select((element, index) => XNode.DeepEquals(element, beforeVisuals[index])).All(equal => equal),
            "The native visibility/effect-refresh binding and every original visual attribute remain unchanged.");
        check(document.Descendants().Count() == elements + 2, "Splitting the target widget adds no duplicate native controls or effect slots.");
        XDocument once = new XDocument(document);
        check(!NativeTargetBar.Inject(document) && XNode.DeepEquals(document, once), "Repeated UI loading does not wrap the native target bar again.");
    }

    private static void MoveInto(XElement element, XElement parent)
    {
        element.Remove();
        parent.Add(element);
    }

    private static XElement Part(XDocument document, string name) => document.Descendants().Single(element => HudDefinition.HasName(element, name));

    internal static XDocument Create() => XDocument.Parse(@"
        <windows><window name='windowCompass'><rect pos='35,-50' controller='" + NativeTargetBar.ControllerId + @",UndeadLegacy'>
            <rect size='476,30' visible='{isVisible}'>
                <texture style='ulmTargetHealth' pos='0,12'/>
                <sprite name='BarContent' size='456,147' fill='{fill}'/>
                <label name='TextContent' text='{name}'/>
                <rect pos='22,-75' rotation='180'><rect rotation='180'>
                    <grid name='TargetBuffs' rows='2' cols='8' repeat_content='true'><ulmBuffTarget/></grid>
                </rect></rect>
            </rect>
        </rect></window></windows>");
}
