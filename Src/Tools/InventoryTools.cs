using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using KSP.UI.Screens;
using UnityEngine;
using UnityEngine.UI;

namespace com.github.lhervier.ksp.util.mcpserver
{
    /// <summary>
    /// Tools that read the inventories the player sees, slot by slot, with where each slot lies on screen, and the
    /// part held by the mouse: what a protocol needs to move parts between inventories with mouse_click.
    /// </summary>
    internal static class InventoryTools
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        // Private in ModuleInventoryPart: the volume and mass of the parts stored, which volumeCapacity and
        // massCapacity show, plus the part held while it previews a store.
        private static readonly FieldInfo VolumeOccupied = typeof(ModuleInventoryPart).GetField("volumeOccupied", Private);
        private static readonly FieldInfo MassOccupied = typeof(ModuleInventoryPart).GetField("massOccupied", Private);
        private static readonly FieldInfo GroupButton = typeof(UIPartActionGroup).GetField("button", Private);

        // Private in ModuleInventoryPart: the ground part being placed in front of the kerbal after the deploy icon of
        // its slot was clicked, the slot it comes from, the checks the jump key makes before it deploys it, and what
        // ModuleInventoryPart.Update does then.
        private static readonly FieldInfo PlacedPart = typeof(ModuleInventoryPart).GetField("selectedPart", Private);
        private static readonly FieldInfo PendingIndex = typeof(ModuleInventoryPart).GetField("placementPendingIndex", Private);
        private static readonly FieldInfo FullyCreated = typeof(ModuleInventoryPart).GetField("partFullyCreated", Private);
        private static readonly FieldInfo InsideCap = typeof(ModuleInventoryPart).GetField("placementInsideCap", Private);
        private static readonly FieldInfo OnTerrain = typeof(ModuleInventoryPart).GetField("placementonTerrain", Private);
        private static readonly FieldInfo CoolDown = typeof(ModuleInventoryPart).GetField("placementCoolDown", Private);
        private static readonly FieldInfo CoolDownTimer = typeof(ModuleInventoryPart).GetField("placementCooldownTimer", Private);
        private static readonly MethodInfo DeletePartObject = typeof(ModuleInventoryPart).GetMethod("DeletePartObject", Private);
        private static readonly FieldInfo Grid = typeof(ModuleInventoryPart).GetField("grid", Private);
        private static readonly MethodInfo DeployGroundPart = typeof(ModuleInventoryPart).GetMethod("DeployGroundPart", Private);
        // Protected in ModuleGroundPart: true once the part is riveted to the ground, its screws in.
        private static readonly FieldInfo DeployedOnGround = typeof(ModuleGroundPart).GetField("deployedOnGround", Private);

        public static IEnumerable<Tool> All()
        {
            yield return new Tool("read_inventories",
                "Reads the inventories shown (part windows, EVA construction or cargo panel, editor panel): part, " +
                "kerbal, volume and mass, slots with part, quantity and on-screen point for mouse_click, " +
                "collapsed, with the point that expands it (expand); and the part held by the mouse (held), with its stack and source slot.",
                Schema.Object(), ReadInventories) { Concurrent = true };
            yield return new Tool("deploy_ground_part",
                "Deploys the ground part shown in front of the kerbal on EVA being flown, once the deploy icon of its " +
                "inventory slot was clicked, as the jump key (Space) does: refused, as the key is, while the part " +
                "touches something, is not fully created, is out of reach or off the ground. Waits until the new " +
                "vessel is riveted to the ground, its screws in, and answers with its id and name.",
                Schema.Object(
                    Schema.P("timeout", "number", "seconds to wait for the part to be riveted (default 20)")),
                DeployGroundPartTool);
        }

