using System;

namespace NUnit.Framework
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class TestAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class SetUpAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class TearDownAttribute : Attribute { }

    public delegate void TestDelegate();

    public static class Assert
    {
        public static TActual Throws<TActual>(TestDelegate code) where TActual : Exception => throw new NotImplementedException();
        public static TActual Catch<TActual>(TestDelegate code) where TActual : Exception => throw new NotImplementedException();
        public static TActual Catch<TActual>(TestDelegate code, string message, params object[] args) where TActual : Exception => throw new NotImplementedException();
        public static void DoesNotThrow(TestDelegate code) => throw new NotImplementedException();
        public static void DoesNotThrow(TestDelegate code, string message, params object[] args) => throw new NotImplementedException();
        public static void AreEqual(object expected, object actual) => throw new NotImplementedException();
        public static void AreEqual(object expected, object actual, string message) => throw new NotImplementedException();
        public static void IsTrue(bool condition) => throw new NotImplementedException();
        public static void IsTrue(bool condition, string message) => throw new NotImplementedException();
        public static void IsFalse(bool condition) => throw new NotImplementedException();
        public static void IsFalse(bool condition, string message) => throw new NotImplementedException();
        public static void Fail(string message) => throw new NotImplementedException();
        public static void Ignore(string message) => throw new NotImplementedException();
    }
}
