using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq.Expressions;
using System.Reflection;

namespace Waila;

/// <summary>Native translations with an embedded English catalogue shared by every game version.</summary>
internal static class Text
{
    internal const string LabelAttribute = "waila_text";
    internal const string TooltipAttribute = "waila_tooltip";
    private static readonly Func<string, string> localize = ResolveLocalization();
    private static readonly Func<XUiController, string, string?> readAttribute = ResolveAttributes();
    private static readonly Dictionary<string, string> english = LoadEnglish();
    private static readonly Dictionary<string, (string Format, int ArgumentCount)> invalidFormats =
        new Dictionary<string, (string, int)>(StringComparer.Ordinal);

    internal static string Localize(string key) => localize(key);

    internal static string Get(string key)
    {
        if (!english.TryGetValue(key, out string? fallback))
            throw new ArgumentException("Unknown Waila translation key: " + key, nameof(key));
        string value = localize(key);
        if (string.IsNullOrWhiteSpace(value) || value == key)
            return fallback;
        const string missingPrefix = "UL_";
        bool diagnostic = value.Length == key.Length + missingPrefix.Length && value.StartsWith(missingPrefix, StringComparison.Ordinal) &&
            string.CompareOrdinal(value, missingPrefix.Length, key, 0, key.Length) == 0;
        return diagnostic ? fallback : value;
    }

    internal static string Enum<T>(T value) where T : struct, Enum
    {
        if (!System.Enum.IsDefined(typeof(T), value))
            throw new ArgumentOutOfRangeException(nameof(value));
        return Get("waila" + typeof(T).Name + value);
    }

    internal static string Format(string key, params object[] arguments)
    {
        string format = Get(key);
        bool reported = invalidFormats.TryGetValue(key, out var invalid);
        if (reported && invalid.Format == format && invalid.ArgumentCount == arguments.Length)
            format = english[key];
        try { return string.Format(CultureInfo.InvariantCulture, format, arguments); }
        catch (FormatException exception) when (format != english[key])
        {
            // Validate our own arguments before treating the translator's text as invalid.
            string fallback = string.Format(CultureInfo.InvariantCulture, english[key], arguments);
            invalidFormats[key] = (format, arguments.Length);
            if (!reported)
                ModApi.ReportFailure("Invalid translation format for '" + key + "'. Using English.", exception);
            return fallback;
        }
    }

    /// <summary>Refreshes only marked Waila controls, without replacing controllers or native bindings.</summary>
    internal static void Refresh(XUiController owner)
    {
        XUiView? view = owner.ViewComponent;
        if (view != null)
        {
            string? key = readAttribute(owner, LabelAttribute);
            if (key == null && view is not XUiV_Label && english.ContainsKey(view.ID))
                key = view.ID;
            if (key != null)
            {
                XUiV_Label label = view as XUiV_Label ?? owner.RequiredView<XUiV_Label>("btnLabel");
                label.SetTextIfChanged(Get(key));
            }
            string? tooltip = readAttribute(owner, TooltipAttribute);
            if (tooltip != null)
            {
                string value = Get(tooltip);
                if (view.ToolTip != value)
                    view.ToolTip = value;
            }
        }
        foreach (XUiController child in owner.Children)
            Refresh(child);
    }

    private static Dictionary<string, string> LoadEnglish()
    {
        using Stream stream = typeof(Text).Assembly.GetManifestResourceStream("Waila.Localization.csv")
            ?? throw new InvalidOperationException("Missing Waila translation catalogue.");
        using MemoryStream buffer = new MemoryStream();
        stream.CopyTo(buffer);
        ByteReader reader = new ByteReader(buffer.ToArray());
        BetterList<string> header = reader.ReadCSV() ?? throw new FormatException("Empty Waila translation catalogue.");
        int column = -1;
        for (int index = 0; index < header.size; index++)
            if (header.buffer[index] == "english")
                column = index;
        if (column < 1 || header.buffer[0] is not ("Key" or "\uFEFFKey"))
            throw new FormatException("The Waila catalogue requires Key and english columns.");
        Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.Ordinal);
        BetterList<string>? row;
        while ((row = reader.ReadCSV()) != null)
        {
            if (row.size <= column || !row.buffer[0].StartsWith("waila", StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(row.buffer[column]))
                throw new FormatException("Invalid Waila translation catalogue entry.");
            result.Add(row.buffer[0], row.buffer[column]);
        }
        return result;
    }

    private static Func<string, string> ResolveLocalization()
    {
        MethodInfo? legacy = typeof(Localization).GetMethod("Get", new[] { typeof(string), typeof(bool) });
        if (legacy != null)
        {
            Func<string, bool, string> get = (Func<string, bool, string>)Delegate.CreateDelegate(typeof(Func<string, bool, string>), legacy);
            return key => get(key, false);
        }
        MethodInfo modern = typeof(Localization).GetMethod("Get", new[] { typeof(string), typeof(bool), typeof(string) })
            ?? throw new MissingMethodException("No supported localization API.");
        Func<string, bool, string?, string> getModern = (Func<string, bool, string?, string>)Delegate.CreateDelegate(typeof(Func<string, bool, string?, string>), modern);
        return key => getModern(key, false, null);
    }

    private static Func<XUiController, string, string?> ResolveAttributes()
    {
        FieldInfo field = typeof(XUiController).GetField("CustomAttributes")
            ?? throw new MissingFieldException(typeof(XUiController).FullName, "CustomAttributes");
        Type[] arguments = field.FieldType.GetGenericArguments();
        if (arguments.Length != 2 || arguments[0] != typeof(string) || arguments[1] != typeof(string) && arguments[1] != typeof(object))
            throw new InvalidOperationException("Unsupported native UI attribute dictionary.");
        MethodInfo lookup = field.FieldType.GetMethod("TryGetValue", new[] { typeof(string), arguments[1].MakeByRefType() })
            ?? throw new MissingMethodException(field.FieldType.FullName, "TryGetValue");
        ParameterExpression owner = Expression.Parameter(typeof(XUiController), "owner");
        ParameterExpression key = Expression.Parameter(typeof(string), "key");
        ParameterExpression value = Expression.Variable(arguments[1], "value");
        // 3.5 stores object values; legacy XUi stores strings. The delegate keeps reflection out of refreshes.
        return Expression.Lambda<Func<XUiController, string, string?>>(Expression.Block(new[] { value },
            Expression.Condition(Expression.Call(Expression.Field(owner, field), lookup, key, value),
                Expression.Convert(value, typeof(string)), Expression.Constant(null, typeof(string)))), owner, key).Compile();
    }
}
