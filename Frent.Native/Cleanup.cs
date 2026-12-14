namespace Frent.Native
{
    /// <summary>
    /// Marks a component struct as a cleanup component. When an entity that holds cleanup components is destroyed, it is
    /// not freed: it keeps its handle and its cleanup component values, loses every other component and gains the
    /// <see cref="CleanupEntity"/> tag. It is freed for real once its last cleanup component is removed. Use this to run
    /// teardown logic (release native resources, unregister from external systems) for entities destroyed anywhere.
    /// A cleanup component may also implement <see cref="IEnableableComponent"/> (its enabled state survives the destroy),
    /// and a buffer element type that implements it makes a cleanup buffer (kept, contents included, on destroy).
    /// </summary>
    public interface ICleanupComponent
    {
    }

    /// <summary>
    /// Tag that the world adds to a destroyed entity that still holds cleanup components (see
    /// <see cref="ICleanupComponent"/>). Queries may filter on it (<c>With&lt;CleanupEntity&gt;()</c>,
    /// <c>Without&lt;CleanupEntity&gt;()</c>), but user code cannot add or remove it, and an archetype cannot be created with it.
    /// </summary>
    public struct CleanupEntity
    {
    }
}
