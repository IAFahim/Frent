using System.Diagnostics.CodeAnalysis;

// ComponentType<T>, SharedComponentType<T> and ChunkComponentType<T> annotate T so that AOT compilers keep the field
// metadata and accessors of every component type (layout, serialization and prefab entity discovery read fields by
// reflection). Generic Frent methods pass their own T straight through; the compiler applies the annotation to each
// concrete instantiation it builds, so the intermediate generic methods do not need to repeat it.
[module: UnconditionalSuppressMessage("Trimming", "IL2091", Scope = "module",
    Justification = "Component type parameters flow into ComponentType<T>; the AOT compiler applies the annotation at each concrete instantiation.")]
