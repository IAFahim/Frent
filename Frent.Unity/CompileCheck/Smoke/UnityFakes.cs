using System;
using System.Runtime.InteropServices;

// Working stand-ins for the Unity APIs the glue and its EditMode tests call, for a .NET smoke run only. Jobs run on the
// calling thread when they are completed; there is no Burst, and the job safety system is a model (FakeSafety).
namespace UnityEngine
{
    public class Object
    {
        public string name { get; set; } = "";
        public static void Destroy(Object obj) { }
        public static void DestroyImmediate(Object obj) { }
    }

    public class GameObject : Object
    {
        public GameObject(string name) { }
        public T AddComponent<T>() where T : Component => throw new NotSupportedException();
        public T GetComponent<T>() => throw new NotSupportedException();
    }

    public class Component : Object { public GameObject gameObject => null; }
    public class Behaviour : Component { public bool enabled { get; set; } }
    public class MonoBehaviour : Behaviour { }

    [AttributeUsage(AttributeTargets.Field)] public sealed class SerializeField : Attribute { }
    public abstract class PropertyAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = true)] public sealed class TooltipAttribute : PropertyAttribute { public TooltipAttribute(string tooltip) { } }
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = true)] public sealed class HeaderAttribute : PropertyAttribute { public HeaderAttribute(string header) { } }
    [AttributeUsage(AttributeTargets.Field)] public sealed class MinAttribute : PropertyAttribute { public MinAttribute(float min) { } }
    [AttributeUsage(AttributeTargets.Class)] public sealed class DefaultExecutionOrder : Attribute { public DefaultExecutionOrder(int order) { } }
    [AttributeUsage(AttributeTargets.Class)] public sealed class DisallowMultipleComponent : Attribute { }
    [AttributeUsage(AttributeTargets.Class)] public sealed class AddComponentMenu : Attribute { public AddComponentMenu(string menuName) { } }
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)] public sealed class RequireComponent : Attribute { public RequireComponent(Type requiredComponent) { } }

    public enum RuntimeInitializeLoadType { AfterSceneLoad, BeforeSceneLoad, AfterAssembliesLoaded, BeforeSplashScreen, SubsystemRegistration }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute() { }
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType loadType) { }
    }

    public static class Debug
    {
        public static void Log(object message) => Console.WriteLine(message);
        public static void LogWarning(object message) => Console.WriteLine("warning: " + message);
        public static void LogError(object message) => Console.WriteLine("error: " + message);
        public static void LogException(Exception exception) => Console.WriteLine("exception: " + exception);
    }

    public static class Application { public static bool isPlaying => false; }

    public struct Mathf
    {
        public static float Sin(float f) => (float)Math.Sin(f);
        public static float Cos(float f) => (float)Math.Cos(f);
    }

    public static class Time
    {
        public static float deltaTime => 1f / 60f;
        public static float realtimeSinceStartup => (float)Environment.TickCount64 / 1000f;
    }
}

namespace UnityEngine.LowLevel
{
    public struct PlayerLoopSystem
    {
        public delegate void UpdateFunction();
        public Type type;
        public PlayerLoopSystem[] subSystemList;
        public UpdateFunction updateDelegate;
        public IntPtr updateFunction;
        public IntPtr loopConditionFunction;
    }

    public class PlayerLoop
    {
        static PlayerLoopSystem current = GetDefaultPlayerLoop();

        public static PlayerLoopSystem GetDefaultPlayerLoop() => new PlayerLoopSystem
        {
            subSystemList = new[]
            {
                new PlayerLoopSystem { type = typeof(UnityEngine.PlayerLoop.Update), subSystemList = new PlayerLoopSystem[0] },
                new PlayerLoopSystem { type = typeof(UnityEngine.PlayerLoop.PostLateUpdate), subSystemList = new PlayerLoopSystem[0] },
            },
        };

        public static PlayerLoopSystem GetCurrentPlayerLoop() => current;
        public static void SetPlayerLoop(PlayerLoopSystem loop) => current = loop;
    }
}

