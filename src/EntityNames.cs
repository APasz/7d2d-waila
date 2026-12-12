using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;

namespace Waila;

internal static class EntityNames
{
    internal const string RebirthControllerId = "TargetBarPatrons";
    private static readonly Dictionary<Type, string[]> runtimeNames = new Dictionary<Type, string[]>();

    public static Func<EntityAlive, string> Resolve()
    {
        Func<EntityAlive, string> localized = ResolveLocalized();
        return entity => AssignedName(entity, entity.EntityName) ?? localized(entity);
    }

    internal static string ClassName(EntityAlive entity) => Text.Localize(EntityClass.GetEntityClassName(entity.entityClass));

    internal static string? AssignedName(EntityAlive entity, string? rawName)
    {
        if (entity is not EntityZombie and not EntityAnimal || string.IsNullOrWhiteSpace(rawName) ||
            rawName == EntityClass.GetEntityClassName(entity.entityClass))
            return null;
        Type type = entity.GetType();
        if (!runtimeNames.TryGetValue(type, out string[]? defaults))
        {
            List<string> names = new List<string>();
            for (Type? current = type; current != null; current = current.BaseType)
            {
                names.Add(current.Name);
                if (current.FullName != null)
                    names.Add(current.FullName);
            }
            defaults = names.ToArray();
            runtimeNames.Add(type, defaults);
        }
        return Array.IndexOf(defaults, rawName) >= 0 ? null : rawName;
    }

    internal static TargetNameBinding? ResolveBinding(XDocument document)
    {
        XElement? rebirth = document.Descendants("window").FirstOrDefault(element => HudDefinition.HasName(element, "windowTargetBar") &&
            XmlConfig.ControllerName(element) == RebirthControllerId);
        XElement? source = rebirth ?? document.Descendants().FirstOrDefault(element => XmlConfig.ControllerName(element) == NativeTargetBar.ControllerId);
        if (source == null)
            return null;
        try
        {
            string controller = XmlConfig.RequiredAttribute(source, "controller").Trim();
            int assemblyStart = controller.IndexOf(',');
            string qualifiedName = "XUiC_" + XmlConfig.ControllerName(source) +
                (assemblyStart < 0 ? string.Empty : controller.Substring(assemblyStart));
            Type type = Type.GetType(qualifiedName, throwOnError: true)!;
            return new TargetNameBinding(type, rebirth != null ? "<Target>k__BackingField" : "target", useAssignedFallback: rebirth == null);
        }
        catch (Exception exception)
        {
            ModApi.ReportFailure("Could not connect the modded target-name provider. Using entity names.", exception);
            return null;
        }
    }

    private static Func<EntityAlive, string> ResolveLocalized()
    {
        MethodInfo? getter = typeof(Entity).GetProperty("LocalizedEntityName")?.GetGetMethod();
        if (getter != null)
            return (Func<Entity, string>)Delegate.CreateDelegate(typeof(Func<Entity, string>), getter);

        // 1.4 has no localized entity getter.
        return entity => entity is EntityNPC or EntityTurret ? Text.Localize(entity.EntityName) : ClassName(entity);
    }
}
