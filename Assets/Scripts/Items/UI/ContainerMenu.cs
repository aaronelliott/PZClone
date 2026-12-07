using System.Collections.Generic;
using Game.Combat;
using Game.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace Game.Items.UI
{
    /// <summary>
    /// The one menu for taking, putting, dropping and picking up. Put it on the player, next to the player's own
    /// ContainerComponent (shown in the left panel).
    ///
    /// Opens two ways:
    ///   - searching a container (context action button near a ContainerComponent): that container on the right;
    ///   - the Inventory button (gamepad View, keyboard Tab): the Floor on the right.
    /// The right panel has a tab per source in reach: the searched container, the Floor and any other searchable
    /// containers nearby.
    ///
    /// The game keeps running. While open, the Player action map is off (no moving or fighting) and the UI map
    /// is on: stick / d-pad up and down move through rows, the left stick's left / right switches panels, A moves
    /// one item, X the whole row, d-pad left / right (keyboard 1 / 2) put the selected weapon in the West / East
    /// quick slot (PlayerEquipment), LB / RB switch tabs, B or the Inventory button close it. It also closes when the player is hit, or when the
    /// searched container is out of reach or gone. Every move goes through Inventory.TryTransfer.
    /// </summary>
    [RequireComponent(typeof(ContainerComponent))]
    public class ContainerMenu : MonoBehaviour
    {
        [Tooltip("The project's input actions (InputSystem_Actions). If empty, taken from the PlayerContextAction's " +
                 "action. The menu uses Player/Inventory to open, and UI/Navigate, Submit, Cancel, Inventory, MoveAll, " +
                 "PreviousTab and NextTab while open.")]
        [SerializeField] private InputActionAsset inputActions;

        [Header("Floor")]
        [Tooltip("Ground items within this distance of the player are on the Floor (m).")]
        [SerializeField, Min(0.25f)] private float floorRadius = 1.5f;

        [Header("Look")]
        [Tooltip("Opacity of the panel backgrounds: the game shows through slightly.")]
        [SerializeField, Range(0f, 1f)] private float panelOpacity = 0.85f;
        [Tooltip("Colour of a total that is over capacity, and of messages.")]
        [SerializeField] private Color warningColor = new Color(1f, 0.55f, 0.2f);
        [Tooltip("How long a message such as \"Cabinet is full\" stays up (s).")]
        [SerializeField, Min(0.5f)] private float messageSeconds = 3f;

        [Header("Closing")]
        [Tooltip("The menu closes when the searched container is further than its interact range plus this (m).")]
        [SerializeField, Min(0f)] private float reachMargin = 0.5f;

        private class Tab
        {
            public string name;
            public ItemContainer container;
            public ContainerComponent component; // null for the Floor
        }

        /// <summary>True while any container menu is open.</summary>
        public static bool IsAnyOpen { get; private set; }

        private ContainerComponent own;
        private PlayerEquipment equipment;
        private HitReceiver hitReceiver;
        private FloorContainer floor;
        private ContainerMenuView view;

        private InputAction openAction;
        private InputActionMap uiMap;
        private InputAction closeAction;
        private InputAction cancelAction;
        private InputAction moveAllAction;
        private InputAction assignWestAction;
        private InputAction assignEastAction;
        private InputAction previousTabAction;
        private InputAction nextTabAction;
        private readonly List<InputAction> suspendedPlayerActions = new List<InputAction>();

        private ContainerComponent searched;
        private bool hasSearched; // opened by searching (searched may since have been destroyed)
        private readonly List<Tab> tabs = new List<Tab>();
        private int currentTab;
        private ItemContainer shownRight;
        private int openedFrame = -1;
        private bool dirty;
        private MenuSide lastSide;
        private int lastIndex;

        // The rows on screen: groups of identical items, in the order shown.
        private readonly List<List<ItemInstance>> leftGroups = new List<List<ItemInstance>>();
        private readonly List<List<ItemInstance>> rightGroups = new List<List<ItemInstance>>();

        public bool IsOpen { get; private set; }

        private void Awake()
        {
            own = GetComponent<ContainerComponent>();
            equipment = GetComponent<PlayerEquipment>();
            hitReceiver = GetComponent<HitReceiver>();
            floor = new FloorContainer(transform, floorRadius);

            if (inputActions == null)
            {
                var contextAction = GetComponent<PlayerContextAction>();
                inputActions = contextAction != null ? contextAction.ActionAsset : null;
            }
            if (inputActions == null)
            {
                Debug.LogWarning($"{name}: ContainerMenu has no Input Actions, so it can't be opened.", this);
                return;
            }

            openAction = inputActions.FindAction("Player/Inventory");
            uiMap = inputActions.FindActionMap("UI");
            closeAction = inputActions.FindAction("UI/Inventory");
            cancelAction = inputActions.FindAction("UI/Cancel");
            moveAllAction = inputActions.FindAction("UI/MoveAll");
            assignWestAction = inputActions.FindAction("UI/AssignWest");
            assignEastAction = inputActions.FindAction("UI/AssignEast");
            previousTabAction = inputActions.FindAction("UI/PreviousTab");
            nextTabAction = inputActions.FindAction("UI/NextTab");

            if (openAction == null || uiMap == null || closeAction == null || moveAllAction == null
                || previousTabAction == null || nextTabAction == null)
            {
                Debug.LogWarning($"{name}: ContainerMenu's Input Actions are missing Player/Inventory or one of UI/Inventory, " +
                                 "MoveAll, PreviousTab, NextTab.", this);
            }
        }

        private void OnEnable()
        {
            if (openAction != null)
            {
                openAction.Enable();
                openAction.performed += OnOpenPressed;
            }
            if (hitReceiver != null)
            {
                hitReceiver.OnHit += OnPlayerHit;
            }
            ContainerComponent.OnSearchableContainersChanged += OnSearchableContainersChanged;
        }

        private void OnDisable()
        {
            if (openAction != null)
            {
                openAction.performed -= OnOpenPressed;
            }
            if (hitReceiver != null)
            {
                hitReceiver.OnHit -= OnPlayerHit;
            }
            ContainerComponent.OnSearchableContainersChanged -= OnSearchableContainersChanged;
            Close();
        }

        private void OnDestroy()
        {
            if (view != null)
            {
                Destroy(view.gameObject);
            }
        }

        private void OnOpenPressed(InputAction.CallbackContext ctx)
        {
            Open(null);
        }

        private void OnPlayerHit(HitInfo hit)
        {
            Close();
        }

        // ---------------------------------------------------------------- open / close

        /// <summary>Opens the menu with container on the right, or the Floor if container is null.</summary>
        public void Open(ContainerComponent container)
        {
            if (inputActions == null || own == null || own.Container == null)
            {
                return;
            }
            if (IsOpen)
            {
                Close();
            }

            EnsureView();
            EnsureEventSystem();

            searched = container;
            hasSearched = container != null;
            floor.Radius = floorRadius;
            floor.Refresh();
            BuildTabs(container != null ? container.Container : floor);

            SwitchToMenuInput();
            IsOpen = true;
            IsAnyOpen = true;
            openedFrame = Time.frameCount;

            own.Container.OnChanged += MarkDirty;
            if (equipment != null)
            {
                equipment.OnChanged += MarkDirty;
            }
            view.PanelOpacity = panelOpacity;
            view.ClearMessage();
            view.Visible = true;
            ShowCurrentTab();
            Redraw();

            // Searching: start on what's in the container. Own inventory: start on what's carried.
            lastSide = container != null ? MenuSide.Right : MenuSide.Left;
            lastIndex = 0;
            view.Select(lastSide, lastIndex);
        }

        public void Close()
        {
            if (!IsOpen)
            {
                return;
            }
            IsOpen = false;
            IsAnyOpen = false;

            own.Container.OnChanged -= MarkDirty;
            if (equipment != null)
            {
                equipment.OnChanged -= MarkDirty;
            }
            if (shownRight != null)
            {
                shownRight.OnChanged -= MarkDirty;
                shownRight = null;
            }
            searched = null;
            hasSearched = false;
            tabs.Clear();

            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
            view.Visible = false;
            RestorePlayerInput(); // control returns on this frame
        }

        // The Player map's actions (whichever the player's scripts had on) go off, the UI map comes on.
        private void SwitchToMenuInput()
        {
            suspendedPlayerActions.Clear();
            InputActionMap playerMap = openAction != null ? openAction.actionMap : inputActions.FindActionMap("Player");
            if (playerMap != null)
            {
                foreach (InputAction action in playerMap.actions)
                {
                    if (action.enabled)
                    {
                        suspendedPlayerActions.Add(action);
                        action.Disable();
                    }
                }
            }
            uiMap?.Enable();
        }

        private void RestorePlayerInput()
        {
            uiMap?.Disable();
            foreach (InputAction action in suspendedPlayerActions)
            {
                action.Enable();
            }
            suspendedPlayerActions.Clear();
        }

        private void EnsureView()
        {
            if (view != null)
            {
                return;
            }
            view = ContainerMenuView.Create(panelOpacity, warningColor);
            view.RowSubmitted += OnRowSubmitted;
        }

        // The menu needs an EventSystem driven by the Input System, using this project's UI actions.
        private void EnsureEventSystem()
        {
            if (EventSystem.current != null)
            {
                if (EventSystem.current.GetComponent<InputSystemUIInputModule>() == null)
                {
                    Debug.LogWarning("ContainerMenu: the scene's EventSystem has no Input System UI Input Module, so the " +
                                     "menu may not respond to the gamepad.", EventSystem.current);
                }
                return;
            }

            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            var module = go.AddComponent<InputSystemUIInputModule>();
            module.move = Reference("UI/Navigate");
            module.submit = Reference("UI/Submit");
            module.cancel = Reference("UI/Cancel");
            module.point = Reference("UI/Point");
            module.leftClick = Reference("UI/Click");
            module.rightClick = Reference("UI/RightClick");
            module.middleClick = Reference("UI/MiddleClick");
            module.scrollWheel = Reference("UI/ScrollWheel");
        }

        private InputActionReference Reference(string actionPath)
        {
            InputAction action = inputActions.FindAction(actionPath);
            return action != null ? InputActionReference.Create(action) : null;
        }

        // ---------------------------------------------------------------- tabs

        private void BuildTabs(ItemContainer keep)
        {
            tabs.Clear();
            if (searched != null)
            {
                tabs.Add(new Tab { name = searched.DisplayName, container = searched.Container, component = searched });
            }
            tabs.Add(new Tab { name = floor.Name, container = floor });

            var nearby = new List<ContainerComponent>();
            foreach (ContainerComponent other in ContainerComponent.SearchableContainers)
            {
                if (other != searched && other != own && other.Container != null && other.IsInReach(transform))
                {
                    nearby.Add(other);
                }
            }
            nearby.Sort((a, b) => a.DistanceTo(transform).CompareTo(b.DistanceTo(transform)));
            foreach (ContainerComponent other in nearby)
            {
                tabs.Add(new Tab { name = other.DisplayName, container = other.Container, component = other });
            }

            currentTab = Mathf.Max(0, tabs.FindIndex(t => t.container == keep));
        }

        private void OnSearchableContainersChanged()
        {
            if (!IsOpen)
            {
                return;
            }
            BuildTabs(shownRight);
            ShowCurrentTab();
            MarkDirty();
        }

        private void SwitchTab(int step)
        {
            if (tabs.Count <= 1)
            {
                return;
            }
            currentTab = (currentTab + step + tabs.Count) % tabs.Count;
            ShowCurrentTab();
            Redraw();
            if (lastSide == MenuSide.Right)
            {
                lastIndex = 0;
                view.Select(MenuSide.Right, 0);
            }
        }

        private void ShowCurrentTab()
        {
            ItemContainer container = tabs[currentTab].container;
            if (container == floor)
            {
                floor.Refresh();
            }
            if (shownRight != container)
            {
                if (shownRight != null)
                {
                    shownRight.OnChanged -= MarkDirty;
                }
                shownRight = container;
                shownRight.OnChanged += MarkDirty;
            }
        }

        // ---------------------------------------------------------------- input and moving items

        private void Update()
        {
            if (!IsOpen)
            {
                return;
            }

            // The press that opened the menu must not also act in it.
            if (Time.frameCount == openedFrame)
            {
                return;
            }

            if (WasPressed(cancelAction) || WasPressed(closeAction))
            {
                Close();
                return;
            }

            if (hasSearched && (searched == null || !searched.isActiveAndEnabled || !searched.Searchable
                || !searched.IsInReach(transform, reachMargin)))
            {
                Close();
                return;
            }

            // Another container in a tab that is gone (e.g. destroyed): drop its tab.
            Tab tab = tabs[currentTab];
            if (tab.component == null && tab.container != floor)
            {
                BuildTabs(floor);
                ShowCurrentTab();
                dirty = true;
            }

            if (WasPressed(previousTabAction))
            {
                SwitchTab(-1);
            }
            else if (WasPressed(nextTabAction))
            {
                SwitchTab(1);
            }
            else if (WasPressed(moveAllAction))
            {
                if (view.TryGetSelection(out MenuSide side, out int index))
                {
                    MoveRow(side, index, all: true);
                }
            }
            else if (WasPressed(assignWestAction))
            {
                AssignSelected(QuickSlot.West);
            }
            else if (WasPressed(assignEastAction))
            {
                AssignSelected(QuickSlot.East);
            }

            KeepSelection();
        }

        private void LateUpdate()
        {
            if (IsOpen && dirty)
            {
                Redraw();
            }
        }

        private static bool WasPressed(InputAction action) => action != null && action.WasPressedThisFrame();

        private void OnRowSubmitted(MenuSide side, int index)
        {
            if (!IsOpen || Time.frameCount == openedFrame)
            {
                return;
            }
            MoveRow(side, index, all: false);
        }

        // Puts the selected row's item in a quick slot. Only items the player carries, and only weapons.
        private void AssignSelected(QuickSlot slot)
        {
            if (equipment == null || !view.TryGetSelection(out MenuSide side, out int index))
            {
                return;
            }
            List<List<ItemInstance>> groups = side == MenuSide.Left ? leftGroups : rightGroups;
            if (index < 0 || index >= groups.Count)
            {
                return;
            }

            ItemInstance item = groups[index][0];
            if (side == MenuSide.Right)
            {
                view.ShowMessage(PlayerEquipment.IsEquippable(item) ? $"Take {item.DisplayName} first" : $"Can't equip {item.DisplayName}",
                    messageSeconds);
                return;
            }
            if (!equipment.Assign(item, slot, out string message) && !string.IsNullOrEmpty(message))
            {
                view.ShowMessage(message, messageSeconds);
            }
            Redraw();
            view.Select(side, index);
        }

        /// <summary>Moves one item (or the whole row) of the group at index to the other panel.</summary>
        private void MoveRow(MenuSide side, int index, bool all)
        {
            List<List<ItemInstance>> groups = side == MenuSide.Left ? leftGroups : rightGroups;
            if (index < 0 || index >= groups.Count)
            {
                return;
            }

            ItemContainer from = side == MenuSide.Left ? own.Container : shownRight;
            ItemContainer to = side == MenuSide.Left ? shownRight : own.Container;
            var toMove = all ? new List<ItemInstance>(groups[index]) : new List<ItemInstance> { groups[index][0] };

            foreach (ItemInstance item in toMove)
            {
                if (!Inventory.TryTransfer(item, from, to, out string reason))
                {
                    if (!string.IsNullOrEmpty(reason))
                    {
                        view.ShowMessage(reason, messageSeconds);
                    }
                    break;
                }
            }

            Redraw();
            // Stay on the same row, or the one above if this row emptied, so repeated presses are quick.
            lastSide = side;
            lastIndex = index;
            view.Select(side, index);
        }

        // Puts the selection back if something (a mouse click on nothing, a redraw) took it away.
        private void KeepSelection()
        {
            if (view.TryGetSelection(out MenuSide side, out int index))
            {
                lastSide = side;
                lastIndex = index;
            }
            else
            {
                view.Select(lastSide, lastIndex);
            }
        }

        // ---------------------------------------------------------------- drawing

        private void MarkDirty()
        {
            dirty = true;
        }

        private void Redraw()
        {
            dirty = false;
            Group(own.Container, leftGroups, equipment);
            Group(shownRight, rightGroups, null);

            view.ShowPanel(MenuSide.Left, own.Container.Name, own.Container.EncumbranceText, own.Container.IsOverCapacity,
                Rows(leftGroups, equipment));
            view.ShowPanel(MenuSide.Right, shownRight.Name, shownRight.EncumbranceText, shownRight.IsOverCapacity,
                Rows(rightGroups, null));

            var names = new List<string>(tabs.Count);
            foreach (Tab tab in tabs)
            {
                names.Add(tab.name);
            }
            view.ShowTabs(names, currentTab);
        }

        // Identical items share one row, in the order they first appear. A slotted item is always its own row,
        // so it's clear which one is assigned.
        private static void Group(ItemContainer container, List<List<ItemInstance>> groups, PlayerEquipment slots)
        {
            groups.Clear();
            foreach (ItemInstance item in container.Items)
            {
                bool slotted = slots != null && slots.SlotOf(item) != QuickSlot.None;
                List<ItemInstance> group = slotted ? null : groups.Find(g => g[0].GroupsWith(item)
                    && (slots == null || slots.SlotOf(g[0]) == QuickSlot.None));
                if (group == null)
                {
                    group = new List<ItemInstance>();
                    groups.Add(group);
                }
                group.Add(item);
            }
        }

        private static List<MenuRow> Rows(List<List<ItemInstance>> groups, PlayerEquipment slots)
        {
            var rows = new List<MenuRow>(groups.Count);
            foreach (List<ItemInstance> group in groups)
            {
                ItemInstance first = group[0];
                float total = 0f;
                foreach (ItemInstance item in group)
                {
                    total += item.Encumbrance;
                }
                QuickSlot slot = slots != null ? slots.SlotOf(first) : QuickSlot.None;
                string suffix = slot == QuickSlot.West ? " [W]" : slot == QuickSlot.East ? " [E]" : "";
                rows.Add(new MenuRow
                {
                    label = (group.Count > 1 ? $"{first.DisplayName} ×{group.Count}" : first.DisplayName) + suffix,
                    encumbrance = Encumbrances.Format(total),
                    icon = first.Definition.Icon,
                });
            }
            return rows;
        }

        // Clears the flag left over from a previous play session when domain reload is disabled.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            IsAnyOpen = false;
        }
    }
}