namespace UnityEngine.PlayerLoop
{
    public struct Initialization { }
    public struct EarlyUpdate { }
    public struct FixedUpdate { }
    public struct PreUpdate { }
    public struct Update { }
    public struct PreLateUpdate { }
    public struct PostLateUpdate { }
}

namespace UnityEngine.TestTools
{
    [AttributeUsage(AttributeTargets.Method)] public sealed class UnityTestAttribute : Attribute { }
}

namespace AOT
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class MonoPInvokeCallbackAttribute : Attribute { public MonoPInvokeCallbackAttribute(Type type) { } }
}

namespace Unity.Jobs
{
    public interface IJob { void Execute(); }
    public interface IJobParallelFor { void Execute(int index); }

    /// <summary>
    /// A fake job runs as late as Unity allows: when Complete is called on a handle that covers it, after the jobs it
    /// depends on. So code that forgets to complete a job sees that the work has not happened.
    /// </summary>
    public struct JobHandle
    {
        // like Unity's, the handle holds no reference, so it can live in native memory
        static readonly System.Collections.Generic.List<Unity.Collections.LowLevel.Unsafe.FakeJob[]> all = new() { null };
        int index;

        internal Unity.Collections.LowLevel.Unsafe.FakeJob[] jobs => all[index];

        public void Complete()
        {
            if (jobs == null) return;
            Array.Sort(jobs, (a, b) => a.Order.CompareTo(b.Order)); // a job only depends on jobs scheduled before it
            foreach (var job in jobs) job.Finish();
        }

        public bool IsCompleted => jobs == null || Array.TrueForAll(jobs, j => j.Synced);

        public static JobHandle CombineDependencies(JobHandle job0, JobHandle job1) => Union(job0.jobs, job1.jobs);
        public static JobHandle CombineDependencies(JobHandle job0, JobHandle job1, JobHandle job2) => CombineDependencies(CombineDependencies(job0, job1), job2);
        public static void ScheduleBatchedJobs() { }

        internal static JobHandle Union(Unity.Collections.LowLevel.Unsafe.FakeJob[] a, Unity.Collections.LowLevel.Unsafe.FakeJob[] b)
        {
            var set = new System.Collections.Generic.HashSet<Unity.Collections.LowLevel.Unsafe.FakeJob>();
            if (a != null) set.UnionWith(a);
            if (b != null) set.UnionWith(b);
            var result = new Unity.Collections.LowLevel.Unsafe.FakeJob[set.Count];
            set.CopyTo(result);
            all.Add(result);
            return new JobHandle { index = all.Count - 1 };
        }
    }

    public static class IJobExtensions
    {
        public static JobHandle Schedule<T>(this T jobData, JobHandle dependsOn = default) where T : struct, IJob
        {
            var job = Unity.Collections.LowLevel.Unsafe.FakeSafety.Register(jobData, typeof(T).Name, dependsOn);
            job.Work = () => jobData.Execute();
            return JobHandle.Union(new[] { job }, dependsOn.jobs);
        }

        public static void Run<T>(this T jobData) where T : struct, IJob
        {
            Unity.Collections.LowLevel.Unsafe.FakeSafety.Register(jobData, typeof(T).Name, default).Synced = true;
            jobData.Execute();
        }
    }

    public static class IJobParallelForExtensions
    {
        public static JobHandle Schedule<T>(this T jobData, int arrayLength, int innerloopBatchCount, JobHandle dependsOn = default) where T : struct, IJobParallelFor
        {
            var job = Unity.Collections.LowLevel.Unsafe.FakeSafety.Register(jobData, typeof(T).Name, dependsOn);
            job.Work = () =>
            {
                for (int i = 0; i < arrayLength; i++)
                    jobData.Execute(i);
            };
            return JobHandle.Union(new[] { job }, dependsOn.jobs);
        }

