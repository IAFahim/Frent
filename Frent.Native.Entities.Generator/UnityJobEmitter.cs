using System.Collections.Generic;
using System.Text;

namespace Frent.Native.Entities.Generator
{
    internal static class UnityJobEmitter
    {
        private const string E = "global::Unity.Entities.";
        private const string F = "global::Frent.Native.";
        private const string J = "global::Unity.Jobs.";
        private const string B = "global::Unity.Burst.Intrinsics.";
        private const string C = "global::Unity.Collections.";

        public static string HintName(UnityJobModel m)
        {
            var sb = new StringBuilder();
            if (m.Namespace.Length > 0) sb.Append(m.Namespace).Append('.');
            foreach (ContainingTypeModel c in m.Containing) sb.Append(c.Name).Append('.');
            sb.Append(m.Name).Append(".UnityJobEntity.g.cs");
            return sb.ToString();
        }

        public static string Emit(UnityJobModel m)
        {
            var w = new Writer();
            w.Line("#nullable disable");
            w.Line("#pragma warning disable CS1591");
            w.Line("#pragma warning disable CS0649");
            if (m.Namespace.Length > 0)
            {
                w.Line("namespace " + m.Namespace);
                w.Open();
            }
            foreach (ContainingTypeModel c in m.Containing)
            {
                w.Line(c.Keyword + " " + c.Name);
                w.Open();
            }

            EmitJob(w, m);

            foreach (ContainingTypeModel _ in m.Containing) w.Close();
            if (m.Namespace.Length > 0) w.Close();
            return w.ToString();
        }

        private static string CT(string type) => $"{F}ComponentType<{type}>.Value";

