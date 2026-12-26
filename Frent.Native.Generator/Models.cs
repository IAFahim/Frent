using System;
using System.Collections;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace System.Runtime.CompilerServices
{
    // Lets records compile on netstandard2.0.
    internal static class IsExternalInit { }
}

namespace Frent.Native.Generator
{
    /// <summary>An immutable array with value equality, so that incremental pipeline steps can be cached.</summary>
    internal readonly struct EquatableArray<T> : IEquatable<EquatableArray<T>>, IEnumerable<T> where T : IEquatable<T>
    {
        private readonly T[]? _items;

        public EquatableArray(T[] items) => _items = items;

        public static EquatableArray<T> Empty => new(Array.Empty<T>());
        public int Length => _items?.Length ?? 0;
        public T this[int i] => _items![i];

        public bool Equals(EquatableArray<T> other)
        {
            T[] a = _items ?? Array.Empty<T>(), b = other._items ?? Array.Empty<T>();
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (!EqualityComparer<T>.Default.Equals(a[i], b[i])) return false;
            return true;
        }

        public override bool Equals(object? obj) => obj is EquatableArray<T> o && Equals(o);

        public override int GetHashCode()
        {
            int h = 17;
            if (_items != null)
                foreach (T item in _items) h = h * 31 + (item?.GetHashCode() ?? 0);
            return h;
        }

        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)(_items ?? Array.Empty<T>())).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    internal static class EquatableArrayExtensions
    {
        public static EquatableArray<T> ToEquatable<T>(this List<T> list) where T : IEquatable<T> => new(list.ToArray());
    }

    /// <summary>What an Execute parameter is.</summary>
    internal enum ParamKind
    {
        Component,
        Buffer,
        Entity,
        EntityIndexInQuery,
        ChunkIndexInQuery,
        EntityIndexInChunk,
    }

    /// <summary>How an Execute parameter is passed.</summary>
    internal enum PassKind
    {
        Value,
        Ref,
        In,
    }

    /// <summary>One Execute parameter. <see cref="TypeName"/> is the component (or buffer element) type, fully qualified.</summary>
    internal sealed record ParamModel(ParamKind Kind, PassKind Pass, string TypeName, int Slot)
    {
        /// <summary>True when the job writes the column (ref component, buffer not passed by in).</summary>
        public bool Writes => (Kind == ParamKind.Component && Pass == PassKind.Ref) || (Kind == ParamKind.Buffer && Pass != PassKind.In);
        public bool HasColumn => Kind == ParamKind.Component || Kind == ParamKind.Buffer;
    }

    /// <summary>A type that encloses the job (emitted as a partial declaration around it).</summary>
    internal sealed record ContainingTypeModel(string Keyword, string Name);

    /// <summary>A diagnostic with value equality (a <see cref="Location"/> is rebuilt from the path and spans).</summary>
    internal sealed record DiagnosticInfo(string Id, string FilePath, TextSpan Span, LinePositionSpan LineSpan, EquatableArray<string> Args)
    {
        public static DiagnosticInfo Create(DiagnosticDescriptor descriptor, Location? location, params string[] args)
        {
            if (location is null || !location.IsInSource)
                return new DiagnosticInfo(descriptor.Id, "", default, default, new EquatableArray<string>(args));
            FileLinePositionSpan line = location.GetLineSpan();
            return new DiagnosticInfo(descriptor.Id, line.Path, location.SourceSpan, line.Span, new EquatableArray<string>(args));
        }

        public Diagnostic ToDiagnostic()
        {
            DiagnosticDescriptor d = Diagnostics.ById(Id);
            Location loc = FilePath.Length == 0 ? Location.None : Location.Create(FilePath, Span, LineSpan);
            return Diagnostic.Create(d, loc, Args.Length == 0 ? Array.Empty<object>() : ToObjects(Args));
        }

        private static object[] ToObjects(EquatableArray<string> args)
        {
            var r = new object[args.Length];
            for (int i = 0; i < r.Length; i++) r[i] = args[i];
            return r;
        }
    }

    /// <summary>
    /// Everything the emitter needs about one IJobEntity struct. <c>VectorLoop</c> is the body of its vector kernel over the
    /// component parameters (<see cref="LaneEmitter"/>), or empty; <c>Burst</c> says that the job is built for Unity: the
    /// loop is written for its compiler, and the job is scheduled on its job system.
    /// </summary>
    internal sealed record JobModel(
        string Namespace,
        EquatableArray<ContainingTypeModel> Containing,
        string Name,
        string FullName,
        EquatableArray<ParamModel> Params,
        EquatableArray<string> WithAll,
        EquatableArray<string> WithNone,
        EquatableArray<string> WithAny,
        EquatableArray<string> WithDisabled,
        EquatableArray<string> WithPresent,
        int Options,
        bool HasOptions,
        EquatableArray<DiagnosticInfo> Diagnostics,
        DiagnosticInfo? UnsafeDiagnostic,
        EquatableArray<string> VectorLoop,
        bool Burst,
        UnityJobInfo Unity)
    {
        public bool HasErrors
        {
            get
            {
                foreach (DiagnosticInfo d in Diagnostics)
                    if (Generator.Diagnostics.ById(d.Id).DefaultSeverity == DiagnosticSeverity.Error) return true;
                return false;
            }
        }

        public bool UsesEntityIndexInQuery
        {
            get
            {
                foreach (ParamModel p in Params) if (p.Kind == ParamKind.EntityIndexInQuery) return true;
                return false;
            }
        }
    }
}