        public static void Run<T>(this T jobData, int arrayLength) where T : struct, IJobParallelFor
        {
            Unity.Collections.LowLevel.Unsafe.FakeSafety.Register(jobData, typeof(T).Name, default).Synced = true;
            for (int i = 0; i < arrayLength; i++)
                jobData.Execute(i);
        }
    }

    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    public sealed class RegisterGenericJobTypeAttribute : Attribute { public RegisterGenericJobTypeAttribute(Type type) { } }
}

namespace Unity.Jobs.LowLevel.Unsafe
{
    public static class JobsUtility
    {
        // The fakes run every job inline on the calling thread; 3 workers make the default batching cut queries into
        // 16 batches, so the smoke run exercises batches of several chunks.
        public static int JobWorkerCount { get; set; } = 3;
    }
}

namespace Unity.Burst
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method | AttributeTargets.Assembly)]
    public sealed class BurstCompileAttribute : Attribute { public bool CompileSynchronously { get; set; } }

    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Property)]
    public sealed class BurstDiscardAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Field | AttributeTargets.ReturnValue | AttributeTargets.Struct | AttributeTargets.Method)]
    public sealed class NoAliasAttribute : Attribute { }

    /// <summary>One zeroed native block per (T, context, sub-context), never freed, like Burst's shared statics.</summary>
    public readonly unsafe struct SharedStatic<T> where T : struct
    {
        readonly void* buffer;
        SharedStatic(void* buffer) { this.buffer = buffer; }

        public ref T Data => ref System.Runtime.CompilerServices.Unsafe.AsRef<T>(buffer);
        public void* UnsafeDataPointer => buffer;

        static readonly System.Collections.Generic.Dictionary<(Type, Type, Type), IntPtr> blocks = new System.Collections.Generic.Dictionary<(Type, Type, Type), IntPtr>();

        public static SharedStatic<T> GetOrCreate<TContext>(uint alignment = 0) => Get(typeof(TContext), null);
        public static SharedStatic<T> GetOrCreate<TContext, TSubContext>(uint alignment = 0) => Get(typeof(TContext), typeof(TSubContext));

        static SharedStatic<T> Get(Type context, Type subContext)
        {
            lock (blocks)
            {
                var key = (typeof(T), context, subContext);
                if (!blocks.TryGetValue(key, out IntPtr block))
                {
                    int size = System.Runtime.CompilerServices.Unsafe.SizeOf<T>();
                    block = (IntPtr)NativeMemory.AlignedAlloc((nuint)Math.Max(size, 1), 16);
                    NativeMemory.Clear((void*)block, (nuint)Math.Max(size, 1));
                    blocks.Add(key, block);
                }
                return new SharedStatic<T>((void*)block);
            }
        }
    }

    public struct FunctionPointer<T>
    {
        internal IntPtr pointer;
        public IntPtr Value => pointer;
        public bool IsCreated => pointer != IntPtr.Zero;
        public T Invoke => throw new NotSupportedException();
    }

    public sealed class BurstCompilerOptions { public bool EnableBurstCompileSynchronously { get; set; } }

    public static class BurstCompiler
    {
        public static bool IsEnabled => false;
        public static BurstCompilerOptions Options { get; } = new BurstCompilerOptions();

        public static FunctionPointer<T> CompileFunctionPointer<T>(T delegateMethod) where T : class
            => new FunctionPointer<T> { pointer = Marshal.GetFunctionPointerForDelegate((Delegate)(object)delegateMethod) };
    }
}

namespace Unity.Collections
{
    public enum Allocator { Invalid = 0, None = 1, Temp = 2, TempJob = 3, Persistent = 4, AudioKernel = 5 }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Parameter | AttributeTargets.ReturnValue)]
    public sealed class ReadOnlyAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class NativeDisableParallelForRestrictionAttribute : Attribute { }
}

