using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Unity.Scripting.LifecycleManagement
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Event)]
    public sealed class AutoStaticsCleanupAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Event)]
    public sealed class NoAutoStaticsCleanupAttribute : Attribute
    {
        public NoAutoStaticsCleanupAttribute() { }
        public NoAutoStaticsCleanupAttribute(string reason) { }
    }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class OnCodeLoadedAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class OnCodeUnloadingAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class OnEnteringPlayModeAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class OnExitingPlayModeAttribute : Attribute
    {
    }
}

namespace AOT
{
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class MonoPInvokeCallbackAttribute : Attribute
    {
        public Type DelegateType { get; }
        public MonoPInvokeCallbackAttribute(Type type) => DelegateType = type;
    }
}

namespace Unity.Rendering
{
    [AttributeUsage(AttributeTargets.Struct, AllowMultiple = false)]
    public sealed class MaterialPropertyAttribute : Attribute
    {
        public string Name { get; }
        public MaterialPropertyAttribute(string name) => Name = name;
    }
}

namespace Unity.Entities
{
    [StructLayout(LayoutKind.Sequential, Size = 16)]
    public struct Hash128 : IEquatable<Hash128>, IComparable<Hash128>
    {
        public Unity.Mathematics.uint4 Value;

        public Hash128(Unity.Mathematics.uint4 value) => Value = value;
        public Hash128(uint x, uint y, uint z, uint w) => Value = new Unity.Mathematics.uint4(x, y, z, w);
        public Hash128(string value)
        {
            var h = UnityEngine.Hash128.Parse(value);
            u64_to_u4(h, out Value);
        }

        private static void u64_to_u4(UnityEngine.Hash128 h, out Unity.Mathematics.uint4 v)
            => v = new Unity.Mathematics.uint4((uint)h.u64_0, (uint)(h.u64_0 >> 32), (uint)h.u64_1, (uint)(h.u64_1 >> 32));

        public readonly bool IsValid => (Value.x | Value.y | Value.z | Value.w) != 0;
        public readonly bool Equals(Hash128 other) => Value.x == other.Value.x && Value.y == other.Value.y && Value.z == other.Value.z && Value.w == other.Value.w;
        public override readonly bool Equals(object? obj) => obj is Hash128 o && Equals(o);
        public override readonly int GetHashCode() => HashCode.Combine(Value.x, Value.y, Value.z, Value.w);
        public readonly int CompareTo(Hash128 other)
        {
            int c = Value.x.CompareTo(other.Value.x); if (c != 0) return c;
            c = Value.y.CompareTo(other.Value.y); if (c != 0) return c;
            c = Value.z.CompareTo(other.Value.z); if (c != 0) return c;
            return Value.w.CompareTo(other.Value.w);
        }
        public override readonly string ToString() => $"{Value.x:x8}{Value.y:x8}{Value.z:x8}{Value.w:x8}";
        public static bool operator ==(Hash128 a, Hash128 b) => a.Equals(b);
        public static bool operator !=(Hash128 a, Hash128 b) => !a.Equals(b);
        public static implicit operator UnityEngine.Hash128(Hash128 h) => new UnityEngine.Hash128(h.Value.x, h.Value.y, h.Value.z, h.Value.w);
        public static implicit operator Hash128(UnityEngine.Hash128 h) => new Hash128((uint)h.u64_0, (uint)(h.u64_0 >> 32), (uint)h.u64_1, (uint)(h.u64_1 >> 32));
    }
}

namespace Unity.Profiling
{
    public readonly struct ProfilerCategory
    {
        public readonly ushort Value;
        public ProfilerCategory(ushort value) => Value = value;
        public static ProfilerCategory Scripts => new ProfilerCategory(1);
        public static ProfilerCategory Render => new ProfilerCategory(2);
        public static ProfilerCategory Physics => new ProfilerCategory(3);
        public static ProfilerCategory Memory => new ProfilerCategory(4);
        public static ProfilerCategory Internal => new ProfilerCategory(5);
    }

