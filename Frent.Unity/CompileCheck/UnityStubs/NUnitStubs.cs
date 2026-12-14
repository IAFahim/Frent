using System;

namespace NUnit.Framework
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class TestAttribute : Attribute { }

    public delegate void TestDelegate();

    public static class Assert
    {
        public static TActual Throws<TActual>(TestDelegate code) where TActual : Exception => throw new NotImplementedException();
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
