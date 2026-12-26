using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Frent.Native.UnityBridge.EditorTools
{
    /// <summary>
    /// Window &gt; Entities &gt; Frent Worlds: the entities of the project's Frent worlds beside Unity's own Entities windows.
    /// Pick a world, find its archetypes by component name, and read an entity's components while the game runs.
    /// </summary>
    public sealed class FrentWorldsWindow : EditorWindow
    {
        const long RefreshMilliseconds = 250;

        [SerializeField] string worldName;
        [SerializeField] string search = "";

        readonly List<Archetype> archetypes = new List<Archetype>();
        readonly List<DataLine> lines = new List<DataLine>();
        NativeWorld world; // use it, and the archetypes, only while WorldLives: a disposed world's memory is gone
        ulong worldNumber;
        Archetype archetype;
        Entity entity;

        ToolbarMenu worldMenu;
        ToolbarSearchField searchField;
        Label summary, entityTitle, entityMissing;
        HelpBox noWorlds;
        VisualElement content, data;
        MultiColumnListView archetypeList;
        ListView entityList;

        [MenuItem("Window/Entities/Frent Worlds", priority = 3100)]
        public static void Open() => GetWindow<FrentWorldsWindow>();

        /// <summary>Opens the window on <paramref name="world"/>.</summary>
        public static FrentWorldsWindow Show(NativeWorld world)
        {
            FrentWorldsWindow window = GetWindow<FrentWorldsWindow>();
            window.SelectWorld(world);
            return window;
        }

        void CreateGUI()
        {
            titleContent = new GUIContent("Frent Worlds");
            minSize = new Vector2(480f, 240f);

            var toolbar = new Toolbar();
            worldMenu = new ToolbarMenu { tooltip = "The world to look at" };
            searchField = new ToolbarSearchField { value = search, tooltip = "Parts of component names (\"position velocity\"), or an entity's index" };
            searchField.style.flexGrow = 1f;
            searchField.RegisterValueChangedCallback(change => Search(change.newValue));
            summary = new Label();
            summary.style.unityTextAlign = TextAnchor.MiddleRight;
            summary.style.marginLeft = summary.style.marginRight = 6f;
            toolbar.Add(worldMenu);
            toolbar.Add(searchField);
            toolbar.Add(summary);
            rootVisualElement.Add(toolbar);

            noWorlds = new HelpBox("There is no Frent world now. Enter Play mode in a scene with a Frent World component, or create one with FrentWorlds.Create.", HelpBoxMessageType.Info);
            rootVisualElement.Add(noWorlds);

            var columns = new TwoPaneSplitView(1, 260f, TwoPaneSplitViewOrientation.Horizontal) { viewDataKey = "frent-worlds-columns" };
            columns.style.flexGrow = 1f;
            var left = new TwoPaneSplitView(0, 160f, TwoPaneSplitViewOrientation.Vertical) { viewDataKey = "frent-worlds-lists" };
            left.style.minWidth = 200f;
            left.Add(archetypeList = MakeArchetypeList());
            left.Add(entityList = MakeEntityList());
            columns.Add(left);
            columns.Add(MakeEntityPane());
            rootVisualElement.Add(content = columns);

            Refresh();
            rootVisualElement.schedule.Execute(Refresh).Every(RefreshMilliseconds);
        }

        MultiColumnListView MakeArchetypeList()
        {
            var list = new MultiColumnListView
            {
                itemsSource = archetypes,
                fixedItemHeight = 20f,
                selectionType = SelectionType.Single,
                showAlternatingRowBackgrounds = AlternatingRowBackground.ContentOnly,
            };
            void Column(string title, float width, bool stretch, Func<Archetype, string> text, string tooltip)
                => list.columns.Add(new Column
                {
                    title = title,
                    width = width,
                    stretchable = stretch,
                    makeCell = MakeCell,
                    bindCell = (cell, row) =>
                    {
                        var label = (Label)cell;
                        label.text = WorldLives && row < archetypes.Count ? text(archetypes[row]) : "";
                        label.tooltip = tooltip ?? label.text;
                    },
                });
            Column("Components", 220f, true, a => string.Join(", ", WorldInspection.ComponentNames(a)), null);
            Column("Entities", 70f, false, a => Number(a.EntityCount), "Entities with exactly these components");
            Column("Chunks", 60f, false, a => Number(a.ChunkCount), "16 KiB blocks of memory");
            Column("Full", 50f, false, a => Percent(a), "How much of the chunks' room is used");
            list.selectionChanged += _ => SelectArchetype(list.selectedIndex);
            return list;
        }

        ListView MakeEntityList()
        {
            var list = new ListView
            {
                fixedItemHeight = 18f,
                selectionType = SelectionType.Single,
                makeItem = MakeCell,
            };
            list.bindItem = (cell, row) =>
            {
                Entity shown = WorldLives && archetype.IsValid ? WorldInspection.EntityAt(archetype, row) : Entity.Null;
                ((Label)cell).text = shown == Entity.Null ? "" : WorldInspection.NameOf(shown);
            };
            list.selectionChanged += _ =>
            {
                if (list.selectedIndex >= 0 && WorldLives && archetype.IsValid)
                    SelectEntity(WorldInspection.EntityAt(archetype, list.selectedIndex));
            };
            return list;
        }

        VisualElement MakeEntityPane()
        {
            var pane = new ScrollView();
            pane.style.minWidth = 160f;
            pane.contentContainer.style.paddingLeft = pane.contentContainer.style.paddingRight = 6f;
            entityTitle = new Label();
            entityTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            entityTitle.style.marginTop = entityTitle.style.marginBottom = 4f;
            entityMissing = new Label("Select an entity to see its components.");
            entityMissing.style.whiteSpace = WhiteSpace.Normal;
            entityMissing.style.marginTop = 4f;
            pane.Add(entityTitle);
            pane.Add(entityMissing);
            pane.Add(data = new VisualElement());
            return pane;
        }

        static Label MakeCell()
        {
            var label = new Label();
            label.style.unityTextAlign = TextAnchor.MiddleLeft;
            label.style.paddingLeft = 4f;
            label.style.flexGrow = 1f;
            label.style.textOverflow = TextOverflow.Ellipsis;
            label.style.overflow = Overflow.Hidden;
            return label;
        }

        // ---- selection

        bool WorldLives => IndexOf(worldNumber) >= 0;

        static int IndexOf(ulong number)
        {
            IReadOnlyList<FrentWorldInfo> all = FrentWorlds.All;
            for (int i = 0; i < all.Count; i++)
                if (all[i].SequenceNumber == number)
                    return i;
            return -1;
        }

        /// <summary>Shows <paramref name="shown"/>, one of <see cref="FrentWorlds.All"/>.</summary>
        public void SelectWorld(NativeWorld shown)
        {
            foreach (FrentWorldInfo info in FrentWorlds.All)
                if (info.World == shown)
                    Take(info);
            Refresh();
        }

        void Take(in FrentWorldInfo info)
        {
            world = info.World;
            worldName = info.Name;
            worldNumber = info.SequenceNumber;
            archetype = default;
            archetypes.Clear();
            entity = Entity.Null;
        }

        /// <summary>Lists the archetypes that match <paramref name="text"/>, or shows the entity when it is an index.</summary>
        public void Search(string text)
        {
            search = text;
            if (WorldLives && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int index))
                SelectEntity(WorldInspection.EntityWithIndex(world, index));
            Refresh();
        }

        /// <summary>Shows the components of <paramref name="shown"/>.</summary>
        public void SelectEntity(Entity shown)
        {
            entity = shown;
            RefreshEntity();
        }

        void SelectArchetype(int row)
        {
            archetype = row >= 0 && row < archetypes.Count ? archetypes[row] : default;
            entityList.ClearSelection();
            RefreshEntityList();
        }

        // ---- refresh

        /// <summary>Reads the worlds again. Runs by itself while the window shows.</summary>
        public void Refresh()
        {
            if (content == null)
                return; // the window shows for the first time in a moment
            bool any = FindWorld();
            noWorlds.style.display = any ? DisplayStyle.None : DisplayStyle.Flex;
            content.style.display = any ? DisplayStyle.Flex : DisplayStyle.None;
            worldMenu.SetEnabled(any);
            if (!any)
            {
                worldMenu.text = "No world";
                summary.text = "";
                archetypeList.RefreshItems();
                RefreshEntityList();
                RefreshEntity();
                return;
            }
            worldMenu.text = worldName;
            summary.text = Count(world.EntityCount, "entity", "entities") + ", " + Count(world.TotalChunkCount, "chunk", "chunks");

            bool byIndex = int.TryParse(search, NumberStyles.None, CultureInfo.InvariantCulture, out _);
            WorldInspection.FindArchetypes(world, byIndex ? "" : search, archetypes);
            int row = archetype.IsValid ? archetypes.IndexOf(archetype) : -1;
            if (row < 0)
                archetype = default;
            archetypeList.RefreshItems();
            if (archetypeList.selectedIndex != row)
                archetypeList.SetSelectionWithoutNotify(row < 0 ? Array.Empty<int>() : new[] { row });
            RefreshEntityList();
            RefreshEntity();
        }

        /// <summary>
        /// Keeps the shown world while it lives; otherwise takes the newest one with its name (the next play session's), or
        /// the first. False when there is none.
        /// </summary>
        bool FindWorld()
        {
            IReadOnlyList<FrentWorldInfo> all = FrentWorlds.All;
            if (!WorldLives)
            {
                world = default;
                archetype = default;
                archetypes.Clear();
                entity = Entity.Null;
                if (all.Count == 0)
                    return false;
                int next = 0;
                for (int i = 0; i < all.Count; i++)
                    if (all[i].Name == worldName)
                        next = i;
                Take(all[next]);
            }

            worldMenu.menu.ClearItems();
            for (int i = 0; i < all.Count; i++)
            {
                NativeWorld choice = all[i].World;
                string label = all[i].Name.Replace('/', '\u2215') + " (" + Number(choice.EntityCount) + ")";
                worldMenu.menu.AppendAction(label, _ => SelectWorld(choice), choice == world ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);
            }
            return true;
        }

        void RefreshEntityList()
        {
            int count = archetype.IsValid ? archetype.EntityCount : 0;
            if (entityList.itemsSource is RowNumbers rows && rows.Count == count)
            {
                entityList.RefreshItems();
                return;
            }
            entityList.itemsSource = new RowNumbers(count);
            entityList.Rebuild();
        }

        void RefreshEntity()
        {
            if (data == null)
                return;
            bool alive = WorldLives && WorldInspection.ReadEntity(world, entity, lines);
            entityTitle.style.display = entity == Entity.Null ? DisplayStyle.None : DisplayStyle.Flex;
            entityTitle.text = WorldInspection.NameOf(entity) + (alive ? "" : " no longer exists");
            entityMissing.style.display = entity == Entity.Null ? DisplayStyle.Flex : DisplayStyle.None;
            if (!alive)
                lines.Clear();
            while (data.childCount > lines.Count)
                data.RemoveAt(data.childCount - 1);
            for (int i = 0; i < lines.Count; i++)
            {
                if (i == data.childCount)
                    data.Add(new DataRow(this));
                ((DataRow)data[i]).Show(lines[i]);
            }
        }

        static string Number(int value) => value.ToString("N0", CultureInfo.InvariantCulture);

        static string Count(int value, string one, string many) => Number(value) + " " + (value == 1 ? one : many);

        static string Percent(Archetype a)
            => a.ChunkCount == 0 ? "" : (100f * a.EntityCount / ((float)a.ChunkCount * a.ChunkCapacity)).ToString("0", CultureInfo.InvariantCulture) + "%";

        /// <summary>A line of the entity's data. A value that names an entity can be clicked.</summary>
        sealed class DataRow : VisualElement
        {
            readonly Label fieldName = new Label(), fieldValue = new Label();
            Entity target;

            public DataRow(FrentWorldsWindow window)
            {
                style.flexDirection = FlexDirection.Row;
                fieldName.style.width = Length.Percent(45f);
                fieldName.style.textOverflow = TextOverflow.Ellipsis;
                fieldName.style.overflow = Overflow.Hidden;
                fieldValue.style.flexGrow = 1f;
                fieldValue.style.flexShrink = 1f;
                fieldValue.selection.isSelectable = true;
                Add(fieldName);
                Add(fieldValue);
                fieldValue.RegisterCallback<ClickEvent>(_ =>
                {
                    if (target != Entity.Null)
                        window.SelectEntity(target);
                });
            }

            public void Show(in DataLine line)
            {
                bool component = line.Depth == 0;
                fieldName.text = line.Name;
                fieldName.style.paddingLeft = line.Depth * 12f;
                fieldName.style.unityFontStyleAndWeight = component ? FontStyle.Bold : FontStyle.Normal;
                style.marginTop = component ? 6f : 0f;
                fieldValue.text = line.Value;
                target = line.Entity;
                fieldValue.tooltip = target == Entity.Null ? "" : "Show this entity";
            }
        }

        /// <summary>As many list rows as an archetype has entities, without a list of them.</summary>
        sealed class RowNumbers : IList
        {
            public RowNumbers(int count) => Count = count;
            public int Count { get; }
            public object this[int index] { get => index; set => throw new NotSupportedException(); }
            public bool IsFixedSize => true;
            public bool IsReadOnly => true;
            public bool IsSynchronized => false;
            public object SyncRoot => this;
            public int IndexOf(object value) => value is int row && row >= 0 && row < Count ? row : -1;
            public bool Contains(object value) => IndexOf(value) >= 0;
            public int Add(object value) => throw new NotSupportedException();
            public void Clear() => throw new NotSupportedException();
            public void Insert(int index, object value) => throw new NotSupportedException();
            public void Remove(object value) => throw new NotSupportedException();
            public void RemoveAt(int index) => throw new NotSupportedException();
            public void CopyTo(Array array, int index)
            {
                for (int i = 0; i < Count; i++)
                    array.SetValue(i, index + i);
            }
            public IEnumerator GetEnumerator()
            {
                for (int i = 0; i < Count; i++)
                    yield return i;
            }
        }
    }
}