        private static void EmitJob(Writer w, UnityJobModel m)
        {
            var handleKinds = new Dictionary<int, (ParamKind Kind, string Type, bool Writes)>();
            foreach (ParamModel p in m.Params)
            {
                if (!p.NeedsHandle) continue;
                ParamKind hKind = p.Kind switch
                {
                    ParamKind.Buffer => ParamKind.Buffer,
                    ParamKind.SharedComponent => ParamKind.SharedComponent,
                    _ => ParamKind.Component
                };
                if (handleKinds.TryGetValue(p.HandleSlot, out var cur))
                    handleKinds[p.HandleSlot] = (cur.Kind, cur.Type, cur.Writes || p.Writes);
                else
                    handleKinds[p.HandleSlot] = (hKind, p.TypeName, p.Writes);
            }

            bool eiq = m.UsesEntityIndexInQuery;
            bool usesEntity = m.UsesEntity;

            w.Line($"unsafe partial struct {m.Name} : {E}IJobChunk");
            w.Open();

            w.Line($"public static class __FrentJobQuerySlot_{m.Name}");
            w.Open();
            w.Line($"public static readonly int Slot = {E}InternalJobEntityRuntime.AllocateSlot();");
            w.Line($"public static {F}QueryDesc BuildDesc()");
            w.Open();
            w.Line($"var d = default({F}QueryDesc);");
            var all = new List<string>();
            foreach (ParamModel p in m.Params)
            {
                if (p.AddsToAll && !m.WithDisabled.Contains(p.TypeName) && !m.WithPresent.Contains(p.TypeName) && !all.Contains(p.TypeName))
                    all.Add(p.TypeName);
            }
            foreach (string t in m.WithAll) if (!all.Contains(t)) all.Add(t);
            foreach (string t in all) w.Line($"d.AddAll({CT(t)});");
            foreach (string t in m.WithNone) w.Line($"d.AddNone({CT(t)});");
            foreach (string t in m.WithAbsent) w.Line($"d.AddAbsent({CT(t)});");
            foreach (string t in m.WithAny) w.Line($"d.AddAny({CT(t)});");
            foreach (string t in m.WithDisabled) w.Line($"d.AddDisabled({CT(t)});");
            foreach (string t in m.WithPresent) w.Line($"d.AddPresent({CT(t)});");
            foreach (string t in m.WithChangeFilter) w.Line($"d.AddChangeFilter({CT(t)});");
            if (m.HasOptions)
            {
                w.Line($"{F}QueryOptions opts = {F}QueryOptions.Default;");
                if ((m.Options & 8) != 0) w.Line($"opts |= {F}QueryOptions.IgnoreEnabledState;");
                if ((m.Options & 1) != 0) w.Line($"opts |= {F}QueryOptions.IncludePrefab;");
                if ((m.Options & 2) != 0) w.Line($"opts |= {F}QueryOptions.IncludeDisabled;");
                w.Line("d.Options = opts;");
            }
            w.Line("return d;");
            w.Close();
            w.Close();

            w.Line($"public struct __FrentHandles_{m.Name}");
            w.Open();
            if (usesEntity) w.Line($"public {E}EntityTypeHandle EntityHandle;");
            foreach (var kv in handleKinds)
            {
                string field = kv.Value.Kind switch
                {
                    ParamKind.Buffer => $"{E}BufferTypeHandle<{kv.Value.Type}> H{kv.Key};",
                    ParamKind.SharedComponent => $"{E}SharedComponentTypeHandle<{kv.Value.Type}> H{kv.Key};",
                    _ => $"{E}ComponentTypeHandle<{kv.Value.Type}> H{kv.Key};"
                };
                w.Line("public " + field);
            }
            if (eiq) w.Line($"[{C}ReadOnly] public {C}NativeArray<int> BaseIndices;");
            w.Line($"public void Init(in {E}EntityQuery q)");
            w.Open();
            w.Line($"var em = {E}InternalJobEntityRuntime.GetEntityManager(in q);");
            if (usesEntity) w.Line("EntityHandle = em.GetEntityTypeHandle();");
            foreach (var kv in handleKinds)
            {
                string ro = kv.Value.Writes ? "false" : "true";
                string init = kv.Value.Kind switch
                {
                    ParamKind.Buffer => $"em.GetBufferTypeHandle<{kv.Value.Type}>({ro});",
                    ParamKind.SharedComponent => $"em.GetSharedComponentTypeHandle<{kv.Value.Type}>();",
                    _ => $"em.GetComponentTypeHandle<{kv.Value.Type}>({ro});"
                };
                w.Line($"H{kv.Key} = {init}");
            }
            w.Close();
            w.Close();

            w.Line($"public struct __FrentChunkWrapper_{m.Name} : {E}IJobChunk");
            w.Open();
            w.Line($"public {m.Name} Job;");
            w.Line($"public __FrentHandles_{m.Name} Handles;");
            w.Line("[global::System.Runtime.CompilerServices.SkipLocalsInit]");
            w.Line($"public void Execute(in {E}ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in {B}v128 chunkEnabledMask)");
            w.Open();
            if (m.HasBeginEnd)
            {
                w.Line("bool __exec = Job.OnChunkBegin(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);");
                w.Line("if (!__exec) { Job.OnChunkEnd(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask, false); return; }");
            }
            if (usesEntity)
                w.Line($"var __entities = chunk.GetEntityDataPtrRO(Handles.EntityHandle);");
            var emittedPtrs = new HashSet<int>();
            foreach (ParamModel p in m.Params)
            {
                if (!p.NeedsHandle || !emittedPtrs.Add(p.HandleSlot)) continue;
                bool isWritten = handleKinds[p.HandleSlot].Writes;
                if (handleKinds[p.HandleSlot].Kind == ParamKind.Component)
                {
                    if (isWritten)
                        w.Line($"var __c{p.HandleSlot} = ({p.TypeName}*)chunk.GetRequiredComponentDataPtrRW(ref Handles.H{p.HandleSlot});");
                    else
                        w.Line($"var __c{p.HandleSlot} = ({p.TypeName}*)chunk.GetRequiredComponentDataPtrRO(ref Handles.H{p.HandleSlot});");
                }
                else if (handleKinds[p.HandleSlot].Kind == ParamKind.Buffer)
                {
                    w.Line(isWritten
                        ? $"var __b{p.HandleSlot} = chunk.GetBufferAccessorRW(ref Handles.H{p.HandleSlot});"
                        : $"var __b{p.HandleSlot} = chunk.GetBufferAccessorRO(ref Handles.H{p.HandleSlot});");
                }
                else if (handleKinds[p.HandleSlot].Kind == ParamKind.SharedComponent)
                {
                    w.Line($"var __s{p.HandleSlot} = chunk.GetSharedComponent(Handles.H{p.HandleSlot});");
                }
            }
            var emittedMasks = new HashSet<int>();
            foreach (ParamModel p in m.Params)
            {
                if (p.Kind is ParamKind.EnabledRefRO or ParamKind.EnabledRefRW && emittedMasks.Add(p.HandleSlot))
                    w.Line($"var __m{p.HandleSlot} = chunk.GetEnabledMask(ref Handles.H{p.HandleSlot});");
            }

            w.Line("int __count = chunk.Count;");
            if (eiq) w.Line("int __eiq = Handles.BaseIndices[unfilteredChunkIndex];");
            w.Line($"var __job = Job;");
            w.Line("if (!useEnabledMask)");
            w.Open();
            w.Line("int __i = 0;");
            w.Line("int __unrollEnd = __count - 3;");
            w.Line("for (; __i < __unrollEnd; __i += 4)");
            w.Open();
            int __btCounter = 0;
            for (int u = 0; u < 4; u++)
            {
                string idx = u == 0 ? "__i" : $"__i + {u}";
                EmitCall(w, m, idx, eiq ? $"__eiq + {idx}" : null, ref __btCounter);
            }
            w.Close();
            w.Line("for (; __i < __count; __i++)");
            w.Open();
            int __btTail = 0;
            EmitCall(w, m, "__i", eiq ? "__eiq + __i" : null, ref __btTail);
            w.Close();
            w.Close();
            w.Line("else");
            w.Open();
            w.Line($"var __en = new {E}ChunkEntityEnumerator(true, chunkEnabledMask, __count);");
            w.Line("while (__en.NextEntityIndexBatch(out int __bs, out int __bc))");
            w.Open();
            w.Line("int __be = __bs + __bc;");
            w.Line("for (int __i = __bs; __i < __be; __i++)");
            w.Open();
            int __btMask = 0;
            EmitCall(w, m, "__i", eiq ? "__eiq++" : null, ref __btMask);
            w.Close();
            w.Close();
            w.Close();
            w.Line("Job = __job;");
            if (m.HasBeginEnd)
                w.Line("Job.OnChunkEnd(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask, true);");
            w.Close();
            w.Close();

            w.Line($"public void Execute(in {E}ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in {B}v128 chunkEnabledMask) {{ }}");

            w.Line($"private static __FrentChunkWrapper_{m.Name} __BuildWrapper({m.Name} job, in {E}EntityQuery query)");
            w.Open();
            w.Line($"var h = default(__FrentHandles_{m.Name});");
            w.Line("h.Init(in query);");
            if (eiq) w.Line($"h.BaseIndices = {E}InternalJobEntityRuntime.BuildBaseEntityIndices(query);");
            w.Line($"return new __FrentChunkWrapper_{m.Name} {{ Job = job, Handles = h }};");
            w.Close();

            EmitSchedules(w, m, eiq);

            w.Close();
        }

