using System;

namespace UnityEngine
{
    public class Object
    {
        public string name { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
        public static void Destroy(Object obj) => throw new NotImplementedException();
        public static void DestroyImmediate(Object obj) => throw new NotImplementedException();
    }

    public class GameObject : Object
    {
        public GameObject(string name) => throw new NotImplementedException();
        public T AddComponent<T>() where T : Component => throw new NotImplementedException();
        public T GetComponent<T>() => throw new NotImplementedException();
    }

    public class Component : Object
    {
        public GameObject gameObject => throw new NotImplementedException();
    }

    public class Behaviour : Component
    {
        public bool enabled { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
    }

    public class MonoBehaviour : Behaviour { }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class SerializeField : Attribute { }

    public abstract class PropertyAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Field, AllowMultiple = true)]
    public sealed class TooltipAttribute : PropertyAttribute
    {
        public TooltipAttribute(string tooltip) { }
    }

    [AttributeUsage(AttributeTargets.Field, AllowMultiple = true)]
    public sealed class HeaderAttribute : PropertyAttribute
    {
        public HeaderAttribute(string header) { }
    }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class MinAttribute : PropertyAttribute
    {
        public MinAttribute(float min) { }
    }

    [AttributeUsage(AttributeTargets.Class)]
    public sealed class DefaultExecutionOrder : Attribute
    {
        public DefaultExecutionOrder(int order) { }
    }

    [AttributeUsage(AttributeTargets.Class)]
    public sealed class DisallowMultipleComponent : Attribute { }

    [AttributeUsage(AttributeTargets.Class)]
    public sealed class AddComponentMenu : Attribute
    {
        public AddComponentMenu(string menuName) { }
    }

    public static class Debug
    {
        public static void Log(object message) => throw new NotImplementedException();
        public static void LogWarning(object message) => throw new NotImplementedException();
        public static void LogError(object message) => throw new NotImplementedException();
        public static void LogException(Exception exception) => throw new NotImplementedException();
    }

    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public sealed class RequireComponent : Attribute
    {
        public RequireComponent(Type requiredComponent) { }
    }

    public enum RuntimeInitializeLoadType
    {
        AfterSceneLoad = 0,
        BeforeSceneLoad = 1,
        AfterAssembliesLoaded = 2,
        BeforeSplashScreen = 3,
        SubsystemRegistration = 4,
    }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute() { }
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType loadType) { }
    }

    public static class Application
    {
        public static bool isPlaying => throw new NotImplementedException();
    }

    public struct Mathf
    {
        public static float Sin(float f) => throw new NotImplementedException();
        public static float Cos(float f) => throw new NotImplementedException();
    }

    public static class Time
    {
        public static float deltaTime => throw new NotImplementedException();
        public static float realtimeSinceStartup => throw new NotImplementedException();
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
        public static PlayerLoopSystem GetDefaultPlayerLoop() => throw new NotImplementedException();
        public static PlayerLoopSystem GetCurrentPlayerLoop() => throw new NotImplementedException();
        public static void SetPlayerLoop(PlayerLoopSystem loop) => throw new NotImplementedException();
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
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class UnityTestAttribute : Attribute { }
}

namespace AOT
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class MonoPInvokeCallbackAttribute : Attribute
    {
        public MonoPInvokeCallbackAttribute(Type type) { }
    }
}
