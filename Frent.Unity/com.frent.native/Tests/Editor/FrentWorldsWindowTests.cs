using System.Collections;
using System.Linq;
using Frent.Native.UnityBridge.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Frent.Native.UnityBridge.EditorTests
{
    /// <summary>The Frent Worlds window itself. In Unity only: CompileCheck has no stand-in for the Editor's UI.</summary>
    public sealed class FrentWorldsWindowTests
    {
        NativeWorld world;
        FrentWorldsWindow window;

        [TearDown]
        public void DisposeWorld()
        {
            if (world.IsCreated)
                world.Dispose();
        }

        /// <summary>
        /// Opens the window and waits for its content. An Editor started with -nographics shows windows too, but logs an
        /// error of its own about the missing graphics device whenever one opens or closes.
        /// </summary>
        IEnumerator Open()
        {
            LogAssert.ignoreFailingMessages = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
            Assert.IsTrue(EditorApplication.ExecuteMenuItem("Window/Entities/Frent Worlds"));
            window = FrentWorldsWindow.Show(world);
            for (int i = 0; i < 10 && window.rootVisualElement.childCount == 0; i++)
                yield return null;
            Assert.IsTrue(window.rootVisualElement.childCount > 0, "the window has content");
            window.SelectWorld(world);
        }

        void Close()
        {
            window.Close();
            window = null;
            LogAssert.ignoreFailingMessages = false;
        }

        string[] Texts() => window.rootVisualElement.Query<Label>().ToList().Select(l => l.text).ToArray();

        [UnityTest]
        public IEnumerator TheWindowShowsAWorldAndFollowsItsEntities()
        {
            world = FrentWorlds.Create("Shown", 64);
            Entity target = world.CreateEntity(new UnitArmor { Value = 12 });
            Entity entity = world.CreateEntity(new UnitTarget { Value = target });
            yield return Open();
            CollectionAssert.Contains(Texts(), "2 entities, 2 chunks");

            window.SelectEntity(entity);
            CollectionAssert.Contains(Texts(), "UnitTarget");
            window.Search(target.Index.ToString());
            CollectionAssert.Contains(Texts(), "12");
            world.SetComponent(target, new UnitArmor { Value = 13 });
            window.Refresh();
            CollectionAssert.Contains(Texts(), "13");
            CollectionAssert.DoesNotContain(Texts(), "12");
            Close();
        }

        [UnityTest]
        public IEnumerator TheWindowOutlivesItsWorld()
        {
            world = FrentWorlds.Create("Shown", 64);
            Entity entity = world.CreateEntity(new UnitArmor { Value = 12 });
            yield return Open();
            window.SelectEntity(entity);
            CollectionAssert.Contains(Texts(), "12");
            world.Dispose();
            window.Refresh();
            yield return null;
            CollectionAssert.DoesNotContain(Texts(), "12");

            world = FrentWorlds.Create("Shown", 64); // the next play session
            world.CreateEntity(new UnitArmor { Value = 14 });
            window.Refresh();
            CollectionAssert.Contains(Texts(), "1 entity, 1 chunk");
            Close();
        }
    }
}