        private static IEnumerator DeployGroundPartTool(ToolCall call)
        {
            Vessel vessel = FlightGlobals.ActiveVessel;
            if (vessel == null || !vessel.isEVA)
            {
                call.Fail("the active vessel is not a kerbal on EVA");
                yield break;
            }
            ModuleInventoryPart module = vessel.rootPart.FindModuleImplementing<ModuleInventoryPart>();
            Part placed = module != null ? (Part)PlacedPart.GetValue(module) : null;
            if (placed == null)
            {
                call.Fail(vessel.vesselName + " is placing no part: click the deploy icon of its slot first");
                yield break;
            }
            // The checks of ModuleInventoryPart.Update before it deploys the part on the jump key.
            List<string> refused = new List<string>();
            if (placed.currentCollisions.Count != 0)
            {
                refused.Add("it touches something");
            }
            if (!(bool)FullyCreated.GetValue(module))
            {
                refused.Add("it is not fully created yet");
            }
            if (!(bool)InsideCap.GetValue(module))
            {
                refused.Add("it is out of reach");
            }
            if (!(bool)OnTerrain.GetValue(module))
            {
                refused.Add("it is not on the ground");
            }
            if (refused.Count > 0)
            {
                call.Fail(placed.partInfo.title + " cannot be deployed there: " + string.Join(", ", refused.ToArray()));
                yield break;
            }

            HashSet<System.Guid> before = new HashSet<System.Guid>();
            foreach (Vessel known in FlightGlobals.Vessels)
            {
                before.Add(known.id);
            }
            // What ModuleInventoryPart.Update does on the jump key, in its order.
            int index = (int)PendingIndex.GetValue(module);
            StoredPart stored = module.storedParts[index];
            Vector3 position = placed.transform.position;
            Quaternion rotation = Quaternion.Inverse(vessel.mainBody.bodyTransform.rotation) * placed.transform.rotation;
            DeletePartObject.Invoke(module, null);
            DeployGroundPart.Invoke(module, new object[] { stored, position, rotation });
            GameEvents.onDeployGroundPart.Fire(stored.partName);
            module.ClearPartAtSlot(index);
            UI_Grid grid = (UI_Grid)Grid.GetValue(module);
            if (grid != null && grid.pawInventory != null && grid.pawInventory.gameObject.activeInHierarchy)
            {
                grid.pawInventory.DestroyItem(index);
            }
            PendingIndex.SetValue(module, -1);
            CoolDown.SetValue(module, true);
            CoolDownTimer.SetValue(module, Planetarium.GetUniversalTime());
            FullyCreated.SetValue(module, false);

            Vessel deployed = null;
            float timeout = (float)call.Number("timeout", 20);
            yield return Waits.Until(call, () =>
            {
                deployed = FlightGlobals.Vessels.Find(v => !before.Contains(v.id) && v.loaded);
                ModuleGroundPart ground = deployed != null && deployed.rootPart != null
                    ? deployed.rootPart.FindModuleImplementing<ModuleGroundPart>() : null;
                return ground != null && (bool)DeployedOnGround.GetValue(ground);
            }, timeout, stored.partName + " was not riveted to the ground " + timeout + " s after it was deployed");
            if (!call.IsError)
            {
                call.Text(new Dictionary<string, object>
                {
                    { "id", deployed.id.ToString() },
                    { "name", deployed.vesselName },
                    { "deployedOnGround", true }
                });
            }
        }

        private static IEnumerator ReadInventories(ToolCall call)
        {
            List<UIPartActionInventory> shown = new List<UIPartActionInventory>();
            foreach (UIPartActionInventory inventory in Object.FindObjectsOfType<UIPartActionInventory>())
            {
                if (inventory != null && inventory.inventoryPartModule != null && inventory.gameObject.activeInHierarchy)
                {
                    shown.Add(inventory);
                }
            }
            // The windows first, then the panels; each group from the top of the screen.
            List<KeyValuePair<double, object>> sorted = new List<KeyValuePair<double, object>>();
            foreach (UIPartActionInventory inventory in shown)
            {
                double top = (double)StationTools.ScreenRect((RectTransform)inventory.transform)["top"];
                double group = inventory.inCargoPane ? 1e6 : 0;
                sorted.Add(new KeyValuePair<double, object>(group + top, Describe(inventory)));
            }
            sorted.Sort((a, b) => a.Key.CompareTo(b.Key));
            call.Text(new Dictionary<string, object>
            {
                { "inventories", sorted.ConvertAll(pair => pair.Value) },
                { "held", Held() }
            });
            yield break;
        }

