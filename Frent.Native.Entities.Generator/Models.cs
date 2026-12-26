using System;
using System.Collections;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }
}

namespace Frent.Native.Entities.Generator
{
    internal readonly struct EquatableArray<T> : IEquatable<EquatableArray<T>>, IEnumerable<T> where T : IEquatable<T>
    {
        public readonly T[]? _items;
        public EquatableArray(T[] items) => _items = items;
        public static EquatableArray<T> Empty => new(Array.Empty<T>());
        public int Length => _items?.Length ?? 0;
        public T this[int i] => _items![i];

        public bool Contains(T item)
        {
            if (_items == null) return false;
            for (int i = 0; i < _items.Length; i++)
                if (EqualityComparer<T>.Default.Equals(_items[i], item)) return true;
            return false;
        }

        public bool Equals(EquatableArray<T> other)
        {
            T[] a = _items ?? Array.Empty<T>();
            T[] b = other._items ?? Array.Empty<T>();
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

    internal enum ParamKind
    {
        Component,
        RefRO,
        RefRW,
        EnabledRefRO,
        EnabledRefRW,
        Buffer,
        SharedComponent,
        Entity,
        EntityIndexInQuery,
        ChunkIndexInQuery,
        EntityIndexInChunk
    }

    internal enum PassKind
    {
        Value,
        Ref,
        In
    }

    internal sealed record ParamModel(ParamKind Kind, PassKind Pass, string TypeName, int HandleSlot, bool ChangeFilter)
    {
        public bool Writes => Kind switch
        {
            ParamKind.Component => Pass == PassKind.Ref,
            ParamKind.RefRW => true,
            ParamKind.EnabledRefRW => true,
            ParamKind.Buffer => Pass != PassKind.In,
            _ => false
        };

        public bool NeedsHandle => Kind is ParamKind.Component or ParamKind.RefRO or ParamKind.RefRW
            or ParamKind.EnabledRefRO or ParamKind.EnabledRefRW or ParamKind.Buffer or ParamKind.SharedComponent;

        public bool AddsToAll => NeedsHandle;
    }

    internal sealed record ContainingTypeModel(string Keyword, string Name);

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

    internal sealed record UnityJobModel(
        string Namespace,
        EquatableArray<ContainingTypeModel> Containing,
        string Name,
        EquatableArray<ParamModel> Params,
        EquatableArray<string> WithAll,
        EquatableArray<string> WithNone,
        EquatableArray<string> WithAbsent,
        EquatableArray<string> WithAny,
        EquatableArray<string> WithDisabled,
        EquatableArray<string> WithPresent,
        EquatableArray<string> WithChangeFilter,
        int Options,
        bool HasOptions,
        bool HasBeginEnd,
        EquatableArray<DiagnosticInfo> Diagnostics)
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

        public bool UsesEntity
        {
            get
            {
                foreach (ParamModel p in Params) if (p.Kind == ParamKind.Entity) return true;
                return false;
            }
        }
    }

    internal static class Diagnostics
    {
        private const string Category = "Frent.Native.Entities.Generator";

        private static DiagnosticDescriptor Error(string id, string title, string message)
            => new(id, title, message, Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor NotPartial = Error("FNUE001",
            "IJobEntity struct must be partial",
            "Unity.Entities.IJobEntity struct '{0}' must be declared 'partial'");

        public static readonly DiagnosticDescriptor ContainingNotPartial = Error("FNUE002",
            "Containing type must be partial",
            "Type '{0}' containing IJobEntity struct '{1}' must be declared 'partial'");

        public static readonly DiagnosticDescriptor NoExecute = Error("FNUE003",
            "IJobEntity struct needs one Execute method",
            "IJobEntity struct '{0}' must declare exactly one instance method 'void Execute(...)' (found {1})");

        public static readonly DiagnosticDescriptor BadExecute = Error("FNUE004",
            "Invalid Execute method",
            "Execute of IJobEntity struct '{0}' {1}");

        public static readonly DiagnosticDescriptor UnsupportedParam = Error("FNUE005",
            "Unsupported Execute parameter",
            "Parameter '{0}' of type '{1}' is not supported: {2}");

        public static readonly DiagnosticDescriptor GenericJob = Error("FNUE006",
            "IJobEntity struct must not be generic",
            "IJobEntity struct '{0}' must not be generic");

        public static DiagnosticDescriptor ById(string id) => id switch
        {
            "FNUE001" => NotPartial,
            "FNUE002" => ContainingNotPartial,
            "FNUE003" => NoExecute,
            "FNUE004" => BadExecute,
            "FNUE005" => UnsupportedParam,
            "FNUE006" => GenericJob,
            _ => UnsupportedParam
        };
    }
}
