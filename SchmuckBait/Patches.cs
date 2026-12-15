using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using CUCoreLib.Data;
using CUCoreLib.Helpers;
using CUCoreLib.Registries;
using CUCoreLib.Saving;

namespace SchmuckBait
{
    public class Patches
    {
        [HarmonyPatch(typeof(ConsoleScript))]
        public static class ConsolePatch
        {
            [HarmonyPatch(nameof(ConsoleScript.Start))]
            [HarmonyPostfix]
            private static void StartPatch()
            {
                ConsoleScript.instance.LogToConsole($"Loaded {Plugin.ModName} (v{Plugin.ModVersion})");
            }
        }

        //get replaced liquid for an item id as defined in settings
        public static string GenerateReplacedLiquid(string id)
        {
            if (UnityEngine.Random.value < Plugin.replaceChance)
            {
                string[] raw = Plugin.replacedContainers.Value.Split(' ');
                List<string> liquids = new List<string>();
                for (int i = 0; i < raw.Length; i++)
                {
                    string[] text = raw[i].Split('|');

                    if (text[0] == id)
                    {
                        for (int j = 1; j < text.Length; j++)
                        {
                            liquids.Add(text[j]);
                        }
                        break;
                    }
                }
                if (liquids.Count > 0)
                {
                    return liquids[UnityEngine.Random.Range(0, liquids.Count)];
                }
            }
            return null;
        }

        //replace contents of a container in world
        public static System.Collections.IEnumerator InWorldLiquidReplacementCheck(Item __instance)
        {
            //wait until end of frame so that things like world loading can prevent replacement of saved items
            yield return new WaitForEndOfFrame();

            WaterContainerItem container = __instance.GetComponent<WaterContainerItem>();
            if (container != null)
            {
                if (Plugin.forceReplacement.ContainsKey(__instance))
                {
                    if (Plugin.forceReplacement[__instance] != "DONTREPLACE")
                    {
                        float amount = container.CurrentTotal;
                        container.DrainAll();
                        container.AddLiquid(Plugin.forceReplacement[__instance], amount);
                    }
                }
                else
                {
                    string liquid = Patches.GenerateReplacedLiquid(__instance.id);
                    if (liquid != null)
                    {
                        float amount = container.CurrentTotal;
                        container.DrainAll();
                        container.AddLiquid(liquid, amount);
                    }
                }
            }
        }

        //item start patch - remove contents and replace with the alternate liquid if the chance succeeds
        [HarmonyPatch(typeof(Item))]
        public static class Item_Start
        {
            [HarmonyPatch(nameof(Item.Start))]
            [HarmonyPostfix]
            private static void Postfix(Item __instance)
            {
                CUCoreUtils.StartCoroutine(InWorldLiquidReplacementCheck(__instance));
            }
        }

        //trade window liquid container preview fill color changes to reflect altered contents
        [HarmonyPatch(typeof(PlayerCamera))]
        public static class PlayerCamera_RefreshTraderInventories
        {
            [HarmonyPatch(nameof(PlayerCamera.RefreshTraderInventories))]
            [HarmonyPostfix]
            public static void Postfix(PlayerCamera __instance)
            {
                //identify items by index and update their contents
                int itemIndex = 0;
                if (__instance.traderInventory != null)
                {
                    for (int i = 0; i < __instance.traderInventory.childCount; i++)
                    {
                        GameObject gameObj = __instance.traderInventory.GetChild(i).gameObject;
                        //if the item is a liquid container with a replacement set, update its icon
                        if (gameObj.name == "TraderItemPanel(Clone)")
                        {
                            TraderItem item = __instance.currentTrader.items[itemIndex];
                            if (Plugin.traderItemLiquidReplacements.ContainsKey(item) && Plugin.traderItemLiquidReplacements[item] != "DONTREPLACE")
                            {
                                LiquidItemInfo liquidItemInfo = Item.GetItem(item.id) as LiquidItemInfo;
                                if (liquidItemInfo != null && liquidItemInfo.defaultContents != null && liquidItemInfo.defaultContents.Count > 0)
                                {
                                    gameObj.transform.GetChild(0).GetComponent<Image>().color = Liquids.Registry[Plugin.traderItemLiquidReplacements[item]].color;
                                }
                            }
                            itemIndex += 1;
                            //fix error when the trader inventory window is refreshing when you just purchased an item
                            if (itemIndex >= __instance.currentTrader.items.Count)
                            {
                                break;
                            }
                        }
                    }
                }
            }
        }