namespace Unity.Collections.LowLevel.Unsafe
{
    [AttributeUsage(AttributeTargets.Field)] public sealed class NativeDisableUnsafePtrRestrictionAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Struct)] public sealed class NativeContainerAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Field)] public sealed class NativeSetThreadIndexAttribute : Attribute { }

    public enum EnforceJobResult { AllJobsAlreadySynced, DidSyncRunningJobs, HandleWasAlreadyDeallocated }

    /// <summary>A scheduled fake job and the handles it uses.</summary>
    public sealed class FakeJob
    {
        static int s_count;
        public readonly int Order = ++s_count;
        public string Name;
        public Action Work;
        public bool Synced;

        public void Finish()
        {
            if (Synced) return;
            Synced = true;
            Work?.Invoke();
        }

        public System.Collections.Generic.HashSet<FakeJob> DependsOn = new System.Collections.Generic.HashSet<FakeJob>();
    }

    public sealed class SafetyNode
    {
        public bool Released;
        public FakeJob Writer;
        public System.Collections.Generic.List<FakeJob> Readers = new System.Collections.Generic.List<FakeJob>();
    }

    /// <summary>
    /// A model of the rules Unity's job safety system enforces, as its public documentation and error messages describe
    /// them, so that the safety tests can run on .NET. Unity's real behaviour is verified in the Editor only.
    /// </summary>
    public static class FakeSafety
    {
        public static FakeJob Register<T>(T jobData, string name, Unity.Jobs.JobHandle dependsOn) where T : struct
        {
            var job = new FakeJob { Name = name };
            if (dependsOn.jobs != null) job.DependsOn.UnionWith(dependsOn.jobs);
            var access = new System.Collections.Generic.List<(SafetyNode node, bool readOnly, string field)>();
            Collect(jobData, typeof(T), name, access);
            for (int i = 0; i < access.Count; i++)
                for (int k = i + 1; k < access.Count; k++)
                    if (access[i].node == access[k].node && (!access[i].readOnly || !access[k].readOnly))
                        throw new InvalidOperationException($"The writable container {access[i].field} is the same container as {access[k].field}, two containers may not be the same (aliasing).");
            foreach (var (node, readOnly, field) in access)
            {
                if (node == null) throw new InvalidOperationException($"{field} has not been assigned or constructed.");
                if (node.Released) throw new ObjectDisposedException($"{field} has been deallocated.");
                if (node.Writer != null && !node.Writer.Synced && !job.DependsOn.Contains(node.Writer))
                    throw new InvalidOperationException($"The previously scheduled job {node.Writer.Name} writes to {field}. You are trying to schedule {name}, which accesses it.");
                if (!readOnly)
                    foreach (var reader in node.Readers)
                        if (!reader.Synced && !job.DependsOn.Contains(reader))
                            throw new InvalidOperationException($"The previously scheduled job {reader.Name} reads from {field}. You are trying to schedule {name}, which writes it.");
            }
            foreach (var (node, readOnly, _) in access)
            {
                if (readOnly) node.Readers.Add(job);
                else { node.Writer = job; node.Readers.Clear(); }
            }
            return job;
        }

        static void Collect(object value, Type type, string path, System.Collections.Generic.List<(SafetyNode, bool, string)> access)
        {
            foreach (var field in type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            {
                Type ft = field.FieldType;
                if (!ft.IsValueType || ft.IsPrimitive || ft.IsPointer || ft.IsEnum) continue;
                object fv = field.GetValue(value);
                string fieldPath = path + "." + field.Name;
                if (ft.GetCustomAttributes(typeof(NativeContainerAttribute), false).Length > 0)
                {
                    var safety = (AtomicSafetyHandle)ft.GetField("m_Safety", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).GetValue(fv);
                    bool readOnly = field.GetCustomAttributes(typeof(Unity.Collections.ReadOnlyAttribute), false).Length > 0;
                    access.Add((safety.node, readOnly, fieldPath));
                }
                else if (ft.Namespace == null || !ft.Namespace.StartsWith("System"))
                {
                    Collect(fv, ft, fieldPath, access);
                }
            }
        }

        internal static bool AnyUnsynced(SafetyNode node, bool writersOnly)
        {
            if (node.Writer != null && !node.Writer.Synced) return true;
            if (writersOnly) return false;
            foreach (var reader in node.Readers) if (!reader.Synced) return true;
            return false;
        }
    }

    // Unmanaged like Unity's own handle (the glue takes the address of structs that hold it): an index into a node table.
    public struct AtomicSafetyHandle
    {
        static readonly System.Collections.Generic.List<SafetyNode> nodes = new System.Collections.Generic.List<SafetyNode> { null };
        int nodeIndex;

        internal SafetyNode node => nodes[nodeIndex];

        public static AtomicSafetyHandle Create()
        {
            nodes.Add(new SafetyNode());
            return new AtomicSafetyHandle { nodeIndex = nodes.Count - 1 };
        }

        public static void Release(AtomicSafetyHandle handle) => handle.node.Released = true;

        public static void CheckReadAndThrow(AtomicSafetyHandle handle)
        {
            CheckExistsAndThrow(handle);
            if (FakeSafety.AnyUnsynced(handle.node, writersOnly: true)) throw new InvalidOperationException("A scheduled job writes this; complete it first.");
        }

        public static void CheckWriteAndThrow(AtomicSafetyHandle handle)
        {
            CheckExistsAndThrow(handle);
            if (FakeSafety.AnyUnsynced(handle.node, writersOnly: false)) throw new InvalidOperationException("A scheduled job reads or writes this; complete it first.");
        }

        public static void CheckDeallocateAndThrow(AtomicSafetyHandle handle) => CheckWriteAndThrow(handle);

        public static void CheckExistsAndThrow(AtomicSafetyHandle handle)
        {
            if (handle.node == null || handle.node.Released) throw new ObjectDisposedException("The handle has been deallocated.");
        }

        public static EnforceJobResult EnforceAllBufferJobsHaveCompletedAndRelease(AtomicSafetyHandle handle) { handle.node.Released = true; return default; }
        public static int NewStaticSafetyId<T>() => 1;
        public static void SetStaticSafetyId(ref AtomicSafetyHandle handle, int staticSafetyId) { }
    }

    public static unsafe class UnsafeUtility
    {
        public static long LiveBlocks;

        public static void* Malloc(long size, int alignment, Allocator allocator)
        {
            LiveBlocks++;
            return NativeMemory.AlignedAlloc((nuint)size, (nuint)alignment);
        }

        public static void Free(void* memory, Allocator allocator)
        {
            if (memory == null) return;
            LiveBlocks--;
            NativeMemory.AlignedFree(memory);
        }

        public static void MemCpy(void* destination, void* source, long size) => Buffer.MemoryCopy(source, destination, size, size);
        public static void MemClear(void* destination, long size) => NativeMemory.Clear(destination, (nuint)size);
        public static void* AddressOf<T>(ref T output) where T : struct => System.Runtime.CompilerServices.Unsafe.AsPointer(ref output);
        public static int SizeOf<T>() where T : struct => Marshal.SizeOf<T>();
        public static int AlignOf<T>() where T : struct => IntPtr.Size;
    }
}

namespace Unity.Scripting.LifecycleManagement
{
    // Unity 7: every type with statics says whether they start over with each play session.
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Field)]
    public sealed class AutoStaticsCleanupAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Field)]
    public sealed class NoAutoStaticsCleanupAttribute : Attribute { }
}

namespace Unity.Profiling
{
    public readonly struct ProfilerMarker
    {
        public ProfilerMarker(string name) { }
        public void Begin() { }
        public void End() { }
        public AutoScope Auto() => default;
        public readonly struct AutoScope : IDisposable { public void Dispose() { } }
    }
}

namespace Unity.Mathematics
{
#pragma warning disable CS8981
    public struct float3 { public float x, y, z; public float3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } }
    public struct float4 { public float x, y, z, w; public float4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; } }
    public struct quaternion { public float4 value; public quaternion(float x, float y, float z, float w) { value = new float4(x, y, z, w); } }
    public struct float4x4 { public float4 c0, c1, c2, c3; public float4x4(float4 c0, float4 c1, float4 c2, float4 c3) { this.c0 = c0; this.c1 = c1; this.c2 = c2; this.c3 = c3; } }
#pragma warning restore CS8981
}
