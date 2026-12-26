using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace Frent.Native.Generator
{
    /// <summary>Diagnostics of the IJobEntity generator. Ids FNJE001..FNJE0xx.</summary>
    internal static class Diagnostics
    {
        private const string Category = "Frent.Native.JobEntity";

        private static DiagnosticDescriptor Error(string id, string title, string message)
            => new(id, title, message, Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor NotPartial = Error("FNJE001",
            "IJobEntity struct must be partial",
            "IJobEntity struct '{0}' must be declared 'partial' so that the generator can add its chunk loop, Run and ScheduleParallel");

        public static readonly DiagnosticDescriptor GenericJob = Error("FNJE002",
            "IJobEntity struct must not be generic",
            "IJobEntity struct '{0}' {1}; generic jobs are not supported (Burst needs a concrete job type), declare the job as a non-generic struct");

        public static readonly DiagnosticDescriptor ContainingNotPartial = Error("FNJE003",
            "Type containing an IJobEntity struct must be partial",
            "Type '{0}' contains IJobEntity struct '{1}' and must be declared 'partial' too");

        public static readonly DiagnosticDescriptor NoExecute = Error("FNJE004",
            "IJobEntity struct needs one Execute method",
            "IJobEntity struct '{0}' must declare exactly one instance method 'void Execute(...)' (found {1})");

        public static readonly DiagnosticDescriptor BadExecute = Error("FNJE005",
            "Invalid Execute method",
            "Execute of IJobEntity struct '{0}' {1}");

        public static readonly DiagnosticDescriptor ManagedParameter = Error("FNJE006",
            "Execute parameter type is managed",
            "Parameter '{0}' has type '{1}', which is not an unmanaged struct; IJobEntity parameters must be unmanaged components (no classes, strings, arrays or fields of those) so that the job stays Burst-compatible");

        public static readonly DiagnosticDescriptor UnsupportedParameter = Error("FNJE007",
            "Unsupported Execute parameter",
            "Parameter '{0}' of type '{1}' is not supported: {2}");

        public static readonly DiagnosticDescriptor ComponentByValue = Error("FNJE008",
            "Component parameter must be ref or in",
            "Component parameter '{0}' of type '{1}' must be passed by 'ref' (read-write) or 'in' (read-only)");

        public static readonly DiagnosticDescriptor TagParameter = Error("FNJE009",
            "Tag component cannot be an Execute parameter",
            "Parameter '{0}': '{1}' is a tag (zero-size) component and has no column to pass; remove the parameter and add [WithAll(typeof({1}))] to the job");

        public static readonly DiagnosticDescriptor DuplicateParameter = Error("FNJE010",
            "Component type passed twice",
            "Parameter '{0}': type '{1}' is already passed by another Execute parameter");

        public static readonly DiagnosticDescriptor BadAttributeType = Error("FNJE011",
            "Invalid type in a query attribute",
            "[{0}] lists '{1}', which is not an unmanaged component type");

        public static readonly DiagnosticDescriptor ParameterConflict = Error("FNJE012",
            "Execute parameter conflicts with a query attribute",
            "Parameter '{0}': type '{1}' is also listed in [{2}]; {3}");

        public static readonly DiagnosticDescriptor TooManyTypes = Error("FNJE013",
            "Too many types in one query list",
            "IJobEntity struct '{0}' puts {1} types in the query's {2} list; a QueryDesc list holds at most 16 types");

        public static readonly DiagnosticDescriptor ReadonlyOrRefStruct = Error("FNJE014",
            "IJobEntity struct must be a plain mutable struct",
            "IJobEntity struct '{0}' must not be a 'readonly struct' or a 'ref struct' (the generator adds mutable fields, and jobs are copied to worker threads)");

        public static readonly DiagnosticDescriptor UnsafeRequired = Error("FNJE015",
            "IJobEntity needs unsafe code",
            "IJobEntity struct '{0}' needs unsafe code: set <AllowUnsafeBlocks>true</AllowUnsafeBlocks> in the project (in Unity, tick 'Allow unsafe code' on the assembly definition)");

        public static readonly DiagnosticDescriptor ManagedField = new("FNJE016",
            "IJobEntity field is not Burst-compatible",
            "Field '{0}' of IJobEntity struct '{1}' has managed type '{2}'; the job then cannot be compiled by Burst or scheduled by the Unity glue (it still runs on .NET)",
            Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor UnityCannotReachJob = new("FNJE017",
            "Unity cannot register a private job",
            "IJobEntity struct '{0}' is private, so it cannot be registered with Unity's job system and would not run as Burst code; declare it (and the types around it) internal or public",
            Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor[] All =
        {
            NotPartial, GenericJob, ContainingNotPartial, NoExecute, BadExecute, ManagedParameter, UnsupportedParameter,
            ComponentByValue, TagParameter, DuplicateParameter, BadAttributeType, ParameterConflict, TooManyTypes,
            ReadonlyOrRefStruct, UnsafeRequired, ManagedField, UnityCannotReachJob,
        };

        private static readonly Dictionary<string, DiagnosticDescriptor> s_byId = Build();

        private static Dictionary<string, DiagnosticDescriptor> Build()
        {
            var d = new Dictionary<string, DiagnosticDescriptor>();
            foreach (DiagnosticDescriptor x in All) d[x.Id] = x;
            return d;
        }

        public static DiagnosticDescriptor ById(string id) => s_byId[id];
    }
}
