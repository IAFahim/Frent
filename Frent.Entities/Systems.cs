using System.Reflection;
using Frent.Native;

namespace Unity.Entities;

[AttributeUsage(AttributeTargets.Struct)]
public sealed class DisableAutoCreationAttribute : Attribute { }

[AttributeUsage(AttributeTargets.Struct | AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class UpdateBeforeAttribute(Type target) : Attribute
{
    public Type SystemType { get; } = target;
}

[AttributeUsage(AttributeTargets.Struct | AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class UpdateAfterAttribute(Type target) : Attribute
{
    public Type SystemType { get; } = target;
}

[AttributeUsage(AttributeTargets.Struct | AttributeTargets.Class, Inherited = false)]
public sealed class UpdateInGroupAttribute(Type group) : Attribute
{
    public Type GroupType { get; } = group;
    public bool OrderFirst { get; set; }
    public bool OrderLast { get; set; }
}

public abstract class ComponentSystemGroup { }
public sealed class InitializationSystemGroup : ComponentSystemGroup { }
public sealed class SimulationSystemGroup : ComponentSystemGroup { }
public sealed class PresentationSystemGroup : ComponentSystemGroup { }

public sealed partial class World
{
    private Entry[]? _order;
    private int _endOfSimulation;

    /// <summary>Discovers unmanaged systems in the gameplay assembly, excluding disabled and open generic types.</summary>
    public void AddSystemsFrom<T>()
    {
        var assembly = typeof(T).Assembly;
        var types = assembly.GetTypes()
            .Where(t => t.IsValueType && !t.ContainsGenericParameters && typeof(ISystem).IsAssignableFrom(t)
                && !t.IsDefined(typeof(DisableAutoCreationAttribute)))
            .OrderBy(t => t.FullName, StringComparer.Ordinal);
        var previous = Enter();
        try
        {
            foreach (Type type in types)
            {
                if (_systems.Any(e => e.System.GetType() == type)) continue;
                if (!Unmanaged(type)) throw new InvalidOperationException($"{type} contains managed fields.");
                Register((ISystem)Activator.CreateInstance(type)!);
            }
            BuildOrder();
        }
        finally { Leave(previous); }

        static bool Unmanaged(Type type) => type.IsPrimitive || type.IsEnum || type.IsPointer || type.IsFunctionPointer ||
            (type.IsValueType && type.GetFields(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance)
                .All(f => Unmanaged(f.FieldType)));
    }

    private void Register(ISystem system)
    {
        if (_systems.Any(e => e.System.GetType() == system.GetType()))
            throw new InvalidOperationException($"{system.GetType()} is already registered.");
        var entry = new Entry(system, this);
        entry.System.OnCreate(ref entry.State);
        _systems.Add(entry);
        _order = null;
    }

    private void BuildOrder()
    {
        var systems = _systems.ToDictionary(e => e.System.GetType());
        var groups = new Dictionary<Type, List<Type>>
        {
            [typeof(InitializationSystemGroup)] = [],
            [typeof(SimulationSystemGroup)] = [],
            [typeof(PresentationSystemGroup)] = []
        };

        void Attach(Type type)
        {
            var parent = type.GetCustomAttribute<UpdateInGroupAttribute>()?.GroupType ?? typeof(SimulationSystemGroup);
            if (!typeof(ComponentSystemGroup).IsAssignableFrom(parent))
                throw new InvalidOperationException($"{parent} is not a system group.");
            if (!groups.TryGetValue(parent, out var children))
            {
                groups.Add(parent, children = []);
                Attach(parent);
            }
            children.Add(type);
        }

        var sorted = new List<Entry>(_systems.Count);
        void Visit(Type group)
        {
            var children = groups[group];
            if (children.Count == 0) return;
            foreach (int index in Sort(children))
            {
                Type child = children[index];
                if (systems.TryGetValue(child, out Entry? system)) sorted.Add(system);
                else Visit(child);
            }
        }

        foreach (var entry in _systems) Attach(entry.System.GetType());
        Visit(typeof(InitializationSystemGroup));
        Visit(typeof(SimulationSystemGroup));
        _endOfSimulation = sorted.Count;
        Visit(typeof(PresentationSystemGroup));
        if (sorted.Count != systems.Count) throw new InvalidOperationException("Cycle in UpdateInGroup attributes.");
        _order = sorted.ToArray();
    }

    private static unsafe int[] Sort(List<Type> children)
    {
        int n = children.Count;
        var buckets = new byte[n];
        var edges = new List<int>();
        for (int i = 0; i < n; i++)
        {
            var type = children[i];
            var group = type.GetCustomAttribute<UpdateInGroupAttribute>();
            if (group is { OrderFirst: true, OrderLast: true })
                throw new InvalidOperationException($"{type} cannot be both first and last.");
            buckets[i] = (byte)(group?.OrderFirst == true ? 0 : group?.OrderLast == true ? 2 : 1);
            foreach (var before in type.GetCustomAttributes<UpdateBeforeAttribute>())
                Edge(i, children.IndexOf(before.SystemType));
            foreach (var after in type.GetCustomAttributes<UpdateAfterAttribute>())
                Edge(children.IndexOf(after.SystemType), i);
        }

        void Edge(int a, int b)
        {
            if (a < 0 || b < 0) return; // Unity ordering constraints apply only to siblings.
            if (a == b) throw new InvalidOperationException($"{children[a]} depends on itself.");
            edges.Add(a);
            edges.Add(b);
        }

        int count = edges.Count / 2;
        var result = new int[n];
        fixed (int* order = result, pairs = edges.ToArray(), scratch = new int[SystemSorter.ScratchInts(n, count)])
        fixed (byte* bucket = buckets, stuck = new byte[n])
        {
            int cycle = SystemSorter.Sort(n, bucket, pairs, count, order, scratch, stuck, out int ignored);
            if (cycle != -1) throw new InvalidOperationException($"Cyclic system order involving {children[cycle]}.");
            if (ignored != 0) throw new InvalidOperationException("Conflicting OrderFirst or OrderLast constraints.");
        }
        return result;
    }
}