        /// <summary>Describes one inventory shown: where, its owner, its volume and mass, and its slots.</summary>
        private static Dictionary<string, object> Describe(UIPartActionInventory inventory)
        {
            ModuleInventoryPart module = inventory.inventoryPartModule;
            Dictionary<string, object> described = Owner(inventory);
            described["slotCount"] = module.InventorySlots;
            described["volume"] = Limit(VolumeOccupied, module, module.volumeCapacity, module.packedVolumeLimit,
                module.volumeCapacityReached);
            described["mass"] = Limit(MassOccupied, module, module.massCapacity, module.massLimit,
                module.massCapacityReached);
            // The panels keep their inventories while they slide out of the screen.
            if (inventory.inCargoPane)
            {
                described["panelOpen"] = HighLogic.LoadedSceneIsEditor
                    ? InventoryPanelController.Instance != null && InventoryPanelController.Instance.IsOpen
                    : EVAConstructionModeController.Instance != null && EVAConstructionModeController.Instance.IsOpen;
            }
            // The grid of slots is hidden while the astronaut complex shows over the editor.
            described["gridShown"] = inventory.gridLayout == null || inventory.gridLayout.gameObject.activeInHierarchy;
            // A collapsed group of a part action window keeps its content active, but transparent and deaf to clicks.
            if (BlockedByCanvasGroup(inventory.transform))
            {
                described["collapsed"] = true;
                // The header of the group, which a click expands: the button of its UIPartActionGroup.
                UIPartActionGroup group = inventory.GetComponentInParent<UIPartActionGroup>();
                Button header = group != null ? GroupButton.GetValue(group) as Button : null;
                if (header != null)
                {
                    Dictionary<string, object> place = StationTools.RowPlace((RectTransform)header.transform);
                    described["expand"] = new Dictionary<string, object>
                    {
                        { "x", place["x"] }, { "y", place["y"] }, { "inView", place["inView"] }
                    };
                }
            }
            List<object> slots = new List<object>();
            foreach (UIPartActionInventorySlot slot in inventory.slotButton)
            {
                if (slot == null)
                {
                    continue;
                }
                Dictionary<string, object> place = StationTools.RowPlace((RectTransform)slot.transform);
                Dictionary<string, object> item = new Dictionary<string, object> { { "slot", slot.slotIndex } };
                StoredPart stored;
                if (module.storedParts != null && module.storedParts.TryGetValue(slot.slotIndex, out stored) && stored != null)
                {
                    item["part"] = stored.partName;
                    if (!string.IsNullOrEmpty(stored.variantName))
                    {
                        item["variant"] = stored.variantName;
                    }
                    item["quantity"] = stored.quantity;
                    item["stackCapacity"] = stored.stackCapacity;
                }
                else
                {
                    item["empty"] = true;
                }
                item["x"] = place["x"];
                item["y"] = place["y"];
                item["inView"] = place["inView"];
                if (!slot.gameObject.activeInHierarchy)
                {
                    item["shown"] = false;
                }
                slots.Add(item);
            }
            described["slots"] = slots;
            return described;
        }

