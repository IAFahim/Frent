using System;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace Frent.Native.Generator
{
    /// <summary>The body of a job does something a vector of rows cannot do; the message names it.</summary>
    internal sealed class NotVectorizable : Exception
    {
        public NotVectorizable(string reason) : base(reason) { }
    }

    /// <summary>
    /// A node of the arithmetic a job does for one row. Nodes come from <see cref="ExprPool"/>, which hands out one object
    /// per distinct expression, so reference equality is structural equality.
    /// </summary>
    internal sealed class Expr
    {
        public enum NodeKind
        {
            /// <summary>The value a component's lane has when the job starts: <see cref="Component"/>, <see cref="Lane"/>.</summary>
            Load,
            /// <summary>The same scalar for every row (job fields and constants): C# <see cref="Text"/>.</summary>
            Uniform,
            /// <summary><see cref="Text"/> names the operation, <see cref="Args"/> its operands.</summary>
            Op,
        }

        public NodeKind Kind { get; }
        public string Text { get; }
        public int Component { get; }
        public int Lane { get; }
        public Expr[] Args { get; }
        /// <summary>The C# type of the value; <see cref="SpecialType.System_Boolean"/> for a condition.</summary>
        public SpecialType Type { get; }
        public int Id { get; }

        public Expr(int id, NodeKind kind, SpecialType type, string text, int component, int lane, Expr[] args)
        {
            Id = id;
            Kind = kind;
            Type = type;
            Text = text;
            Component = component;
            Lane = lane;
            Args = args;
        }

        public bool IsUniform => Kind == NodeKind.Uniform;
    }

    internal sealed class ExprPool
    {
        /// <summary>Longer bodies stay scalar: the kernel would run out of registers and the generated file would get huge.</summary>
        private const int MaxNodes = 512;
        private const int MaxUniform = 1000;

        private readonly Dictionary<string, Expr> _nodes = new();

        public Expr Load(int component, int lane, SpecialType type)
            => Get("L" + component + "." + lane, id => new Expr(id, Expr.NodeKind.Load, type, "", component, lane, Array.Empty<Expr>()));

        public Expr Uniform(string text, SpecialType type)
            => text.Length > MaxUniform ? throw new NotVectorizable("the body is too long") : Get("U" + (int)type + ":" + text, id => new Expr(id, Expr.NodeKind.Uniform, type, text, -1, -1, Array.Empty<Expr>()));

        public Expr Op(string op, SpecialType type, params Expr[] args)
        {
            string key = "O" + op + ":" + (int)type;
            foreach (Expr a in args) key += "," + a.Id;
            return Get(key, id => new Expr(id, Expr.NodeKind.Op, type, op, -1, -1, args));
        }

        private Expr Get(string key, Func<int, Expr> create)
        {
            if (_nodes.TryGetValue(key, out Expr? e)) return e;
            if (_nodes.Count >= MaxNodes) throw new NotVectorizable("the body is too long");
            e = create(_nodes.Count);
            _nodes.Add(key, e);
            return e;
        }
    }
}
