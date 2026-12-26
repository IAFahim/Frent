using System.Collections.Generic;

namespace Frent.Native.UnityBridge
{
    /// <summary>One entry of <see cref="FrentWorlds.All"/>.</summary>
    public readonly struct FrentWorldInfo
    {
        /// <summary>The name given at creation, or a <see cref="FrentWorldBehaviour"/>'s GameObject name.</summary>
        public readonly string Name;

        /// <summary>The world. Created, for as long as the entry is listed.</summary>
        public readonly NativeWorld World;

        /// <summary>Different for every world ever listed, also when a new one gets the memory of a disposed one.</summary>
        public readonly ulong SequenceNumber;

        internal FrentWorldInfo(string name, in NativeWorld world, ulong sequenceNumber)
        {
            Name = name;
            World = world;
            SequenceNumber = sequenceNumber;
        }
    }

    /// <summary>
    /// The project's Frent worlds, as <c>World.All</c> lists Unity's own. A world is listed from its creation to its
    /// <c>Dispose</c>. The Frent Worlds window (Window &gt; Entities) shows this list. Main thread only.
    /// </summary>
    public static class FrentWorlds
    {
        // Worlds outlive a play session when nobody disposes them, and each one leaves the list by itself.
        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly List<FrentWorldInfo> s_all = new List<FrentWorldInfo>();
        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static ulong s_created;

        /// <summary>Every world that was created with Unity's memory and not disposed yet, oldest first.</summary>
        public static IReadOnlyList<FrentWorldInfo> All => s_all;

        /// <summary>
        /// Creates a world in Unity's persistent memory. Dispose it when you are done, for example in <c>OnDestroy</c>.
        /// </summary>
        /// <param name="name">Shown in the Frent Worlds window; two worlds may share one.</param>
        /// <param name="initialEntityCapacity">Entity slots reserved now; the world grows past this on demand.</param>
        /// <param name="hugePages">Where the world's 2 MiB chunk slabs come from.</param>
        public static NativeWorld Create(string name, int initialEntityCapacity = 1024, FrentHugePages hugePages = FrentHugePages.Auto)
            => new FrentUnityAllocator(hugePages).CreateWorld(initialEntityCapacity, name);

        /// <summary>The world's name in the list, or null when it is not listed.</summary>
        public static string GetName(this NativeWorld world)
        {
            int index = IndexOf(in world);
            return index < 0 ? null : s_all[index].Name;
        }

        internal static void Add(in NativeWorld world, string name)
        {
            _ = FrentJobHost.Instance; // connected, so that it hears of the dispose
            HostJobSystem.Watch(world);
            s_all.Add(new FrentWorldInfo(string.IsNullOrEmpty(name) ? "World" : name, in world, ++s_created));
        }

        internal static void Remove(in NativeWorld world)
        {
            int index = IndexOf(in world);
            if (index >= 0)
                s_all.RemoveAt(index);
        }

        static int IndexOf(in NativeWorld world)
        {
            for (int i = 0; i < s_all.Count; i++)
                if (s_all[i].World == world)
                    return i;
            return -1;
        }
    }
}
