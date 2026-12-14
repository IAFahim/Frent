using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

namespace Frent.Native.UnityBridge.Smoke
{
    public static class Program
    {
        public static int Main()
        {
            int passed = 0, failed = 0, ignored = 0;
            foreach (Type type in typeof(Program).Assembly.GetTypes().OrderBy(t => t.FullName))
            {
                MethodInfo[] methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance);
                MethodInfo[] tests = methods.Where(m => m.GetCustomAttribute<TestAttribute>() != null).ToArray();
                if (tests.Length == 0) continue;
                MethodInfo setUp = methods.FirstOrDefault(m => m.GetCustomAttribute<SetUpAttribute>() != null);
                MethodInfo tearDown = methods.FirstOrDefault(m => m.GetCustomAttribute<TearDownAttribute>() != null);
                foreach (MethodInfo test in tests)
                {
                    object fixture = Activator.CreateInstance(type);
                    string name = type.Name + "." + test.Name;
                    try
                    {
                        try
                        {
                            setUp?.Invoke(fixture, null);
                            test.Invoke(fixture, null);
                        }
                        finally
                        {
                            tearDown?.Invoke(fixture, null);
                        }
                        Console.WriteLine("passed  " + name);
                        passed++;
                    }
                    catch (TargetInvocationException e) when (e.InnerException is IgnoreException)
                    {
                        Console.WriteLine("ignored " + name + ": " + e.InnerException.Message);
                        ignored++;
                    }
                    catch (TargetInvocationException e)
                    {
                        Console.WriteLine("FAILED  " + name + ": " + e.InnerException);
                        failed++;
                    }
                }
            }
            long leaked = Unity.Collections.LowLevel.Unsafe.UnsafeUtility.LiveBlocks;
            Console.WriteLine($"passed {passed}, failed {failed}, ignored {ignored}, UnsafeUtility blocks still allocated {leaked}");
            return failed == 0 && leaked == 0 ? 0 : 1;
        }
    }
}