    public enum ProfilerMarkerDataUnit : byte
    {
        Undefined = 0,
        TimeNanoseconds = 1,
        Bytes = 2,
        Count = 3,
        Percent = 4,
        FrequencyHz = 5
    }

    [Flags]
    public enum ProfilerCounterOptions : ushort
    {
        None = 0,
        FlushOnEndOfFrame = 1 << 1,
        ResetToZeroOnFlush = 1 << 2
    }

    public readonly struct ProfilerMarker
    {
        public readonly struct AutoScope : IDisposable
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Dispose() { }
        }

        public IntPtr Handle => IntPtr.Zero;
        public ProfilerMarker(string name) { }
        public ProfilerMarker(ProfilerCategory category, string name) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Begin() { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Begin(object contextUnityObject) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void End() { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public AutoScope Auto() => default;
    }

    public struct ProfilerCounterValue<T> where T : unmanaged
    {
        public T Value;
        public ProfilerCounterValue(ProfilerCategory category, string name, ProfilerMarkerDataUnit dataUnit = ProfilerMarkerDataUnit.Undefined, ProfilerCounterOptions options = ProfilerCounterOptions.None)
            => Value = default;
        public ProfilerCounterValue(string name) => Value = default;
    }
}

namespace UnityEngine.Assemblies
{
    public static class CurrentAssemblies
    {
        public static Assembly[] GetLoadedAssemblies() => AppDomain.CurrentDomain.GetAssemblies();
    }
}

namespace UnityEngine.Profiling
{
    public static class Profiler
    {
        public static bool enabled { get; set; }
        public static void BeginSample(string name) { }
        public static void EndSample() { }
    }
}

namespace UnityEngine
{
    public enum RuntimeInitializeLoadType
    {
        AfterSceneLoad = 0,
        BeforeSceneLoad = 1,
        AfterAssembliesLoaded = 2,
        BeforeSplashScreen = 3,
        SubsystemRegistration = 4
    }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeLoadType LoadType { get; }
        public RuntimeInitializeOnLoadMethodAttribute() => LoadType = RuntimeInitializeLoadType.AfterSceneLoad;
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType loadType) => LoadType = loadType;
    }

    [AttributeUsage(AttributeTargets.Field, Inherited = true, AllowMultiple = false)]
    public sealed class TooltipAttribute : Attribute
    {
        public string tooltip { get; }
        public TooltipAttribute(string tooltip) => this.tooltip = tooltip;
    }

    [AttributeUsage(AttributeTargets.Field, Inherited = true, AllowMultiple = false)]
    public sealed class RangeAttribute : Attribute
    {
        public float min { get; }
        public float max { get; }
        public RangeAttribute(float min, float max) { this.min = min; this.max = max; }
    }

    [AttributeUsage(AttributeTargets.Field, Inherited = true, AllowMultiple = false)]
    public sealed class MinAttribute : Attribute
    {
        public float min { get; }
        public MinAttribute(float min) => this.min = min;
    }

    [AttributeUsage(AttributeTargets.Field, Inherited = true, AllowMultiple = true)]
    public sealed class HeaderAttribute : Attribute
    {
        public string header { get; }
        public HeaderAttribute(string header) => this.header = header;
    }

    [AttributeUsage(AttributeTargets.Field, Inherited = true, AllowMultiple = true)]
    public sealed class SpaceAttribute : Attribute
    {
        public float height { get; }
        public SpaceAttribute() => height = 8f;
        public SpaceAttribute(float height) => this.height = height;
    }

    public enum LogType
    {
        Error = 0,
        Assert = 1,
        Warning = 2,
        Log = 3,
        Exception = 4
    }

    public interface ILogger
    {
        bool logEnabled { get; set; }
        LogType filterLogType { get; set; }
        void Log(LogType logType, object message);
        void Log(LogType logType, string tag, object message);
        void Log(object message);
        void LogWarning(string tag, object message);
        void LogError(string tag, object message);
        void LogException(Exception exception);
    }

    internal sealed class DefaultLogger : ILogger
    {
        public bool logEnabled { get; set; } = true;
        public LogType filterLogType { get; set; } = LogType.Log;
        public void Log(LogType logType, object message)
        {
            if (!logEnabled) return;
            switch (logType)
            {
                case LogType.Error:
                case LogType.Assert:
                case LogType.Exception:
                    Debug.LogError(message);
                    break;
                case LogType.Warning:
                    Debug.LogWarning(message);
                    break;
                default:
                    Debug.Log(message);
                    break;
            }
        }
        public void Log(LogType logType, string tag, object message) => Log(logType, $"{tag}: {message}");
        public void Log(object message) => Log(LogType.Log, message);
        public void LogWarning(string tag, object message) => Log(LogType.Warning, tag, message);
        public void LogError(string tag, object message) => Log(LogType.Error, tag, message);
        public void LogException(Exception exception) => Debug.LogException(exception);
    }

    public static class Debug
    {
        public static ILogger unityLogger { get; set; } = new DefaultLogger();
        public static Action<string>? LogHandler;
        public static Action<string>? WarningHandler;
        public static Action<string>? ErrorHandler;

        public static void Log(object message) => LogHandler?.Invoke(message?.ToString() ?? string.Empty);
        public static void Log(object message, object context) => Log(message);
        public static void LogFormat(string format, params object[] args) => LogHandler?.Invoke(string.Format(format, args));
        public static void LogWarning(object message) => WarningHandler?.Invoke(message?.ToString() ?? string.Empty);
        public static void LogWarning(object message, object context) => LogWarning(message);
        public static void LogWarningFormat(string format, params object[] args) => WarningHandler?.Invoke(string.Format(format, args));
        public static void LogError(object message) => ErrorHandler?.Invoke(message?.ToString() ?? string.Empty);
        public static void LogError(object message, object context) => LogError(message);
        public static void LogErrorFormat(string format, params object[] args) => ErrorHandler?.Invoke(string.Format(format, args));
        public static void LogException(Exception exception) => ErrorHandler?.Invoke(exception?.ToString() ?? string.Empty);

        public static void Assert(bool condition)
        {
            if (!condition) throw new InvalidOperationException("Assertion failed.");
        }

        public static void Assert(bool condition, object message)
        {
            if (!condition) throw new InvalidOperationException(message?.ToString() ?? "Assertion failed.");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Hash128 : IEquatable<Hash128>, IComparable<Hash128>
    {
        public ulong u64_0;
        public ulong u64_1;

        public Hash128(ulong lo, ulong hi)
        {
            u64_0 = lo;
            u64_1 = hi;
        }

        public Hash128(uint u32_0, uint u32_1, uint u32_2, uint u32_3)
        {
            u64_0 = u32_0 | ((ulong)u32_1 << 32);
            u64_1 = u32_2 | ((ulong)u32_3 << 32);
        }

        public readonly bool isValid => (u64_0 | u64_1) != 0;

        public static Hash128 Parse(string hashString)
        {
            if (string.IsNullOrEmpty(hashString) || hashString.Length != 32) return default;
            ulong lo = Convert.ToUInt64(hashString.Substring(0, 16), 16);
            ulong hi = Convert.ToUInt64(hashString.Substring(16, 16), 16);
            return new Hash128(lo, hi);
        }

        public static unsafe Hash128 Compute<T>(ref T val) where T : unmanaged
        {
            fixed (T* p = &val)
                return Compute(new ReadOnlySpan<byte>(p, sizeof(T)));
        }

        public static Hash128 Compute(ReadOnlySpan<byte> data)
        {
            ulong h0 = 14695981039346656037UL;
            ulong h1 = 1099511628211UL ^ 0x9E3779B97F4A7C15UL;
            for (int i = 0; i < data.Length; i++)
            {
                h0 ^= data[i];
                h0 *= 1099511628211UL;
                h1 ^= (ulong)(data[i] + i);
                h1 *= 14029467366897019727UL;
            }
            return new Hash128(h0, h1);
        }

        public static Hash128 Compute(string data)
            => string.IsNullOrEmpty(data) ? default : Compute(System.Text.Encoding.UTF8.GetBytes(data));

        public readonly bool Equals(Hash128 other) => u64_0 == other.u64_0 && u64_1 == other.u64_1;
        public override readonly bool Equals(object? obj) => obj is Hash128 o && Equals(o);
        public override readonly int GetHashCode() => HashCode.Combine(u64_0, u64_1);
        public readonly int CompareTo(Hash128 other)
        {
            int c = u64_0.CompareTo(other.u64_0);
            return c != 0 ? c : u64_1.CompareTo(other.u64_1);
        }
        public override readonly string ToString() => $"{u64_0:x16}{u64_1:x16}";
        public static bool operator ==(Hash128 a, Hash128 b) => a.Equals(b);
        public static bool operator !=(Hash128 a, Hash128 b) => !a.Equals(b);
    }

    public static class Mathf
    {
        public const float PI = MathF.PI;
        public const float Epsilon = 1.19209290e-07f;
        public const float Infinity = float.PositiveInfinity;
        public const float NegativeInfinity = float.NegativeInfinity;
        public const float Deg2Rad = MathF.PI / 180f;
        public const float Rad2Deg = 180f / MathF.PI;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Abs(float f) => MathF.Abs(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Abs(int v) => Math.Abs(v);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Min(float a, float b) => a < b ? a : b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Max(float a, float b) => a > b ? a : b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Min(int a, int b) => a < b ? a : b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Max(int a, int b) => a > b ? a : b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Clamp(float value, float min, float max) => value < min ? min : (value > max ? max : value);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Clamp(int value, int min, int max) => value < min ? min : (value > max ? max : value);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Clamp01(float value) => Clamp(value, 0f, 1f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float LerpUnclamped(float a, float b, float t) => a + (b - a) * t;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float InverseLerp(float a, float b, float value) => a != b ? Clamp01((value - a) / (b - a)) : 0f;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Sqrt(float f) => MathF.Sqrt(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Sin(float f) => MathF.Sin(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Cos(float f) => MathF.Cos(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Tan(float f) => MathF.Tan(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Asin(float f) => MathF.Asin(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Acos(float f) => MathF.Acos(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Atan2(float y, float x) => MathF.Atan2(y, x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Floor(float f) => MathF.Floor(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int FloorToInt(float f) => (int)MathF.Floor(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Ceil(float f) => MathF.Ceiling(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int CeilToInt(float f) => (int)MathF.Ceiling(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Round(float f) => MathF.Round(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int RoundToInt(float f) => (int)MathF.Round(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Pow(float f, float p) => MathF.Pow(f, p);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Exp(float power) => MathF.Exp(power);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Log(float f) => MathF.Log(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Sign(float f) => f >= 0f ? 1f : -1f;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Approximately(float a, float b) => MathF.Abs(b - a) < MathF.Max(1e-6f * MathF.Max(MathF.Abs(a), MathF.Abs(b)), Epsilon * 8f);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Vector2 : IEquatable<Vector2>
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero => default;
        public static Vector2 one => new Vector2(1f, 1f);
        public readonly float sqrMagnitude => x * x + y * y;
        public readonly float magnitude => MathF.Sqrt(sqrMagnitude);
        public readonly Vector2 normalized { get { float m = magnitude; return m > 1e-5f ? new Vector2(x / m, y / m) : zero; } }
        public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
        public static Vector2 operator *(Vector2 a, float d) => new Vector2(a.x * d, a.y * d);
        public static Vector2 operator *(float d, Vector2 a) => new Vector2(a.x * d, a.y * d);
        public static Vector2 operator /(Vector2 a, float d) => new Vector2(a.x / d, a.y / d);
        public readonly bool Equals(Vector2 other) => x == other.x && y == other.y;
        public override readonly bool Equals(object? obj) => obj is Vector2 o && Equals(o);
        public override readonly int GetHashCode() => HashCode.Combine(x, y);
        public static bool operator ==(Vector2 a, Vector2 b) => a.Equals(b);
        public static bool operator !=(Vector2 a, Vector2 b) => !a.Equals(b);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Vector3 : IEquatable<Vector3>
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public Vector3(float x, float y) { this.x = x; this.y = y; this.z = 0f; }
        public static Vector3 zero => default;
        public static Vector3 one => new Vector3(1f, 1f, 1f);
        public static Vector3 up => new Vector3(0f, 1f, 0f);
        public static Vector3 down => new Vector3(0f, -1f, 0f);
        public static Vector3 forward => new Vector3(0f, 0f, 1f);
        public static Vector3 back => new Vector3(0f, 0f, -1f);
        public static Vector3 right => new Vector3(1f, 0f, 0f);
        public static Vector3 left => new Vector3(-1f, 0f, 0f);
        public readonly float sqrMagnitude => x * x + y * y + z * z;
        public readonly float magnitude => MathF.Sqrt(sqrMagnitude);
        public readonly Vector3 normalized { get { float m = magnitude; return m > 1e-5f ? new Vector3(x / m, y / m, z / m) : zero; } }
        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static Vector3 Cross(Vector3 a, Vector3 b) => new Vector3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) { t = Mathf.Clamp01(t); return a + (b - a) * t; }
        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator -(Vector3 a) => new Vector3(-a.x, -a.y, -a.z);
        public static Vector3 operator *(Vector3 a, float d) => new Vector3(a.x * d, a.y * d, a.z * d);
        public static Vector3 operator *(float d, Vector3 a) => new Vector3(a.x * d, a.y * d, a.z * d);
        public static Vector3 operator /(Vector3 a, float d) => new Vector3(a.x / d, a.y / d, a.z / d);
        public readonly bool Equals(Vector3 other) => x == other.x && y == other.y && z == other.z;
        public override readonly bool Equals(object? obj) => obj is Vector3 o && Equals(o);
        public override readonly int GetHashCode() => HashCode.Combine(x, y, z);
        public static bool operator ==(Vector3 a, Vector3 b) => a.Equals(b);
        public static bool operator !=(Vector3 a, Vector3 b) => !a.Equals(b);
        public static implicit operator Unity.Mathematics.float3(Vector3 v) => new Unity.Mathematics.float3(v.x, v.y, v.z);
        public static implicit operator Vector3(Unity.Mathematics.float3 v) => new Vector3(v.x, v.y, v.z);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Vector4 : IEquatable<Vector4>
    {
        public float x, y, z, w;
        public Vector4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Vector4 zero => default;
        public static Vector4 one => new Vector4(1f, 1f, 1f, 1f);
        public readonly bool Equals(Vector4 other) => x == other.x && y == other.y && z == other.z && w == other.w;
        public override readonly bool Equals(object? obj) => obj is Vector4 o && Equals(o);
        public override readonly int GetHashCode() => HashCode.Combine(x, y, z, w);
        public static bool operator ==(Vector4 a, Vector4 b) => a.Equals(b);
        public static bool operator !=(Vector4 a, Vector4 b) => !a.Equals(b);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Quaternion : IEquatable<Quaternion>
    {
        public float x, y, z, w;
        public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Quaternion identity => new Quaternion(0f, 0f, 0f, 1f);
        public static Quaternion operator *(Quaternion a, Quaternion b)
            => new Quaternion(
                a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
                a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
                a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w,
                a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);
        public static Vector3 operator *(Quaternion q, Vector3 v)
        {
            float tx = 2f * (q.y * v.z - q.z * v.y);
            float ty = 2f * (q.z * v.x - q.x * v.z);
            float tz = 2f * (q.x * v.y - q.y * v.x);
            return new Vector3(
                v.x + q.w * tx + (q.y * tz - q.z * ty),
                v.y + q.w * ty + (q.z * tx - q.x * tz),
                v.z + q.w * tz + (q.x * ty - q.y * tx));
        }
        public readonly bool Equals(Quaternion other) => x == other.x && y == other.y && z == other.z && w == other.w;
        public override readonly bool Equals(object? obj) => obj is Quaternion o && Equals(o);
        public override readonly int GetHashCode() => HashCode.Combine(x, y, z, w);
        public static bool operator ==(Quaternion a, Quaternion b) => a.Equals(b);
        public static bool operator !=(Quaternion a, Quaternion b) => !a.Equals(b);
        public static implicit operator Unity.Mathematics.quaternion(Quaternion q) => new Unity.Mathematics.quaternion(q.x, q.y, q.z, q.w);
        public static implicit operator Quaternion(Unity.Mathematics.quaternion q) => new Quaternion(q.value.x, q.value.y, q.value.z, q.value.w);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Color : IEquatable<Color>
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a = 1f) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color white => new Color(1f, 1f, 1f, 1f);
        public static Color black => new Color(0f, 0f, 0f, 1f);
        public static Color clear => new Color(0f, 0f, 0f, 0f);
        public readonly bool Equals(Color other) => r == other.r && g == other.g && b == other.b && a == other.a;
        public override readonly bool Equals(object? obj) => obj is Color o && Equals(o);
        public override readonly int GetHashCode() => HashCode.Combine(r, g, b, a);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Color32 : IEquatable<Color32>
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public readonly bool Equals(Color32 other) => r == other.r && g == other.g && b == other.b && a == other.a;
        public override readonly bool Equals(object? obj) => obj is Color32 o && Equals(o);
        public override readonly int GetHashCode() => HashCode.Combine(r, g, b, a);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect : IEquatable<Rect>
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public readonly bool Equals(Rect other) => x == other.x && y == other.y && width == other.width && height == other.height;
        public override readonly bool Equals(object? obj) => obj is Rect o && Equals(o);
        public override readonly int GetHashCode() => HashCode.Combine(x, y, width, height);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Bounds : IEquatable<Bounds>
    {
        public Vector3 center;
        public Vector3 extents;
        public Bounds(Vector3 center, Vector3 size) { this.center = center; extents = size * 0.5f; }
        public Vector3 size { readonly get => extents * 2f; set => extents = value * 0.5f; }
        public readonly bool Equals(Bounds other) => center == other.center && extents == other.extents;
        public override readonly bool Equals(object? obj) => obj is Bounds o && Equals(o);
        public override readonly int GetHashCode() => HashCode.Combine(center, extents);
    }
}

namespace UnityEngine.Scripting
{
    // Compatibility metadata for generated Unity package sources; these attributes alone do not configure a .NET trimmer.
    [AttributeUsage(AttributeTargets.Assembly | AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum | AttributeTargets.Constructor | AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Event | AttributeTargets.Interface | AttributeTargets.Delegate, Inherited = false)]
    public class PreserveAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Assembly)]
    public class AlwaysLinkAssemblyAttribute : Attribute { }
}

namespace UnityEngine.Internal
{
    /// <summary>Registers generated component types with the actual standalone native type registry.</summary>
    /// <remarks>Registration is setup-time managed code in a thread-local, nested scope, not Unity Editor or AOT tooling.</remarks>
    public static class TypeManagerV2
    {
        [ThreadStatic] private static RegistrationScope? registration;
        public sealed class RegistrationScope : IDisposable
        {
            internal readonly RegistrationScope? Previous;
            internal readonly Type Owner;
            private bool disposed;
            internal RegistrationScope(Type owner, RegistrationScope? previous) { Owner = owner; Previous = previous; }
            public void Dispose()
            {
                if (disposed) return;
                if (!ReferenceEquals(registration, this)) throw new InvalidOperationException("Component registration scopes must be disposed in order.");
                registration = Previous;
                disposed = true;
            }
        }
        public static RegistrationScope BeginRegistration(RuntimeTypeHandle owner)
        {
            var type = Type.GetTypeFromHandle(owner) ?? throw new ArgumentException("Invalid registration owner.", nameof(owner));
            return registration = new RegistrationScope(type, registration);
        }
        public static void RegisterComponentType(RuntimeTypeHandle component)
        {
            if (registration == null) throw new InvalidOperationException("BeginRegistration must precede component registration.");
            var type = Type.GetTypeFromHandle(component) ?? throw new ArgumentException("Invalid component registration.", nameof(component));
            if (!type.IsValueType || type.IsByRefLike || type.ContainsGenericParameters) throw new ArgumentException("Expected a closed native component type.", nameof(component));
            Unity.Entities.TypeManager.GetTypeIndex(type);
        }
    }
}
