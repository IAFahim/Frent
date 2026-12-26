using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.LowLevel;

namespace Frent.Native.UnityBridge
{
    /// <summary>
    /// Adds one entry, <see cref="FrentEndOfFrameSync"/>, as the last step of Unity's <c>PostLateUpdate</c> player-loop
    /// phase (after rendering) while at least one <see cref="FrentWorldBehaviour"/> uses
    /// <see cref="FrentSyncPoint.EndOfFrame"/>. That entry runs each such behaviour's sync point: complete the frame's jobs,
    /// play the command buffers back. The entry is removed again when the last behaviour unregisters, so the player loop is
    /// left as it was found. Main thread only.
    /// </summary>
    [global::Unity.Scripting.LifecycleManagement.AutoStaticsCleanup] // a play session starts with no behaviour registered
    public static partial class FrentPlayerLoop
    {
        /// <summary>The marker type of the player-loop entry (it shows under this name in the Profiler).</summary>
        public struct FrentEndOfFrameSync { }

        static List<FrentWorldBehaviour> s_endOfFrame;
        static List<FrentWorldBehaviour> s_runningCopy;

        /// <summary>True while the end-of-frame entry is in the current player loop.</summary>
        public static bool IsInstalled => Contains(PlayerLoop.GetCurrentPlayerLoop(), typeof(FrentEndOfFrameSync));

        /// <summary>Number of behaviours synced at the end of the frame.</summary>
        public static int RegisteredCount => s_endOfFrame == null ? 0 : s_endOfFrame.Count;

        internal static void RegisterEndOfFrame(FrentWorldBehaviour behaviour)
        {
            List<FrentWorldBehaviour> endOfFrame = s_endOfFrame ??= new List<FrentWorldBehaviour>();
            if (behaviour == null || endOfFrame.Contains(behaviour))
                return;
            endOfFrame.Add(behaviour);
            if (endOfFrame.Count == 1)
                Install();
        }

        internal static void Unregister(FrentWorldBehaviour behaviour)
        {
            if (s_endOfFrame == null || !s_endOfFrame.Remove(behaviour))
                return;
            if (s_endOfFrame.Count == 0)
                Uninstall();
        }

        static void RunEndOfFrame()
        {
            if (s_endOfFrame == null)
                return;
            List<FrentWorldBehaviour> runningCopy = s_runningCopy ??= new List<FrentWorldBehaviour>();
            runningCopy.Clear();
            runningCopy.AddRange(s_endOfFrame);
            for (int i = 0; i < runningCopy.Count; i++)
            {
                FrentWorldBehaviour behaviour = runningCopy[i];
                if (behaviour == null)
                    continue;
                try
                {
                    behaviour.SyncAtEndOfFrame();
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
            runningCopy.Clear();
        }

        static void Install()
        {
            PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
            if (Contains(loop, typeof(FrentEndOfFrameSync)))
                return;
            PlayerLoopSystem entry = new PlayerLoopSystem
            {
                type = typeof(FrentEndOfFrameSync),
                updateDelegate = RunEndOfFrame,
            };
            if (!AppendToPhase(ref loop, typeof(UnityEngine.PlayerLoop.PostLateUpdate), entry))
                throw new InvalidOperationException("Frent: the current player loop has no PostLateUpdate phase.");
            PlayerLoop.SetPlayerLoop(loop);
        }

        static void Uninstall()
        {
            PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
            if (Remove(ref loop, typeof(FrentEndOfFrameSync)))
                PlayerLoop.SetPlayerLoop(loop);
        }

        static bool Contains(PlayerLoopSystem system, Type type)
        {
            if (system.type == type)
                return true;
            if (system.subSystemList == null)
                return false;
            for (int i = 0; i < system.subSystemList.Length; i++)
                if (Contains(system.subSystemList[i], type))
                    return true;
            return false;
        }

        static bool AppendToPhase(ref PlayerLoopSystem system, Type phase, PlayerLoopSystem entry)
        {
            if (system.type == phase)
            {
                PlayerLoopSystem[] old = system.subSystemList ?? Array.Empty<PlayerLoopSystem>();
                PlayerLoopSystem[] grown = new PlayerLoopSystem[old.Length + 1];
                Array.Copy(old, grown, old.Length);
                grown[old.Length] = entry;
                system.subSystemList = grown;
                return true;
            }
            if (system.subSystemList == null)
                return false;
            for (int i = 0; i < system.subSystemList.Length; i++)
                if (AppendToPhase(ref system.subSystemList[i], phase, entry))
                    return true;
            return false;
        }

        static bool Remove(ref PlayerLoopSystem system, Type type)
        {
            if (system.subSystemList == null)
                return false;
            bool removed = false;
            List<PlayerLoopSystem> kept = null;
            for (int i = 0; i < system.subSystemList.Length; i++)
            {
                if (system.subSystemList[i].type == type)
                {
                    if (kept == null)
                    {
                        kept = new List<PlayerLoopSystem>(system.subSystemList.Length);
                        for (int k = 0; k < i; k++)
                            kept.Add(system.subSystemList[k]);
                    }
                    removed = true;
                    continue;
                }
                removed |= Remove(ref system.subSystemList[i], type);
                if (kept != null)
                    kept.Add(system.subSystemList[i]);
            }
            if (kept != null)
                system.subSystemList = kept.ToArray();
            return removed;
        }
    }
}
