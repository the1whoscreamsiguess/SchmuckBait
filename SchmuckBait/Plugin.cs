using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using MonoMod.RuntimeDetour;
using System.Collections.Generic;
using UnityEngine;
using Newtonsoft.Json.Linq;

using BepInEx;
using BepInEx.Logging;
using BepInEx.Configuration;
using HarmonyLib;

using CUCoreLib.ContentReload;
using CUCoreLib.Data;
using CUCoreLib.Helpers;
using CUCoreLib.Registries;
using CUCoreLib.Saving;


namespace SchmuckBait
{
    [BepInPlugin(ModGUID, ModName, ModVersion)]
    [BepInDependency("net.cucorelib", BepInDependency.DependencyFlags.HardDependency)] 
    public class Plugin : BaseUnityPlugin
    {
        public const string ModGUID = "T1WS.SchmuckBait";
        public const string ModName = "Schmuck Bait";
        public const string ModVersion = "1.0.0";

        //run settings
        public static float replaceChance = 0.1f;
        public static bool traderRipoffs = true;
        //bepinex container replacement config
        public static ConfigEntry<string> replacedContainers;
        //used during gameplay to make sure certain items are/aren't replaced
        public static Dictionary<Item, string> forceReplacement;
        public static Dictionary<TraderItem, string> traderItemLiquidReplacements;

        public static new ManualLogSource Logger;
        private readonly Harmony _harmony = new(ModGUID);
        public static Plugin Instance { get; private set; } = null!;

        public void Awake()
        {
            Logger = base.Logger;
            Instance = this;

            _harmony.PatchAll();

            Logger.LogInfo($"Plugin {ModName} is loaded!");
            DoStuff();
        }

        public void InitializeDictionaries()
        {
            forceReplacement = new Dictionary<Item, string>();
            traderItemLiquidReplacements = new Dictionary<TraderItem, string>();
        }

        private void DoStuff()
        {

            //config
            replacedContainers = Config.Bind("General",
            "Replacements",
            "lemonade|urine waterbottle|radwater waterjug|radwater",
            "Containers that can have their contents replaced with a different liquid. Each entry is separated by a space and can be any number of strings separated by a |. The first string is the name of the container and all others are liquids it can be replaced with. If you enter the same container more than once, only the first entry will be used.");

            //percent chance run setting
            WorldSettingsRegistry.Register(WorldSettingDefinition.Float(
             "T1WS.SchmuckBait.Chance", "Liquid replacement chance", "Chance of certain liquid containers having their contents replaced on spawn. To modify the containers that can be affected, edit BepInEx\\config\\T1WS.SchmuckBait.cfg in the game folder",
             WorldSettingCategory.Other, 0.1f, 0f, 1f,
             value => replaceChance = value,
             value => Mathf.FloorToInt(value * 100).ToString() + "%")
             .WithPresetDefault(WorldSettingPreset.Desolate, 0.25f));

            //price change run setting
            WorldSettingsRegistry.Register(WorldSettingDefinition.Bool(
             "T1WS.SchmuckBait.TraderRipoffs", "Liquid replacement ripoffs", "If on, traders will offer liquid containers for their original price even if the contents have been replaced",
             WorldSettingCategory.Trader, false,
             value => traderRipoffs = value)
             .WithPresetDefault(WorldSettingPreset.Desolate, true));

            InitializeDictionaries();
            //initialize/clear the replacement lists on load
            CUCoreUtils.CallWhen(CUCoreUtils.IsWorldGenerationReady, InitializeDictionaries);
        }
    }
}
