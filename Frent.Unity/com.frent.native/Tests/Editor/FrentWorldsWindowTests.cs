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

        [SetUp]
        public void Open()
        {
            // an Editor started with -nographics opens the window too, but logs an error about its missing graphics device
            LogAssert.ignoreFailingMessages = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
        }

        [TearDown]
        public void Close()
        {
            if (window != null)
                window.Close();
            window = null;
            if (world.IsCreated)
                world.Dispose();
        }

        string[] Texts() => window.rootVisualElement.Query<Label>().ToList().Select(l => l.text).ToArray();

        [UnityTest]
        public IEnumerator TheWindowShowsAWorldAndFollowsItsEntities()
        {
            Assert.IsTrue(EditorApplication.ExecuteMenuItem("Window/Entities/Frent Worlds"));
            world = FrentWorlds.Create("Shown", 64);
            Entity target = world.CreateEntity(new UnitArmor { Value = 12 });
            Entity entity = world.CreateEntity(new UnitTarget { Value = target });
            window = FrentWorldsWindow.Show(world);
            for (int i = 0; i < 10 && window.rootVisualElement.childCount == 0; i++)
                yield return null;
            window.SelectWorld(world);
            CollectionAssert.Contains(Texts(), "2 entities, 2 chunks");

            window.SelectEntity(entity);
            CollectionAssert.Contains(Texts(), "UnitTarget");
            window.Search(target.Index.ToString());
            CollectionAssert.Contains(Texts(), "12");
            world.SetComponent(target, new UnitArmor { Value = 13 });
            window.Refresh();
            CollectionAssert.Contains(Texts(), "13");
            CollectionAssert.DoesNotContain(Texts(), "12");
        }

        [UnityTest]
        public IEnumerator TheWindowOutlivesItsWorld()
        {
            world = FrentWorlds.Create("Shown", 64);
            Entity entity = world.CreateEntity(new UnitArmor { Value = 12 });
            window = FrentWorldsWindow.Show(world);
            for (int i = 0; i < 10 && window.rootVisualElement.childCount == 0; i++)
                yield return null;
            window.SelectWorld(world);
            window.SelectEntity(entity);
            world.Dispose();
            window.Refresh();
            yield return null;
            CollectionAssert.DoesNotContain(Texts(), "12");

            world = FrentWorlds.Create("Shown", 64); // the next play session
            world.CreateEntity(new UnitArmor { Value = 14 });
            window.Refresh();
            CollectionAssert.Contains(Texts(), "1 entity, 1 chunk");
        }
    }
}
