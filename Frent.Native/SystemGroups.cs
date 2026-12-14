using System;

namespace Frent.Native
{
    /// <summary>
    /// Marks a type (usually an empty struct) as a system group of a <see cref="SystemPipeline"/>. A group's children are
    /// systems, other groups and playback points, sorted once by the ordering attributes. A group may sit in another group
    /// with <see cref="UpdateInGroupAttribute"/>; without it, it sits at the root.
    /// </summary>
    public interface ISystemGroup { }

    /// <summary>
    /// Marks a type (usually an empty struct) as a command buffer playback point of a <see cref="SystemPipeline"/>. It is
    /// sorted like a system; when the pipeline reaches it, it plays back every system's buffer for this point
    /// (<see cref="SystemContext.GetCommandBuffer(PlaybackPoint)"/>).
    /// </summary>
    public interface ICommandBufferPoint { }

    /// <summary>Puts a system, group or playback point in a group, optionally first or last among its siblings.</summary>
    [AttributeUsage(AttributeTargets.Struct | AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    public sealed class UpdateInGroupAttribute : Attribute
    {
        /// <summary>Creates the attribute.</summary>
        public UpdateInGroupAttribute(Type groupType) => GroupType = groupType;

        /// <summary>The parent group (a type implementing <see cref="ISystemGroup"/>).</summary>
        public Type GroupType { get; }

        /// <summary>Runs before every sibling that is not also <see cref="OrderFirst"/>.</summary>
        public bool OrderFirst { get; set; }

        /// <summary>Runs after every sibling that is not also <see cref="OrderLast"/>.</summary>
        public bool OrderLast { get; set; }
    }

    /// <summary>
    /// Runs this system, group or point before <see cref="Target"/>. When the two are in different groups, the order applies
    /// to their ancestors under the closest common group.
    /// </summary>
    [AttributeUsage(AttributeTargets.Struct | AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
    public sealed class UpdateBeforeAttribute : Attribute
    {
        /// <summary>Creates the attribute.</summary>
        public UpdateBeforeAttribute(Type target) => Target = target;

        /// <summary>The system, group or point type to run before.</summary>
        public Type Target { get; }
    }

    /// <summary>
    /// Runs this system, group or point after <see cref="Target"/>. When the two are in different groups, the order applies
    /// to their ancestors under the closest common group.
    /// </summary>
    [AttributeUsage(AttributeTargets.Struct | AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
    public sealed class UpdateAfterAttribute : Attribute
    {
        /// <summary>Creates the attribute.</summary>
        public UpdateAfterAttribute(Type target) => Target = target;

        /// <summary>The system, group or point type to run after.</summary>
        public Type Target { get; }
    }

    /// <summary>A playback point of one <see cref="SystemPipeline"/> (blittable; pass it into systems).</summary>
    public readonly struct PlaybackPoint : IEquatable<PlaybackPoint>
    {
        /// <summary>Index among the pipeline's playback points.</summary>
        public readonly int Index;

        internal PlaybackPoint(int index) => Index = index;

        /// <inheritdoc/>
        public bool Equals(PlaybackPoint other) => Index == other.Index;
        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is PlaybackPoint p && Equals(p);
        /// <inheritdoc/>
        public override int GetHashCode() => Index;
    }

    /// <summary>Handle to a system registered in a <see cref="SystemPipeline"/>.</summary>
    public readonly struct PipelineSystemId : IEquatable<PipelineSystemId>
    {
        /// <summary>Registration index in the pipeline.</summary>
        public readonly int Index;

        internal PipelineSystemId(int index) => Index = index;

        /// <inheritdoc/>
        public bool Equals(PipelineSystemId other) => Index == other.Index;
        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is PipelineSystemId p && Equals(p);
        /// <inheritdoc/>
        public override int GetHashCode() => Index;
    }

    // ------------------------------------------------------------------ built-in groups and points

    /// <summary>Root group that runs first (setup, input, spawning).</summary>
    [UpdateBefore(typeof(SimulationGroup))]
    public struct InitializationGroup : ISystemGroup { }

    /// <summary>Root group for game logic. Systems without <see cref="UpdateInGroupAttribute"/> go here.</summary>
    [UpdateAfter(typeof(InitializationGroup)), UpdateBefore(typeof(PresentationGroup))]
    public struct SimulationGroup : ISystemGroup { }

    /// <summary>Root group that runs last (rendering, UI, output).</summary>
    [UpdateAfter(typeof(SimulationGroup))]
    public struct PresentationGroup : ISystemGroup { }

    /// <summary>Plays back at the start of <see cref="InitializationGroup"/>.</summary>
    [UpdateInGroup(typeof(InitializationGroup), OrderFirst = true)]
    public struct BeginInitializationCommandBuffer : ICommandBufferPoint { }

    /// <summary>Plays back at the end of <see cref="InitializationGroup"/>.</summary>
    [UpdateInGroup(typeof(InitializationGroup), OrderLast = true)]
    public struct EndInitializationCommandBuffer : ICommandBufferPoint { }

    /// <summary>Plays back at the start of <see cref="SimulationGroup"/>.</summary>
    [UpdateInGroup(typeof(SimulationGroup), OrderFirst = true)]
    public struct BeginSimulationCommandBuffer : ICommandBufferPoint { }

    /// <summary>Plays back at the end of <see cref="SimulationGroup"/>.</summary>
    [UpdateInGroup(typeof(SimulationGroup), OrderLast = true)]
    public struct EndSimulationCommandBuffer : ICommandBufferPoint { }

    /// <summary>Plays back at the start of <see cref="PresentationGroup"/>.</summary>
    [UpdateInGroup(typeof(PresentationGroup), OrderFirst = true)]
    public struct BeginPresentationCommandBuffer : ICommandBufferPoint { }

    /// <summary>Plays back at the end of <see cref="PresentationGroup"/>.</summary>
    [UpdateInGroup(typeof(PresentationGroup), OrderLast = true)]
    public struct EndPresentationCommandBuffer : ICommandBufferPoint { }
}
