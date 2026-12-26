using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace GregModMoreModules
{
    // =========================================================================
    // Patch: MainGameManager.Awake (Postfix)
    // Earliest point where sfpPrefabs is populated — before OnLoad() restores
    // save data. Populates the registry and extends sfpPrefabs.
    // =========================================================================
    [HarmonyPatch(typeof(MainGameManager), nameof(MainGameManager.Awake))]
    internal static class PatchMainGameManagerAwake
    {
        private static void Postfix(MainGameManager __instance)
        {
            MelonLogger.Msg("MainGameManager.Awake → setting up registry.");
            Core.SetupRegistry(__instance, resetTemplates: true);
        }
    }

    // =========================================================================
    // Patch: MainGameManager.Start (Postfix)
    // Safety net — re-runs SetupRegistry if Start() reset sfpPrefabs back to
    // its vanilla size (which would orphan our custom indices).
    // =========================================================================
    [HarmonyPatch(typeof(MainGameManager), nameof(MainGameManager.Start))]
    internal static class PatchMainGameManagerStart
    {
        private static void Postfix(MainGameManager __instance)
        {
            if (Core.s_disabledBySibling) return;
            Core.EnsureRegistry(__instance);
        }
    }

    // =========================================================================
    // Patch: MainGameManager.OnLoad (Postfix)
    // Save-loaded (tray/bulk) boxes may already be instantiated with vanilla
    // slot counts — LoadSFPsFromSave only covers boxes that load modules.
    // The scanner's time window also catches late instantiation.
    // =========================================================================
    [HarmonyPatch(typeof(MainGameManager), nameof(MainGameManager.OnLoad))]
    internal static class PatchMainGameManagerOnLoad
    {
        private static void Prefix(MainGameManager __instance)
        {
            Core.EnsureRegistry(__instance);
        }

        private static void Postfix()
        {
            if (Core.s_disabledBySibling) return;
            try { MelonCoroutines.Start(Core.ExpandAllSizedBoxes()); } catch { }
        }
    }

    // =========================================================================
    // Patch: MainGameManager.GetSfpPrefab / GetSfpBoxPrefab (Prefix)
    // Save/load instantiates boxes and modules via these getters (not via the
    // shop path). Without this, custom boxType/prefabID 1000+ resolve to null
    // and placed boxes/modules vanish on relog. Build on demand so load works
    // even if the prefab arrays were reset after Awake.
    // =========================================================================
    [HarmonyPatch(typeof(MainGameManager), nameof(MainGameManager.GetSfpPrefab))]
    internal static class PatchGetSfpPrefab
    {
        private static bool Prefix(MainGameManager __instance, int __0, ref GameObject __result)
        {
            int prefabID = __0;
            if (Core.s_disabledBySibling || !Core.IsModuleSaveId(prefabID)) return true;
            var mgm = __instance;
            if (mgm == null) return true;
            try
            {
                Core.EnsureRegistry(mgm);
                if (!ModuleRegistry.TryGet(prefabID, out var entry)) return true;
                var arr = mgm.sfpPrefabs;
                if (arr != null && prefabID >= 0 && prefabID < arr.Length && Core.IsUsableTemplate(arr[prefabID]))
                {
                    __result = arr[prefabID];
                    return false;
                }
                __result = Core.BuildModulePrefab(mgm, prefabID, entry,
                    Core.GetTemplateParent());
                if (__result != null) __result.name = $"SFPModule_template_{prefabID}";
                if (__result != null) return false;
            }
            catch (System.Exception ex)
            {
                MelonLogger.Warning($"GetSfpPrefab custom {prefabID} failed: {ex.Message}");
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(MainGameManager), nameof(MainGameManager.GetSfpBoxPrefab))]
    internal static class PatchGetSfpBoxPrefab
    {
        private static bool Prefix(MainGameManager __instance, int __0, ref GameObject __result)
        {
            int prefabID = __0;
            if (Core.s_disabledBySibling || !Core.IsModuleSaveId(prefabID)) return true;
            var mgm = __instance;
            if (mgm == null) return true;
            try
            {
                Core.EnsureRegistry(mgm);
                if (!ModuleRegistry.TryGet(prefabID, out var entry)) return true;
                var arr = mgm.sfpsBoxedPrefab;
                if (arr != null && prefabID >= 0 && prefabID < arr.Length && Core.IsUsableTemplate(arr[prefabID]))
                {
                    __result = arr[prefabID];
                    return false;
                }
                __result = Core.BuildBoxPrefab(mgm, prefabID, entry,
                    Core.GetTemplateParent());
                if (__result != null) __result.name = $"SFPBox_template_{prefabID}";
                if (__result != null) return false;
            }
            catch (System.Exception ex)
            {
                MelonLogger.Warning($"GetSfpBoxPrefab custom {prefabID} failed: {ex.Message}");
            }
            return true;
        }
    }

    // =========================================================================
    // Patch: ComputerShop.ButtonBuyShopItem (Prefix)
    // Adds custom shop items to the cart. The game's regular ButtonBuyShopItem
    // path silently rejects custom item IDs before it reaches GetPrefabForItem,
    // so these IDs use the lower-level spawn + ShopCartItem flow directly.
    // =========================================================================
    [HarmonyPatch(typeof(ComputerShop), nameof(ComputerShop.ButtonBuyShopItem))]
    internal static class PatchButtonBuyShopItem
    {
        private static bool Prefix(ComputerShop __instance, int itemID, int price,
                                   PlayerManager.ObjectInHand itemType, string displayName,
                                   bool isCustomColor)
        {
            if (Core.s_disabledBySibling) return true;
            if (Core.IsCustomItemID(itemID))
            {
                int before = __instance.cartUIItems != null ? __instance.cartUIItems.Count : -1;
                MelonLogger.Msg($"Buy clicked: itemID={itemID}, type={(int)itemType}, " +
                                $"price={price}, customColor={isCustomColor}, name='{displayName}'");

                bool added = AddCustomItemToCart(__instance, itemID, price, itemType, displayName);

                int after = __instance.cartUIItems != null ? __instance.cartUIItems.Count : -1;
                MelonLogger.Msg($"Custom cart add: success={added}, before={before}, after={after}, " +
                                $"currentPrice={__instance.currentPrice}");
                return false;
            }

            return true;
        }

        private static bool AddCustomItemToCart(ComputerShop shop, int itemID, int price,
                                                PlayerManager.ObjectInHand itemType,
                                                string displayName)
        {
            // No manual SpawnPhysicalItem here: such an add-spawn was not
            // uid-linked by game, so checkout would instantiate the delivery box
            // separately fresh and the add box stays behind as extra box
            // (triple spawn: add box + delivery box + actively parked template).
            // Delivery fetches its prefab via ComputerShop.GetPrefabForItem
            // (our prefix) and instantiates exactly ONE box from it.
            if (shop.shopCartItemPrefab == null || shop.parentForShopCartItems == null ||
                shop.cartUIItems == null)
            {
                MelonLogger.Error("Shop cart UI references missing.");
                return false;
            }

            // The game changed Initialize from a seven-argument, pre-spawned
            // cart to a six-argument delivery-on-checkout cart. Bind the real
            // runtime API rather than link against a stale interop signature.
            var initialize = AccessTools.Method(typeof(ShopCartItem), "Initialize", new[]
            {
                typeof(ComputerShop), typeof(string), typeof(int), typeof(int),
                typeof(PlayerManager.ObjectInHand), typeof(Il2CppSystem.Nullable<Color>)
            });
            if (initialize == null)
                return AddLegacyCartItem(shop, itemID, price, itemType, displayName);

            var existingCartItem = FindExistingCartItem(shop, itemID, itemType);
            if (existingCartItem != null)
            {
                shop.BuyAnotherItem(itemID, price, itemType, existingCartItem);
                shop.UpdateCartTotal();
                MelonLogger.Msg($"Custom cart quantity increased: itemID={itemID}, " +
                                $"quantity={existingCartItem.Quantity}");
                return true;
            }

            var cartObject = Object.Instantiate(shop.shopCartItemPrefab,
                                                shop.parentForShopCartItems, false);
            var cartItem = cartObject.GetComponent<ShopCartItem>();
            if (cartItem == null)
            {
                Object.Destroy(cartObject);
                MelonLogger.Error("ShopCartItem component missing on cart prefab clone.");
                return false;
            }

            var noCustomColor = new Il2CppSystem.Nullable<Color>();
            try
            {
                initialize.Invoke(cartItem, new object[] { shop, displayName, itemID, price, itemType, noCustomColor });
            }
            catch (System.Exception ex)
            {
                Object.Destroy(cartObject);
                MelonLogger.Error("Shop cart initialization failed: " + ex);
                return false;
            }
            shop.cartUIItems.Add(cartItem);
            shop.UpdateCartTotal();

            MelonLogger.Msg($"Custom cart item created: itemID={itemID}, quantity={cartItem.Quantity}");
            return true;
        }

        // Only reached on the historical seven-argument cart API.
        private static bool AddLegacyCartItem(ComputerShop shop, int itemID, int price,
                                              PlayerManager.ObjectInHand itemType, string displayName)
        {
            var init = AccessTools.Method(typeof(ShopCartItem), "Initialize", new[]
            {
                typeof(ComputerShop), typeof(string), typeof(int), typeof(int),
                typeof(PlayerManager.ObjectInHand), typeof(int), typeof(Il2CppSystem.Nullable<Color>)
            });
            var spawn = AccessTools.Method(typeof(ComputerShop), "SpawnPhysicalItem",
                new[] { typeof(GameObject), typeof(int), typeof(PlayerManager.ObjectInHand) });
            var remove = AccessTools.Method(typeof(ComputerShop), "RemoveSpawnedItem", new[] { typeof(int) });
            var add = AccessTools.Method(typeof(ShopCartItem), "AddSpawnedItem", new[] { typeof(int) });
            if (init == null || spawn == null || remove == null || add == null)
            {
                MelonLogger.Error("Unsupported shop cart API; custom purchase not added.");
                return false;
            }
            var prefab = shop.GetPrefabForItem(itemID, itemType);
            if (prefab == null) return false;
            var spawned = spawn.Invoke(shop, new object[] { prefab, price, itemType });
            // Historical wrapper exposes Il2CppSystem.Nullable<int>.
            if (!(spawned is Il2CppSystem.Nullable<int> uid) || !uid.HasValue) return false;
            var existing = FindExistingCartItem(shop, itemID, itemType);
            GameObject cartObject = null;
            try
            {
                if (existing != null)
                    add.Invoke(existing, new object[] { uid.Value });
                else
                {
                    cartObject = Object.Instantiate(shop.shopCartItemPrefab, shop.parentForShopCartItems, false);
                    var item = cartObject.GetComponent<ShopCartItem>();
                    if (item == null) throw new System.InvalidOperationException("Missing ShopCartItem");
                    init.Invoke(item, new object[] { shop, displayName, itemID, price, itemType, uid.Value,
                         new Il2CppSystem.Nullable<Color>() });
                    shop.cartUIItems.Add(item);
                }
            }
            catch (System.Exception ex)
            {
                if (cartObject != null) Object.Destroy(cartObject);
                try { remove.Invoke(shop, new object[] { uid.Value }); } catch { }
                MelonLogger.Error("Legacy custom cart initialization failed: " + ex);
                return false;
            }
            shop.UpdateCartTotal();
            return true;
        }

        private static ShopCartItem FindExistingCartItem(ComputerShop shop, int itemID,
                                                         PlayerManager.ObjectInHand itemType)
        {
            if (shop.cartUIItems == null) return null;

            foreach (var cartItem in shop.cartUIItems)
            {
                if (cartItem == null) continue;
                if (cartItem.ItemID == itemID && cartItem.ItemType == itemType)
                    return cartItem;
            }

            return null;
        }
    }

    // =========================================================================
    // Patch: ComputerShop.ButtonCheckOut (Prefix)
    // Delivery happens at checkout — a fresh tray/bulk box is spawned minutes
    // after the Buy-click (when the scanner may already have stopped). Restart
    // the box scanner so the delivered box gets expanded to its tray capacity.
    // =========================================================================
    [HarmonyPatch(typeof(ComputerShop), nameof(ComputerShop.ButtonCheckOut))]
    internal static class PatchButtonCheckOut
    {
        private static void Prefix(ComputerShop __instance)
        {
            if (Core.s_disabledBySibling) return;
            MelonCoroutines.Start(Core.ExpandAllSizedBoxes());
        }
    }

    // =========================================================================
    // Patch: ComputerShop.GetPrefabForItem (Prefix)
    // Routes our custom itemID to the correct prefab when the player buys from
    // the shop. Handles both SFPBox (type 9) and bare SFPModule (type 8).
    // =========================================================================
    [HarmonyPatch(typeof(ComputerShop), nameof(ComputerShop.GetPrefabForItem))]
    internal static class PatchGetPrefabForItem
    {
        private static bool Prefix(int itemID, PlayerManager.ObjectInHand itemType, ref GameObject __result)
        {
            if (Core.s_disabledBySibling) return true;
            var mgm = MainGameManager.instance;
            if (mgm == null) return true;

            // 32x bulk item: BULK_ID_BASE + i → return a box marked with "_bulk_"
            // in its name. The actual 32-slot expansion is done post-delivery by
            // ExpandAllSizedBoxes (game re-initializes slots after instantiation).
            // The returned template is parked under the inactive TemplateHolder so
            // it never appears as an extra spawned box and the scanner skips it.
            if (itemID >= Core.BULK_ID_BASE && itemID < Core.BULK_ID_BASE + ModuleList.All.Length)
            {
                int regularID = itemID - Core.BULK_ID_BASE + Core.MOD_ID_BASE;
                if (ModuleRegistry.TryGet(regularID, out var bulkEntry) && (int)itemType == 9)
                {
                    MelonLogger.Msg($"GetPrefabForItem custom bulk: itemID={itemID}, regularID={regularID}");
                    __result = Core.BuildBulkBoxPrefab(mgm, itemID, bulkEntry,
                                                       Core.TemplateHolder != null ? Core.TemplateHolder.transform : null);
                    MelonCoroutines.Start(Core.ExpandAllSizedBoxes());
                    return false;
                }
                return true;
            }

            // Tray packs: TRAY_ID_BASE + moduleIndex * TraySizeCount + sizeIndex.
            if (itemID >= Core.TRAY_ID_BASE &&
                itemID < Core.TRAY_ID_BASE + ModuleList.All.Length * Core.TraySizeCount)
            {
                int regularID = Core.RegularIdForTray(itemID);
                if (ModuleRegistry.TryGet(regularID, out var trayEntry) && (int)itemType == 9)
                {
                    MelonLogger.Msg($"GetPrefabForItem custom tray: itemID={itemID}, " +
                                    $"{Core.TraySizeFromItemID(itemID)}x");
                    __result = Core.BuildTrayBoxPrefab(mgm, itemID, trayEntry,
                                                       Core.TemplateHolder != null ? Core.TemplateHolder.transform : null);
                    MelonCoroutines.Start(Core.ExpandAllSizedBoxes());
                    return false;
                }
                return true;
            }

            if (!ModuleRegistry.TryGet(itemID, out var entry)) return true;

            // ObjectInHand.SFPBox == 9, ObjectInHand.SFPModule == 8
            if ((int)itemType == 9)
            {
                MelonLogger.Msg($"GetPrefabForItem custom box: itemID={itemID}");
                __result = Core.BuildBoxPrefab(mgm, itemID, entry, Core.GetTemplateParent());
                return false;
            }
            if ((int)itemType == 8)
            {
                MelonLogger.Msg($"GetPrefabForItem custom module: itemID={itemID}");
                __result = Core.BuildModulePrefab(mgm, itemID, entry, Core.GetTemplateParent());
                return false;
            }

            return true;
        }
    }

    // =========================================================================
    // Patch: SFPBox.LoadSFPsFromSave (Prefix)
    // The load code accesses sfpPrefabs[prefabID] directly — it does NOT call
    // GetSfpPrefab(). Il2Cpp's GC can null our cached template between Awake
    // and the actual load. This prefix rebuilds fresh templates at all custom
    // indices immediately before the load code reads the array.
    // =========================================================================
    [HarmonyPatch(typeof(SFPBox), nameof(SFPBox.LoadSFPsFromSave))]
    internal static class PatchLoadSFPsFromSave
    {
        private static void Prefix()
        {
            if (Core.s_disabledBySibling) return;
            var mgm = MainGameManager.instance;
            if (mgm == null) return;

            // Load happens after Awake, but the game may have reset the arrays
            // in between — re-establish both module and box templates first.
            Core.EnsureRegistry(mgm);


        }

        // Loaded tray/bulk boxes arrive with vanilla slot counts — re-run the
        // post-delivery expansion scan so they regain their tray capacity.
        // No-op when the scanner is already running.
        private static void Postfix()
        {
            if (Core.s_disabledBySibling) return;
            try { MelonCoroutines.Start(Core.ExpandAllSizedBoxes()); } catch { }
        }
    }

    // =========================================================================
    // Patch: CableLink.InsertSFP (Prefix)
    // Child modules taken from a custom box retain the vanilla base prefabID
    // (e.g. 3 for QSFP+ clones) because setting prefabID on active child
    // GameObjects causes the world tracker to spawn infinite loose modules.
    // Instead we fix it here — at the exact moment the module is inserted
    // into a port — so the save stores the correct custom prefabID and load
    // can restore the right module.
    //
    // Match by speed AND vanilla base prefabID, plus a tag for ambiguous
    // speeds: RJ45 and SFP+ share internal speed 2 (vanilla twins), so a
    // speed-only match would rewrite plain vanilla modules to custom IDs
    // (coupling their saves to this mod). Ambiguous speeds only rewrite
    // modules provably taken from a custom box (tagged in
    // PatchTakeSFPFromBox); unique speeds (100G+) keep the legacy match.
    // =========================================================================
    internal static class CustomModuleTags
    {
        internal static readonly Dictionary<int, (SFPModule Module, int SaveId)> TakenModuleIds = new();

        internal static void MarkExtracted(SFPModule module, int saveId)
        {
            if (module == null || !ModuleRegistry.TryGet(saveId, out var entry)) return;
            var usable = module.GetComponent<UsableObject>();
            if (usable == null || !Mathf.Approximately(module.speed, entry.SpeedInternal)) return;
            if (usable.prefabID != entry.BasePrefabID && usable.prefabID != saveId) return;
            usable.prefabID = saveId;
            TakenModuleIds[module.GetInstanceID()] = (module, saveId);
        }

        // Without provenance, never convert a vanilla module that has the
        // same form factor and speed. Only one non-vanilla matching tier wins.
        internal static int Resolve(SFPModule module, int currentId, float speed)
        {
            if (ModuleRegistry.TryGet(currentId, out var existing) &&
                existing.ModuleSfpType == module.sfpType &&
                Mathf.Approximately(existing.SpeedInternal, speed))
                return currentId;
            if (TakenModuleIds.TryGetValue(module.GetInstanceID(), out var tagged) &&
                tagged.Module != null && tagged.Module == module &&
                ModuleRegistry.TryGet(tagged.SaveId, out var exact) &&
                exact.ModuleSfpType == module.sfpType &&
                Mathf.Approximately(exact.SpeedInternal, speed))
                return tagged.SaveId;
            var manager = MainGameManager.instance;
            var arr = manager != null ? manager.sfpPrefabs : null;
            // Do not guess if the corresponding vanilla template is absent.
            if (arr == null || currentId < 0 || currentId >= Core.MOD_ID_BASE ||
                currentId >= arr.Length || arr[currentId] == null) return -1;
            var vanilla = arr[currentId].GetComponent<SFPModule>();
            if (vanilla == null) return -1;
            return ModuleIdentity.FindUniqueVariant(currentId, module.sfpType, speed, vanilla.speed,
                ModuleRegistry.Entries, Mathf.Approximately);
        }
    }

    [HarmonyPatch(typeof(SFPBox), nameof(SFPBox.TakeSFPFromBox))]
    internal static class PatchTakeSFPFromBox
    {
        private static void Postfix(SFPBox __instance, SFPModule __result)
        {
            if (Core.s_disabledBySibling || __instance == null || __result == null) return;
            try
            {
                if (!__result.isInTheBox)
                    CustomModuleTags.MarkExtracted(__result, __instance.sfpBoxType);
            }
            catch (System.Exception ex) { MelonLogger.Warning("TakeSFPFromBox: " + ex.Message); }
        }
    }

    // Player pickup uses RemoveSFPFromBox. Compare the hand before/after so
    // an unrelated vanilla module of the same speed is never converted.
    [HarmonyPatch(typeof(SFPBox), nameof(SFPBox.RemoveSFPFromBox))]
    internal static class PatchRemoveSFPFromBox
    {
        private static void Prefix(SFPBox __instance, out HashSet<int> __state)
        {
            __state = null;
            if (Core.s_disabledBySibling || __instance == null ||
                !ModuleRegistry.TryGet(__instance.sfpBoxType, out _)) return;
            var before = new HashSet<int>();
            try
            {
                var hand = PlayerManager.instance?.objectInHandGO;
                if (hand != null)
                    foreach (var go in hand)
                        if (go != null) before.Add(go.GetInstanceID());
                // Record box contents separately so an already-held custom module
                // still has provable box provenance when the native method begins.
                foreach (var m in __instance.GetComponentsInChildren<SFPModule>(true))
                    if (m != null) before.Remove(m.gameObject.GetInstanceID());
                __state = before;
            }
            catch (System.Exception ex) { MelonLogger.Warning("RemoveSFP snapshot: " + ex.Message); }
        }

        private static void Postfix(SFPBox __instance, HashSet<int> __state)
        {
            if (__state == null || Core.s_disabledBySibling) return;
            try
            {
                var hand = PlayerManager.instance?.objectInHandGO;
                if (hand == null) return;
                foreach (var go in hand)
                {
                    if (go == null) continue;
                    var m = go.GetComponent<SFPModule>();
                    if (m == null || m.isInTheBox) continue;
                    if (__state.Contains(go.GetInstanceID()))
                    {
                        var u = m.GetComponent<UsableObject>();
                        if (u == null || CustomModuleTags.Resolve(m, u.prefabID, m.speed) != __instance.sfpBoxType)
                            continue;
                    }
                    CustomModuleTags.MarkExtracted(m, __instance.sfpBoxType);
                }
            }
            catch (System.Exception ex) { MelonLogger.Warning("RemoveSFP relabel: " + ex.Message); }
        }
    }

    [HarmonyPatch(typeof(CableLink), nameof(CableLink.InsertSFP))]
    internal static class PatchRememberInsertedModule
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(float speed, SFPModule module)
        {
            if (Core.s_disabledBySibling || module == null) return;
            try
            {
                var usable = module.GetComponent<UsableObject>();
                if (usable == null) return;
                int id = CustomModuleTags.Resolve(module, usable.prefabID, speed);
                if (id >= 0) CustomModuleTags.TakenModuleIds[module.GetInstanceID()] = (module, id);
            }
            catch (System.Exception ex) { MelonLogger.Warning("InsertSFP identity: " + ex.Message); }
        }
    }

    [HarmonyPatch(typeof(CableLink), nameof(CableLink.InsertSFP))]
    internal static class PatchCableLinkInsertSFP
    {
        // Run after other normal-priority prefixes but before the game saves
        // the inserted module. Provenance also survives a conflicting relabel.
        [HarmonyPriority(Priority.Last)]
        private static void Prefix(float speed, SFPModule module)
        {
            if (Core.s_disabledBySibling || module == null) return;
            try
            {
                var usable = module.GetComponent<UsableObject>();
                if (usable == null) return;
                int id = CustomModuleTags.Resolve(module, usable.prefabID, speed);
                if (id >= 0) usable.prefabID = id;
            }
            catch (System.Exception ex) { MelonLogger.Warning("InsertSFP relabel: " + ex.Message); }
        }
    }

    [HarmonyPatch(typeof(SaveSystem), nameof(SaveSystem.SaveGame))]
    internal static class PatchSaveRelabelModules
    {
        private static void Prefix()
        {
            if (Core.s_disabledBySibling) return;
            try
            {
                foreach (var module in Resources.FindObjectsOfTypeAll<SFPModule>())
                {
                    try
                    {
                        if (module == null || module.isInTheBox || !module.gameObject.scene.IsValid()) continue;
                        if (Core.IsTemplate(module.transform)) continue;
                        var usable = module.GetComponent<UsableObject>();
                        if (usable == null) continue;
                        int id = CustomModuleTags.Resolve(module, usable.prefabID, module.speed);
                        if (id >= 0 && id != usable.prefabID) usable.prefabID = id;
                    }
                    catch (System.Exception ex) { MelonLogger.Warning("Save module: " + ex.Message); }
                }
            }
            catch (System.Exception ex) { MelonLogger.Warning("Save module scan: " + ex.Message); }
        }
    }

    internal static class BoxReturnReset
    {
        internal static void ResetChildren(SFPBox box)
        {
            if (Core.s_disabledBySibling || box == null) return;
            try
            {
                foreach (var module in box.GetComponentsInChildren<SFPModule>(true))
                {
                    if (module == null) continue;
                    var usable = module.GetComponent<UsableObject>();
                    if (usable != null && ModuleRegistry.TryGet(usable.prefabID, out var entry))
                        usable.prefabID = entry.BasePrefabID;
                    CustomModuleTags.TakenModuleIds.Remove(module.GetInstanceID());
                }
            }
            catch (System.Exception ex) { MelonLogger.Warning("Return SFP: " + ex.Message); }
        }
    }

    [HarmonyPatch(typeof(SFPBox), nameof(SFPBox.ReturnSFPDirectly))]
    internal static class PatchReturnSFPDirectly
    {
        private static void Postfix(SFPBox __instance) => BoxReturnReset.ResetChildren(__instance);
    }

    [HarmonyPatch(typeof(SFPBox), nameof(SFPBox.InsertSFPBackIntoBox))]
    internal static class PatchInsertSFPBackIntoBox
    {
        private static void Postfix(SFPBox __instance) => BoxReturnReset.ResetChildren(__instance);
    }

    // =========================================================================
    // Patch: SFPBox.CanAcceptSFP (Prefix)
    // Our custom box uses sfpBoxType == prefabID, but our modules
    // carry sfpType == vanilla QSFP+ type for port compatibility. Without this
    // patch the box would reject our module because the types don't match.
    // =========================================================================
    [HarmonyPatch(typeof(SFPBox), nameof(SFPBox.CanAcceptSFP))]
    internal static class PatchCanAcceptSFP
    {
        private static bool Prefix(SFPBox __instance, int sfpType, ref bool __result)
        {
            if (Core.s_disabledBySibling) return true;
            int boxType = __instance.sfpBoxType;
            if (!ModuleRegistry.TryGet(boxType, out var entry)) return true;

            __result = (sfpType == entry.ModuleSfpType);
            return false;
        }
    }
}