        private static void EmitSchedules(Writer w, UnityJobModel m, bool eiq)
        {
            string dispBase = eiq
                ? "var __w = __BuildWrapper(this, in query); try { {CALL}; } finally { if (__w.Handles.BaseIndices.IsCreated) __w.Handles.BaseIndices.Dispose(); }"
                : "var __w = __BuildWrapper(this, in query); {CALL};";

            w.Line($"public void Run({E}EntityQuery query)");
            w.Open();
            string runCall = $"{E}JobChunkExtensions.RunByRef(ref __w, query)";
            w.Line(dispBase.Replace("{CALL}", runCall));
            w.Line("this = __w.Job;");
            w.Close();
            w.Line($"public void RunByRef({E}EntityQuery query) => Run(query);");
            w.Line($"public void Run()");
            w.Open();
            w.Line($"ref var __s = ref {E}InternalJobEntityRuntime.CurrentState();");
            w.Line($"var __q = {E}InternalJobEntityRuntime.GetOrCreateCachedQuery(ref __s, __FrentJobQuerySlot_{m.Name}.Slot, __FrentJobQuerySlot_{m.Name}.BuildDesc());");
            w.Line("Run(__q);");
            w.Close();
            w.Line($"public void RunByRef() => Run();");

            w.Line($"public {J}JobHandle Schedule({E}EntityQuery query, {J}JobHandle dependsOn)");
            w.Open();
            w.Line($"var __w = __BuildWrapper(this, in query);");
            w.Line($"var __h = {E}JobChunkExtensions.ScheduleByRef(ref __w, query, dependsOn);");
            if (eiq) w.Line("if (__w.Handles.BaseIndices.IsCreated) __h = __w.Handles.BaseIndices.Dispose(__h);");
            w.Line("return __h;");
            w.Close();
            w.Line($"public {J}JobHandle ScheduleByRef({E}EntityQuery query, {J}JobHandle dependsOn) => Schedule(query, dependsOn);");

            w.Line($"public {J}JobHandle Schedule({E}EntityQuery query)");
            w.Open();
            w.Line($"ref var __s = ref {E}InternalJobEntityRuntime.CurrentState();");
            w.Line($"var __h = Schedule(query, __s.Dependency);");
            w.Line("__s.Dependency = __h;");
            w.Line("return __h;");
            w.Close();
            w.Line($"public {J}JobHandle ScheduleByRef({E}EntityQuery query) => Schedule(query);");

            w.Line($"public {J}JobHandle Schedule({J}JobHandle dependsOn)");
            w.Open();
            w.Line($"ref var __s = ref {E}InternalJobEntityRuntime.CurrentState();");
            w.Line($"var __q = {E}InternalJobEntityRuntime.GetOrCreateCachedQuery(ref __s, __FrentJobQuerySlot_{m.Name}.Slot, __FrentJobQuerySlot_{m.Name}.BuildDesc());");
            w.Line("return Schedule(__q, dependsOn);");
            w.Close();
            w.Line($"public {J}JobHandle ScheduleByRef({J}JobHandle dependsOn) => Schedule(dependsOn);");

            w.Line($"public {J}JobHandle Schedule()");
            w.Open();
            w.Line($"ref var __s = ref {E}InternalJobEntityRuntime.CurrentState();");
            w.Line($"var __q = {E}InternalJobEntityRuntime.GetOrCreateCachedQuery(ref __s, __FrentJobQuerySlot_{m.Name}.Slot, __FrentJobQuerySlot_{m.Name}.BuildDesc());");
            w.Line("var __h = Schedule(__q, __s.Dependency);");
            w.Line("__s.Dependency = __h;");
            w.Line("return __h;");
            w.Close();
            w.Line($"public {J}JobHandle ScheduleByRef() => Schedule();");

            w.Line($"public {J}JobHandle ScheduleParallel({E}EntityQuery query, {J}JobHandle dependsOn)");
            w.Open();
            w.Line($"var __w = __BuildWrapper(this, in query);");
            w.Line($"var __h = {E}JobChunkExtensions.ScheduleParallelByRef(ref __w, query, dependsOn);");
            if (eiq) w.Line("if (__w.Handles.BaseIndices.IsCreated) __h = __w.Handles.BaseIndices.Dispose(__h);");
            w.Line("return __h;");
            w.Close();
            w.Line($"public {J}JobHandle ScheduleParallelByRef({E}EntityQuery query, {J}JobHandle dependsOn) => ScheduleParallel(query, dependsOn);");

            w.Line($"public {J}JobHandle ScheduleParallel({E}EntityQuery query)");
            w.Open();
            w.Line($"ref var __s = ref {E}InternalJobEntityRuntime.CurrentState();");
            w.Line("var __h = ScheduleParallel(query, __s.Dependency);");
            w.Line("__s.Dependency = __h;");
            w.Line("return __h;");
            w.Close();
            w.Line($"public {J}JobHandle ScheduleParallelByRef({E}EntityQuery query) => ScheduleParallel(query);");

            w.Line($"public {J}JobHandle ScheduleParallel({J}JobHandle dependsOn)");
            w.Open();
            w.Line($"ref var __s = ref {E}InternalJobEntityRuntime.CurrentState();");
            w.Line($"var __q = {E}InternalJobEntityRuntime.GetOrCreateCachedQuery(ref __s, __FrentJobQuerySlot_{m.Name}.Slot, __FrentJobQuerySlot_{m.Name}.BuildDesc());");
            w.Line("return ScheduleParallel(__q, dependsOn);");
            w.Close();
            w.Line($"public {J}JobHandle ScheduleParallelByRef({J}JobHandle dependsOn) => ScheduleParallel(dependsOn);");

            w.Line($"public {J}JobHandle ScheduleParallel()");
            w.Open();
            w.Line($"ref var __s = ref {E}InternalJobEntityRuntime.CurrentState();");
            w.Line($"var __q = {E}InternalJobEntityRuntime.GetOrCreateCachedQuery(ref __s, __FrentJobQuerySlot_{m.Name}.Slot, __FrentJobQuerySlot_{m.Name}.BuildDesc());");
            w.Line("var __h = ScheduleParallel(__q, __s.Dependency);");
            w.Line("__s.Dependency = __h;");
            w.Line("return __h;");
            w.Close();
            w.Line($"public {J}JobHandle ScheduleParallelByRef() => ScheduleParallel();");
        }

