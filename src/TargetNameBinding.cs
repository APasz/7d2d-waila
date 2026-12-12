using System;
using System.Linq.Expressions;
using System.Reflection;

namespace Waila;

/// <summary>Reads a mod's name binding in an isolated controller, without changing the live target widget.</summary>
internal sealed class TargetNameBinding
{
    // Legacy XUi exposes a property; 3.5 exposes a field.
    private static readonly Action<XUiController, XUi?> setUi = CreateSetter<XUi?>(typeof(XUiController), "xui");
    private readonly XUiController context;
    private readonly Action<XUiController, EntityAlive?> setTarget;
    private readonly bool useAssignedFallback;
    private bool failed;

    internal TargetNameBinding(Type controllerType, string targetFieldName, bool useAssignedFallback)
    {
        if (!typeof(XUiController).IsAssignableFrom(controllerType) || controllerType.IsAbstract)
            throw new ArgumentException("A target-name provider must be an XUi controller.", nameof(controllerType));
        FieldInfo target = controllerType.GetField(targetFieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(controllerType.FullName, targetFieldName);
        if (target.IsInitOnly || target.FieldType != typeof(EntityAlive))
            throw new InvalidOperationException("The target-name provider requires a writable EntityAlive target field.");
        setTarget = CreateSetter<EntityAlive?>(controllerType, targetFieldName);
        context = (XUiController)(Activator.CreateInstance(controllerType)
            ?? throw new InvalidOperationException("Could not create the target-name provider."));
        this.useAssignedFallback = useAssignedFallback;
    }

    internal string? Read(EntityAlive entity, string? rawName, XUiWindowGroup owner)
    {
        if (failed)
            return null;
        try
        {
            string? assigned = useAssignedFallback ? EntityNames.AssignedName(entity, rawName) : null;
            // Only the name binding runs. Init/Update would create UI or change the provider's target.
            context.WindowGroup = owner;
            setUi(context, owner.playerUI?.xui);
            setTarget(context, entity);
            string value = string.Empty;
            if (!context.GetBindingValue(ref value, "name") || string.IsNullOrWhiteSpace(value))
                return assigned;
            // UL ignores EntityName, but an existing name patch must get the final say over its class label.
            return assigned != null && value == EntityNames.ClassName(entity) ? assigned : value;
        }
        catch (Exception exception)
        {
            failed = true;
            ModApi.ReportFailure("Could not read modded target names. Using entity names for this UI session.", exception);
            return null;
        }
        finally
        {
            // A controller may otherwise retain the player UI, entity and world after unloading.
            setTarget(context, null);
            setUi(context, null);
            context.WindowGroup = null!;
        }
    }

    private static Action<XUiController, T> CreateSetter<T>(Type controllerType, string memberName)
    {
        ParameterExpression owner = Expression.Parameter(typeof(XUiController), "owner");
        ParameterExpression value = Expression.Parameter(typeof(T), "value");
        return Expression.Lambda<Action<XUiController, T>>(Expression.Assign(
            Expression.PropertyOrField(Expression.Convert(owner, controllerType), memberName), value), owner, value).Compile();
    }
}
