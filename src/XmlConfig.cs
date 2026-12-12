using System;
using System.Globalization;
using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace Waila;

internal static class XmlConfig
{
    internal static string? ControllerName(XElement element) => ((string?)element.Attribute("controller"))?.Split(',')[0].Trim();

    public static XElement Load(Stream stream)
    {
        XmlReaderSettings settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using XmlReader reader = XmlReader.Create(stream, settings);
        return XDocument.Load(reader).Root ?? throw new FormatException("Waila configuration is empty.");
    }

    public static void ValidateAttributes(XElement element, XElement schema)
    {
        foreach (XAttribute attribute in element.Attributes())
        {
            if (schema.Attribute(attribute.Name) == null)
                throw new FormatException($"Unknown Waila setting '{attribute.Name}'.");
        }
    }

    public static string RequiredAttribute(XElement element, string name)
    {
        string? value = (string?)element.Attribute(name);
        if (string.IsNullOrWhiteSpace(value))
            throw new FormatException($"Missing or empty Waila setting '{name}'.");
        return value!;
    }

    public static bool ReadBool(XElement root, string name)
    {
        if (!bool.TryParse(RequiredAttribute(root, name), out bool value))
            throw new FormatException($"Waila setting '{name}' must be true or false.");
        return value;
    }

    public static bool ReadBool(XElement root, string name, bool fallback) =>
        root.Attribute(name) == null ? fallback : ReadBool(root, name);

    public static float ReadFloat(XElement root, string name)
    {
        if (!float.TryParse(RequiredAttribute(root, name), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ||
            float.IsNaN(value) || float.IsInfinity(value))
            throw new FormatException($"Waila setting '{name}' must be a finite decimal number using a dot.");
        return value;
    }

    public static int ReadInt(XElement root, string name)
    {
        if (!int.TryParse(RequiredAttribute(root, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
            throw new FormatException($"Waila setting '{name}' must be a whole number.");
        return value;
    }

    public static int ReadInt(XElement root, string name, int fallback) =>
        root.Attribute(name) == null ? fallback : ReadInt(root, name);

    public static T ReadEnum<T>(XElement element, string name) where T : struct, Enum
    {
        string text = RequiredAttribute(element, name);
        if (!Enum.TryParse(text, out T value) || !Enum.IsDefined(typeof(T), value) || value.ToString() != text)
            throw new FormatException($"Waila setting '{name}' must be one of: {string.Join(", ", Enum.GetNames(typeof(T)))}.");
        return value;
    }

    public static T ReadEnum<T>(XElement root, string name, T fallback) where T : struct, Enum =>
        root.Attribute(name) == null ? fallback : ReadEnum<T>(root, name);
}