        private static void EmitCall(Writer w, UnityJobModel m, string idx, string? eiqExpr, ref int tmp)
        {
            var args = new List<string>();
            foreach (ParamModel p in m.Params)
            {
                switch (p.Kind)
                {
                    case ParamKind.Component:
                        args.Add(p.Pass switch
                        {
                            PassKind.Ref => $"ref __c{p.HandleSlot}[{idx}]",
                            PassKind.In => $"in __c{p.HandleSlot}[{idx}]",
                            _ => $"__c{p.HandleSlot}[{idx}]"
                        });
                        break;
                    case ParamKind.RefRO:
                        args.Add($"new {E}RefRO<{p.TypeName}>(__c{p.HandleSlot} + ({idx}))");
                        break;
                    case ParamKind.RefRW:
                        args.Add($"new {E}RefRW<{p.TypeName}>(__c{p.HandleSlot} + ({idx}))");
                        break;
                    case ParamKind.EnabledRefRO:
                        args.Add($"__m{p.HandleSlot}.GetEnabledRefRO<{p.TypeName}>({idx})");
                        break;
                    case ParamKind.EnabledRefRW:
                        args.Add($"__m{p.HandleSlot}.GetEnabledRefRW<{p.TypeName}>({idx})");
                        break;
                    case ParamKind.Buffer:
                        if (p.Pass == PassKind.Ref)
                        {
                            string v = $"__bt{tmp++}";
                            w.Line($"var {v} = __b{p.HandleSlot}[{idx}];");
                            args.Add($"ref {v}");
                        }
                        else if (p.Pass == PassKind.In)
                        {
                            string v = $"__bt{tmp++}";
                            w.Line($"var {v} = __b{p.HandleSlot}[{idx}];");
                            args.Add($"in {v}");
                        }
                        else
                        {
                            args.Add($"__b{p.HandleSlot}[{idx}]");
                        }
                        break;
                    case ParamKind.SharedComponent:
                        args.Add(p.Pass == PassKind.In ? $"in __s{p.HandleSlot}" : $"__s{p.HandleSlot}");
                        break;
                    case ParamKind.Entity:
                        args.Add(p.Pass == PassKind.In ? $"in __entities[{idx}]" : $"__entities[{idx}]");
                        break;
                    case ParamKind.ChunkIndexInQuery:
                        args.Add("unfilteredChunkIndex");
                        break;
                    case ParamKind.EntityIndexInChunk:
                        args.Add(idx);
                        break;
                    case ParamKind.EntityIndexInQuery:
                        args.Add(eiqExpr!);
                        break;
                }
            }
            w.Line("__job.Execute(" + string.Join(", ", args) + ");");
        }

        private sealed class Writer
        {
            private readonly StringBuilder _sb = new();
            private int _indent;

            public void Line(string text = "")
            {
                if (text.Length > 0) _sb.Append(' ', _indent * 4).Append(text);
                _sb.Append('\n');
            }

            public void Open() { Line("{"); _indent++; }
            public void Close() { _indent--; Line("}"); }
            public override string ToString() => _sb.ToString();
        }
    }
}
