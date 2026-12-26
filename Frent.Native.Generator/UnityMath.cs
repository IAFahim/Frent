using System.Linq;
using Microsoft.CodeAnalysis;

namespace Frent.Native.Generator
{
    /// <summary>What <see cref="LaneEvaluator"/> knows about Unity's math types and functions.</summary>
    internal static class UnityMath
    {
        public const string Functions = "Unity.Mathematics.math";

        public enum Cost { Low, High }

        public static bool IsOwner(string type) => type is Functions or "UnityEngine.Mathf" or "System.Math" or "System.MathF";

        /// <summary>Structs of 2 to 4 numbers whose operators work value by value.</summary>
        public static bool IsVector(ITypeSymbol t)
        {
            string ns = t.ContainingNamespace?.ToDisplayString() ?? "";
            return ns == "Unity.Mathematics" ? t.Name is "float2" or "float3" or "float4" or "double2" or "double3" or "double4" or "int2" or "int3" or "int4"
                : ns == "UnityEngine" && t.Name is "Vector2" or "Vector3" or "Vector4";
        }

        /// <summary>The result of comparing two of them.</summary>
        public static bool IsBools(ITypeSymbol t) => t.Name is "bool2" or "bool3" or "bool4" && t.ContainingNamespace?.ToDisplayString() == "Unity.Mathematics";

        /// <summary><c>v.xz</c>: the values a swizzle of a Unity.Mathematics vector reads, or null when the property is none.</summary>
        public static int[]? Swizzle(IPropertySymbol p)
        {
            if (p.IsStatic || p.ContainingNamespace?.ToDisplayString() != "Unity.Mathematics" || !IsVector(p.ContainingType) || p.Name.Length is < 2 or > 4) return null;
            int lanes = LaneLayout.Of(p.ContainingType)?.Lanes ?? 0;
            int[] order = p.Name.Select(c => "xyzw".IndexOf(c)).ToArray();
            return order.All(i => i >= 0 && i < lanes) ? order : null;
        }

        /// <summary>
        /// Functions that treat every value of a vector on its own, so that the scalar overload gives the same number: their
        /// cost, or null when <paramref name="name"/> is not one of them.
        /// </summary>
        public static Cost? ByValue(string owner, string name, int parameters) => owner switch
        {
            Functions => (name, parameters) switch
            {
                ("abs" or "ceil" or "floor" or "frac" or "rcp" or "round" or "rsqrt" or "saturate" or "sign" or "sqrt" or "square" or "trunc" or "degrees" or "radians", 1) => Cost.Low,
                ("min" or "max" or "step", 2) => Cost.Low,
                ("clamp" or "lerp" or "mad" or "smoothstep" or "unlerp", 3) => Cost.Low,
                ("remap", 5) => Cost.Low,
                ("acos" or "asin" or "atan" or "cos" or "cosh" or "exp" or "exp2" or "exp10" or "log" or "log2" or "log10" or "sin" or "sinh" or "tan" or "tanh", 1) => Cost.High,
                ("atan2" or "pow", 2) => Cost.High,
                _ => null,
            },
            "UnityEngine.Mathf" => (name, parameters) switch
            {
                ("Abs" or "Ceil" or "Clamp01" or "Floor" or "Sign" or "Sqrt", 1) => Cost.Low,
                ("Min" or "Max", 2) => Cost.Low,
                ("Clamp" or "Lerp" or "LerpUnclamped", 3) => Cost.Low,
                ("Acos" or "Asin" or "Atan" or "Cos" or "Exp" or "Sin" or "Tan", 1) => Cost.High,
                ("Atan2" or "Pow", 2) => Cost.High,
                _ => null,
            },
            _ => (name, parameters) switch
            {
                ("Abs" or "Ceiling" or "Floor" or "Sqrt", 1) => Cost.Low,
                ("Min" or "Max", 2) => Cost.Low,
                ("Acos" or "Asin" or "Atan" or "Cos" or "Cosh" or "Exp" or "Log" or "Log10" or "Sin" or "Sinh" or "Tan" or "Tanh", 1) => Cost.High,
                ("Atan2" or "Pow", 2) => Cost.High,
                _ => null,
            },
        };
    }
}
