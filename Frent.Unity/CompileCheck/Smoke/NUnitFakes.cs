using System;

namespace NUnit.Framework
{
    [AttributeUsage(AttributeTargets.Method)] public sealed class TestAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public sealed class SetUpAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public sealed class TearDownAttribute : Attribute { }

    public delegate void TestDelegate();

    public sealed class IgnoreException : Exception { public IgnoreException(string message) : base(message) { } }
    public sealed class AssertionException : Exception { public AssertionException(string message) : base(message) { } }

    public static class Assert
    {
        public static TActual Throws<TActual>(TestDelegate code) where TActual : Exception
        {
            try { code(); }
            catch (Exception e) when (e.GetType() == typeof(TActual)) { return (TActual)e; }
            throw new AssertionException("expected " + typeof(TActual).Name);
        }

        public static TActual Catch<TActual>(TestDelegate code) where TActual : Exception => Catch<TActual>(code, "");

        public static TActual Catch<TActual>(TestDelegate code, string message, params object[] args) where TActual : Exception
        {
            try { code(); }
            catch (TActual e) { return e; }
            throw new AssertionException("expected " + typeof(TActual).Name + ": " + message);
        }

        public static void DoesNotThrow(TestDelegate code) => code();
        public static void DoesNotThrow(TestDelegate code, string message, params object[] args) => code();

        public static void AreEqual(object expected, object actual) => AreEqual(expected, actual, "");

        public static void AreEqual(object expected, object actual, string message)
        {
            bool equal = expected is IConvertible && actual is IConvertible && !(expected is string)
                ? Convert.ToDouble(expected) == Convert.ToDouble(actual)
                : Equals(expected, actual);
            if (!equal) throw new AssertionException($"expected {expected}, got {actual}: {message}");
        }

        public static void IsTrue(bool condition) => IsTrue(condition, "");
        public static void IsTrue(bool condition, string message) { if (!condition) throw new AssertionException("expected true: " + message); }
        public static void IsFalse(bool condition) => IsFalse(condition, "");
        public static void IsFalse(bool condition, string message) { if (condition) throw new AssertionException("expected false: " + message); }
        public static void Fail(string message) => throw new AssertionException(message);
        public static void Ignore(string message) => throw new IgnoreException(message);
    }
}
