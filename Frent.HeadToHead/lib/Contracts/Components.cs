namespace Frent.HeadToHead;

// The same plain structs are used by Frent master, Frent branch, Frent.Native and Arch.
// Friflo requires its marker interfaces (IComponent / ITag), so the Friflo adapter declares
// field-for-field identical mirrors (FPosition, FVelocity, FHealth, FTag).

/// <summary>12 bytes.</summary>
public struct Position
{
    public float X, Y, Z;
    public Position(float x, float y, float z) { X = x; Y = y; Z = z; }
}

/// <summary>12 bytes.</summary>
public struct Velocity
{
    public float X, Y, Z;
    public Velocity(float x, float y, float z) { X = x; Y = y; Z = z; }
}

/// <summary>4 bytes; the third component of the AddRemove scenario.</summary>
public struct Health
{
    public int Value;
}

/// <summary>Empty tag struct used by the QueryWide scenario.</summary>
public struct Tag
{
}