        //items placed in the player's inventory when starting a run or loading a save cannot be replaced
        [HarmonyPatch(typeof(WorldGeneration))]
        public static class WorldGeneration_Start
        {
            [HarmonyPatch(nameof(WorldGeneration.Start))]
            [HarmonyPostfix]
            private static void Postfix(WorldGeneration __instance)
            {
                List<Item> items = __instance.body.GetAllItemsThorough();
                for (int i = 0; i < items.Count; i++)
                {
                    if (!Plugin.forceReplacement.ContainsKey(items[i]))
                    {
                        Plugin.forceReplacement.Add(items[i], "DONTREPLACE");
                    }
                }
            }
        }

        //liquid replacements and price changes for trader items
        [HarmonyPatch(typeof(TraderScript))]
        public static class TraderScript_GenerateInventory
        {
            [HarmonyPatch(nameof(TraderScript.GenerateInventory))]
            [HarmonyPostfix]
            public static void Postfix(TraderScript __instance)
            {
                List<TraderItem> items = __instance.items;
                for (int i = 0; i < items.Count; i++)
                {
                    if (!Plugin.traderItemLiquidReplacements.ContainsKey(items[i]))
                    {
                        string liquid = GenerateReplacedLiquid(items[i].id);
                        Plugin.traderItemLiquidReplacements.Add(items[i], liquid != null ? liquid : "DONTREPLACE");
                        //if ripoffs are not enabled, change the price of the item to reflect altered contents
                        if (!Plugin.traderRipoffs && liquid != null)
                        {
                            //instantiate + refill the container for the value calculation and then destroy it the same frame
                            //this is some bs... i couldn't find a better way to do it though
                            GameObject item = UnityEngine.Object.Instantiate(Resources.Load(items[i].id) as GameObject);
                            WaterContainerItem container = item.GetComponent<WaterContainerItem>();
                            if (container != null)
                            {
                                float amount = container.CurrentTotal;
                                container.DrainAll();
                                container.AddLiquid(liquid, amount);
                                items[i].value = item.GetComponent<Item>().Stats.GetValue(item.GetComponent<Item>());
                            }
                            UnityEngine.Object.Destroy(item);
                        }
                    }
                }
            }
        }

        //baby's first transpiler :')
        //i do have experience with IL from rain world mods so it's just a matter of a different format

        //when spawning item from trader, set its liquid replacement
        [HarmonyPatch(typeof(TraderScript))]
        public static class TraderScript_TryPurchase
        {
            [HarmonyPatch(nameof(TraderScript.TryPurchase))]
            [HarmonyTranspiler]
            public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
                for (int i = 0; i < codes.Count; i++)
                {
                    if (codes[i].opcode == OpCodes.Ldloc_0 &&
                        codes[i + 1].opcode == OpCodes.Callvirt && codes[i + 1].Calls(AccessTools.Method(typeof(GameObject), nameof(GameObject.AddComponent)))
                        && codes[i + 2].opcode == OpCodes.Pop)
                    {
                        codes.InsertRange(i + 2, new List<CodeInstruction>()
                    {
                        new CodeInstruction(OpCodes.Ldarg, 0),
                        new CodeInstruction(OpCodes.Ldloca_S, 1),
                        new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Patches), nameof(ApplyPurchasedItemLiquidReplacement)))
                    }); ;

                        break;
                    }
                }

                return codes;
            }
        }

        //apply a trader item forced liquid replacement to an in-world item - this is called through the transpiler when purchasing an item
        public static void ApplyPurchasedItemLiquidReplacement(TraderItem traderItem, GameObject purchased)
        {
            Item item = purchased.GetComponent<Item>();
            if (!Plugin.forceReplacement.ContainsKey(item))
            {
                if (Plugin.traderItemLiquidReplacements.ContainsKey(traderItem))
                {
                    Plugin.forceReplacement.Add(item, Plugin.traderItemLiquidReplacements[traderItem]);
                }
                else
                {
                    Plugin.forceReplacement.Add(item, "DONTREPLACE");
                }
            }
        }
    }
}