        /// <summary>
        /// Whether a canvas group around <paramref name="transform"/> makes it invisible or lets no click reach it.
        /// </summary>
        private static bool BlockedByCanvasGroup(Transform transform)
        {
            for (Transform current = transform; current != null; current = current.parent)
            {
                foreach (CanvasGroup group in current.GetComponents<CanvasGroup>())
                {
                    if (!group.enabled)
                    {
                        continue;
                    }
                    if (group.alpha <= 0f || !group.blocksRaycasts)
                    {
                        return true;
                    }
                    // Such a group overrides the groups above it.
                    if (group.ignoreParentGroups)
                    {
                        return false;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// Where an inventory is shown (partMenu, constructionPanel or editorPanel), and whose it is: its part (id,
        /// name, title, vessel; null for a kerbal's inventory kept aboard, which has no part) and, for a kerbal's
        /// inventory, the kerbal's name.
        /// </summary>
        private static Dictionary<string, object> Owner(UIPartActionInventory inventory)
        {
            ModuleInventoryPart module = inventory.inventoryPartModule;
            Dictionary<string, object> owner = new Dictionary<string, object> { { "where", Where(inventory) } };
            Part part = module.part;
            if (part != null && part.partInfo != null)
            {
                owner["part"] = new Dictionary<string, object>
                {
                    { "id", (double)part.persistentId },
                    { "name", part.partInfo.name },
                    { "title", part.partInfo.title },
                    { "vessel", part.vessel != null ? part.vessel.GetDisplayName() : null }
                };
            }
            else
            {
                owner["part"] = null;
            }
            if (module.kerbalMode)
            {
                owner["kerbal"] = module.kerbalReference.name;
            }
            return owner;
        }

        /// <summary>Where an inventory is shown: partMenu, constructionPanel or editorPanel.</summary>
        private static string Where(UIPartActionInventory inventory)
        {
            // Both panels set their inventories up for the cargo pane; only the scene tells them apart.
            if (!inventory.inCargoPane)
            {
                return "partMenu";
            }
            return HighLogic.LoadedSceneIsEditor ? "editorPanel" : "constructionPanel";
        }

        /// <summary>
        /// A limit of an inventory: what its parts occupy (read from the module's private field, null when the
        /// field is not found), what its footer shows, the limit (0 for none) and the flag that refuses a store.
        /// </summary>
        private static Dictionary<string, object> Limit(FieldInfo occupied, ModuleInventoryPart module, float shown,
            float limit, bool reached)
        {
            return new Dictionary<string, object>
            {
                { "occupied", occupied != null ? (object)(double)(float)occupied.GetValue(module) : null },
                { "shown", (double)shown },
                { "limit", (double)limit },
                { "reached", reached }
            };
        }

        /// <summary>
        /// The part held by the mouse and the state UIPartActionControllerInventory keeps for it; null when that
        /// controller does not exist.
        /// </summary>
        private static Dictionary<string, object> Held()
        {
            UIPartActionControllerInventory controller = UIPartActionControllerInventory.Instance;
            if (controller == null)
            {
                return null;
            }
            Part part = controller.CurrentCargoPart;
            Dictionary<string, object> held = new Dictionary<string, object>
            {
                { "part", part != null && part.partInfo != null ? part.partInfo.name : null },
                { "stackSize", UIPartActionControllerInventory.stackSize },
                { "heldPartIsStack", UIPartActionControllerInventory.heldPartIsStack },
                { "amountToStore", UIPartActionControllerInventory.amountToStore },
                { "from", controller.CurrentInventory != null ? ModuleRef(controller.CurrentInventory) : null },
                { "slotClicked", SlotRef(controller.CurrentInventorySlotClicked) },
                { "slotEmptied", SlotRef(controller.CurrentInventorySlotEmptied) }
            };
            EditorInventoryOnlyIcon icon = controller.CurrentInventoryOnlyIcon;
            if (icon != null)
            {
                bool amountShown = icon.StackAmountText != null && icon.StackAmountText.gameObject.activeSelf;
                held["icon"] = new Dictionary<string, object>
                {
                    { "shown", icon.gameObject.activeInHierarchy },
                    { "amount", amountShown ? icon.StackAmountText.text : null }
                };
            }
            return held;
        }

        /// <summary>
        /// A slot of an inventory shown, by where, part or kerbal and index, with the quantity it holds now; null for
        /// none, and destroyed: true alone for a slot whose window is gone, which the game reads as none.
        /// </summary>
        private static Dictionary<string, object> SlotRef(UIPartActionInventorySlot slot)
        {
            if (ReferenceEquals(slot, null))
            {
                return null;
            }
            if (slot == null || slot.inventoryPartActionUI == null || slot.inventoryPartActionUI.inventoryPartModule == null)
            {
                return new Dictionary<string, object> { { "destroyed", true } };
            }
            ModuleInventoryPart module = slot.inventoryPartActionUI.inventoryPartModule;
            Dictionary<string, object> slotRef = ModuleRef(module);
            slotRef["where"] = Where(slot.inventoryPartActionUI);
            slotRef["slot"] = slot.slotIndex;
            slotRef["quantity"] = module.GetStackAmountAtSlot(slot.slotIndex);
            return slotRef;
        }

        /// <summary>An inventory by its part's id, or by its kerbal's name for a kerbal's inventory, or both.</summary>
        private static Dictionary<string, object> ModuleRef(ModuleInventoryPart module)
        {
            Dictionary<string, object> moduleRef = new Dictionary<string, object>();
            if (module.part != null)
            {
                moduleRef["part"] = (double)module.part.persistentId;
            }
            if (module.kerbalMode)
            {
                moduleRef["kerbal"] = module.kerbalReference.name;
            }
            return moduleRef;
        }
    }
}
