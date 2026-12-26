using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace Frent.Native.UnityBridge.EditorTools
{
    /// <summary>One line of an entity's data: a component when <see cref="Depth"/> is 0, a field of the line above otherwise.</summary>
    public readonly struct DataLine
    {
        public readonly int Depth;
        public readonly string Name;
        public readonly string Value;

        /// <summary>The entity that the value names, or <see cref="Entity.Null"/>.</summary>
        public readonly Entity Entity;

        public DataLine(int depth, string name, string value, Entity entity = default)
        {
            Depth = depth;
            Name = name;
            Value = value;
            Entity = entity;
        }

        public override string ToString() => new string(' ', Depth * 2) + Name + (Value.Length == 0 ? "" : ": " + Value);
    }

    /// <summary>What the Editor shows of a world, as plain data: archetypes, rows and component values. Main thread only.</summary>
    public static unsafe class WorldInspection
    {
        const int MaxDepth = 6;
        const int MaxBufferElements = 32;

        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly Dictionary<int, ComponentReader> s_readers = new Dictionary<int, ComponentReader>();
        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly Dictionary<Type, FieldInfo[]> s_fields = new Dictionary<Type, FieldInfo[]>();

        // ---- archetypes

        /// <summary>The type names of <paramref name="archetype"/>, in alphabetical order.</summary>
        public static string[] ComponentNames(Archetype archetype)
        {
            var names = new string[archetype.ComponentCount];
            for (int i = 0; i < names.Length; i++)
                names[i] = NameOf(archetype.GetComponentType(i));
            Array.Sort(names, StringComparer.Ordinal);
            return names;
        }

        /// <summary>The C# name of a component type, without its namespace.</summary>
        public static string NameOf(ComponentType type) => NameOf(DataTypeOf(type));

        /// <summary>
        /// Collects the archetypes whose components match every word of <paramref name="search"/> (part of a type name, in
        /// any case), the ones with the most entities first. Empty archetypes are left out.
        /// </summary>
        public static void FindArchetypes(NativeWorld world, string search, List<Archetype> result)
        {
            result.Clear();
            string[] words = (search ?? "").Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < world.ArchetypeCount; i++)
            {
                Archetype archetype = world.GetArchetype(i);
                if (archetype.EntityCount > 0 && Matches(archetype, words))
                    result.Add(archetype);
            }
            result.Sort((a, b) => a.EntityCount != b.EntityCount ? b.EntityCount.CompareTo(a.EntityCount) : a.Index.CompareTo(b.Index));
        }

        static bool Matches(Archetype archetype, string[] words)
        {
            foreach (string word in words)
            {
                bool found = false;
                for (int i = 0; i < archetype.ComponentCount && !found; i++)
                    found = NameOf(archetype.GetComponentType(i)).IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!found)
                    return false;
            }
            return true;
        }

        // ---- entities

        /// <summary>The entity at <paramref name="position"/>, counting through the archetype's chunks; Null past the end.</summary>
        public static Entity EntityAt(Archetype archetype, int position)
        {
            for (int c = 0; c < archetype.ChunkCount && position >= 0; c++)
            {
                ChunkView chunk = archetype.GetChunk(c);
                if (position < chunk.Count)
                    return chunk.Entities[position];
                position -= chunk.Count;
            }
            return Entity.Null;
        }

        /// <summary>The living entity with this index, or Null.</summary>
        public static Entity EntityWithIndex(NativeWorld world, int entityIndex)
        {
            for (int a = 0; a < world.ArchetypeCount; a++)
            {
                Archetype archetype = world.GetArchetype(a);
                for (int c = 0; c < archetype.ChunkCount; c++)
                {
                    ChunkView chunk = archetype.GetChunk(c);
                    int row = RowOf(in chunk, entityIndex);
                    if (row >= 0)
                        return chunk.Entities[row];
                }
            }
            return Entity.Null;
        }

        static int RowOf(in ChunkView chunk, int entityIndex)
        {
            int* indices = chunk.Entities.Indices;
            for (int row = 0; row < chunk.Count; row++)
                if (indices[row] == entityIndex)
                    return row;
            return -1;
        }

        /// <summary>
        /// Reads everything <paramref name="entity"/> has into <paramref name="lines"/>, after the jobs that write its
        /// components. False, and no lines, when the entity does not exist.
        /// </summary>
        public static bool ReadEntity(NativeWorld world, Entity entity, List<DataLine> lines)
        {
            lines.Clear();
            if (!world.Exists(entity))
                return false;
            Archetype archetype = world.GetArchetype(entity);
            var access = default(ComponentAccess);
            for (int i = 0; i < archetype.ComponentCount; i++)
                access.AddRead(archetype.GetComponentType(i));
            world.CompleteJobs(in access);

            for (int c = 0; c < archetype.ChunkCount; c++)
            {
                ChunkView chunk = archetype.GetChunk(c);
                int row = RowOf(in chunk, entity.Index);
                if (row < 0)
                    continue;
                var types = new ComponentType[archetype.ComponentCount];
                for (int i = 0; i < types.Length; i++)
                    types[i] = archetype.GetComponentType(i);
                Array.Sort(types, (a, b) => string.CompareOrdinal(NameOf(a), NameOf(b)));
                foreach (ComponentType type in types)
                    ReadComponent(in chunk, row, type, lines);
                return true;
            }
            return false;
        }

        static void ReadComponent(in ChunkView chunk, int row, ComponentType type, List<DataLine> lines)
        {
            string state = "";
            if (type.IsShared)
                state = "shared";
            else if (type.IsChunkComponent)
                state = "one per chunk";
            else if (type.IsEnableable && !chunk.IsComponentEnabled(type, row))
                state = "disabled";
            else if (type.IsTag)
                state = "tag";

            if (type.ElementSize == 0)
            {
                lines.Add(new DataLine(0, NameOf(type), state));
                return;
            }
            ComponentReader reader = ReaderOf(type);
            if (!type.IsBuffer)
            {
                object value = reader.Read(in chunk, row, type);
                lines.Add(new DataLine(0, NameOf(type), state));
                AddFields(value, 1, lines);
                return;
            }

            int count = reader.BufferLength(in chunk, row, type);
            string length = count == 1 ? "1 element" : count.ToString(CultureInfo.InvariantCulture) + " elements";
            lines.Add(new DataLine(0, NameOf(type), state.Length == 0 ? length : length + ", " + state));
            for (int i = 0; i < Math.Min(count, MaxBufferElements); i++)
                AddValue("[" + i.ToString(CultureInfo.InvariantCulture) + "]", reader.ReadElement(in chunk, row, type, i), 1, lines);
            if (count > MaxBufferElements)
                lines.Add(new DataLine(1, "…", (count - MaxBufferElements).ToString(CultureInfo.InvariantCulture) + " more"));
        }

        // ---- values

        static void AddFields(object value, int depth, List<DataLine> lines)
        {
            foreach (FieldInfo field in FieldsOf(value.GetType()))
                AddValue(NameOf(field), field.GetValue(value), depth, lines);
        }

        static void AddValue(string name, object value, int depth, List<DataLine> lines)
        {
            if (value is Entity entity)
            {
                lines.Add(new DataLine(depth, name, entity == Entity.Null ? "Null" : NameOf(entity), entity));
                return;
            }
            Type type = value.GetType();
            // a type that says how it reads (float3, quaternion, a fixed string) gets one line
            if (type.IsPrimitive || type.IsEnum || type.IsPointer || value is Pointer || depth >= MaxDepth || FieldsOf(type).Length == 0
                || type.GetMethod(nameof(ToString), Type.EmptyTypes).DeclaringType != typeof(ValueType))
            {
                lines.Add(new DataLine(depth, name, TextOf(value)));
                return;
            }
            lines.Add(new DataLine(depth, name, ""));
            AddFields(value, depth + 1, lines);
        }

        static string TextOf(object value)
        {
            switch (value)
            {
                case float number: return number.ToString("0.######", CultureInfo.InvariantCulture);
                case double number: return number.ToString("0.############", CultureInfo.InvariantCulture);
                case Pointer pointer: return "0x" + ((long)Pointer.Unbox(pointer)).ToString("x", CultureInfo.InvariantCulture);
                case IFormattable formattable: return formattable.ToString(null, CultureInfo.InvariantCulture);
                default: return value.ToString();
            }
        }

        /// <summary>An entity as the Editor writes it: index and version.</summary>
        public static string NameOf(Entity entity)
            => "Entity (" + entity.Index.ToString(CultureInfo.InvariantCulture) + ":" + entity.Version.ToString(CultureInfo.InvariantCulture) + ")";

        static string NameOf(FieldInfo field)
        {
            string name = field.Name;
            if (name.StartsWith("<", StringComparison.Ordinal)) // the field behind an auto-property
                name = name.Substring(1, name.IndexOf('>') - 1);
            return name;
        }

        static string NameOf(Type type)
        {
            if (type == null)
                return "?";
            if (!type.IsGenericType)
                return type.Name;
            var name = new StringBuilder(type.Name.Split('`')[0]).Append('<');
            Type[] arguments = type.GetGenericArguments();
            for (int i = 0; i < arguments.Length; i++)
                name.Append(i == 0 ? "" : ", ").Append(NameOf(arguments[i]));
            return name.Append('>').ToString();
        }

        static FieldInfo[] FieldsOf(Type type)
        {
            if (!s_fields.TryGetValue(type, out FieldInfo[] fields))
                s_fields.Add(type, fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic));
            return fields;
        }

        // ---- typed reads

        static Type DataTypeOf(ComponentType type)
        {
            Type managed = ComponentType.GetManagedType(type.TypeIndex);
            // shared and chunk components may be registered under a key type around the data type
            bool key = managed != null && (type.IsShared || type.IsChunkComponent) && managed.IsGenericType && managed.Namespace == typeof(ComponentType).Namespace;
            return key ? managed.GetGenericArguments()[0] : managed;
        }

        static ComponentReader ReaderOf(ComponentType type)
        {
            if (!s_readers.TryGetValue(type.TypeIndex, out ComponentReader reader))
                s_readers.Add(type.TypeIndex, reader = (ComponentReader)Activator.CreateInstance(typeof(ComponentReader<>).MakeGenericType(DataTypeOf(type))));
            return reader;
        }

        abstract class ComponentReader
        {
            public abstract object Read(in ChunkView chunk, int row, ComponentType type);
            public abstract int BufferLength(in ChunkView chunk, int row, ComponentType type);
            public abstract object ReadElement(in ChunkView chunk, int row, ComponentType type, int element);
        }

        sealed class ComponentReader<T> : ComponentReader where T : unmanaged
        {
            public override object Read(in ChunkView chunk, int row, ComponentType type)
                => type.IsShared ? chunk.GetSharedComponent<T>(type)
                    : type.IsChunkComponent ? *chunk.GetChunkComponentPtr<T>(type)
                    : chunk.GetComponents<T>(type)[row];

            public override int BufferLength(in ChunkView chunk, int row, ComponentType type) => chunk.GetBufferAccessor<T>(type)[row].Length;

            public override object ReadElement(in ChunkView chunk, int row, ComponentType type, int element) => chunk.GetBufferAccessor<T>(type)[row][element];
        }
    }
}
