using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Frent.Native.UnityBridge.EditorTools
{
    /// <summary>The Inspector of <see cref="FrentWorldBehaviour"/>: its settings, and what is in the world while it runs.</summary>
    [CustomEditor(typeof(FrentWorldBehaviour))]
    public sealed class FrentWorldBehaviourEditor : Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);

            var live = new VisualElement { name = "frent-world-live" };
            live.style.marginTop = 6f;
            var contents = new Label { name = "frent-world-contents" };
            contents.style.whiteSpace = WhiteSpace.Normal;
            contents.style.marginLeft = 3f;
            live.Add(contents);
            var open = new Button(() => FrentWorldsWindow.Show(((FrentWorldBehaviour)target).World)) { text = "Show entities" };
            live.Add(open);
            root.Add(live);

            void Refresh()
            {
                var behaviour = (FrentWorldBehaviour)target;
                bool running = behaviour != null && behaviour.IsCreated;
                live.style.display = running ? DisplayStyle.Flex : DisplayStyle.None;
                if (running)
                    contents.text = Describe(behaviour);
            }
            Refresh();
            root.schedule.Execute(Refresh).Every(250);
            return root;
        }

        internal static string Describe(FrentWorldBehaviour behaviour)
        {
            NativeWorld world = behaviour.World;
            var text = new StringBuilder();
            text.AppendFormat(CultureInfo.InvariantCulture, "{0:N0} entities in {1:N0} chunks of 16 KiB", world.EntityCount, world.TotalChunkCount);
            FrentSystemGroup systems = behaviour.Systems;
            if (systems != null && systems.Count > 0)
            {
                text.Append("\nSystems: ");
                for (int i = 0; i < systems.Count; i++)
                    text.Append(i == 0 ? "" : ", ").Append(systems.GetSystemType(i).Name);
            }
            return text.ToString();
        }
    }
}
