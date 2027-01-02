using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using System.Threading.Tasks;
using I2.Loc;
using JetBrains.Annotations;
using KerbalLifeSupportSystem.UI;
using KSP.Game;
using Redux.ExtraModTypes;
using SpaceWarp2.API.Configuration;
using SpaceWarp2.API.Configuration.Attributes;
using SpaceWarp2.UI.API.Appbar;
using UitkForKsp2.API;
using UnityEngine;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UIElements;

// ReSharper disable once CheckNamespace
namespace KerbalLifeSupportSystem
{
    /* Extend KerbalMod instead if you need the MonoBehaviour update loop/references to game stuff like SW 1.x mods */
    public class KerbalLifeSupportSystemPlugin : KerbalMod
    {
        [PublicAPI] public const string ModGuid = "KerbalLifeSupportSystem";
        [PublicAPI] public const string ModName = "Kerbal Life-Support System";

        [PublicAPI] public static KerbalLifeSupportSystemPlugin Instance { get; set; }

        // Life-Support constants (TODO: refactor into something more modular, maybe C# PM stuff?)
        private const int SecondsPerDay = 21600;
        private const int SecondsPerHour = 3600;

        public string[] LsInputResources { get; } = { "Food", "Water", "Oxygen" };

        public Dictionary<string, double> LsConsumptionRates { get; set; } = new()
        {
            { "Food", 0.001 / SecondsPerDay },
            { "Water", 0.003 / SecondsPerDay },
            { "Oxygen", 0.001 / SecondsPerDay }
        };

        public Dictionary<string, double> LsGracePeriods { get; set; } = new()
        {
            { "Food", 30 * SecondsPerDay },
            { "Water", 3 * SecondsPerDay },
            { "Oxygen", 2 * SecondsPerHour }
        };

        public Dictionary<string, string> LsOutputInputNames { get; set; } = new()
        {
            { "Waste", "Food" },
            { "WasteWater", "Water" },
            { "CarbonDioxide", "Oxygen" }
        };

        public Dictionary<string, string[]> LsRecyclerNames { get; set; } =
            new()
            {
                { "Food", new[] { "KLSS_Greenhouse", "KLSS_GreenhouseFertilized" } },
                { "Water", new[] { "KLSS_WaterRecycler", "KLSS_Combined" } },
                { "Oxygen", new[] { "KLSS_CO2Scrubber", "KLSS_Combined" } }
            };

        // Mod settings
        [ConfigSection("Life-Support")]
        [ConfigValue("Kerbals Die",
            "Kerbals die when running out of life-support supplies. They go on strike and stop working otherwise.")]
        public readonly bool KerbalsDie = false;

        [ConfigValue("Consumption Multiplier", "Consumption rate multiplier for Food, Water, and Oxygen.")]
        public readonly ConfigValue<float> Multiplier = new ConfigDescription<float>(1f, new RangeConstraint<float>(0f, 5f));
        
        // UI assets
        private const string LsMonitorUxmlAddress = "Assets/KerbalLifeSupportSystem/UI/LifeSupportMonitor.uxml";
        private const string IconAddress = "Assets/KerbalLifeSupportSystem/UI/icon.png";
        private static readonly Dictionary<string, string[]> LsResourceIconAddressCandidates = new()
        {
            {
                "Food",
                new[]
                {
                    "CR_ICO_Food.png",
                    "Assets/CommunityResources/Resource Icons/CR_ICO_Food.png",
                    "klss_resource_food_icon.png"
                }
            },
            {
                "Water",
                new[]
                {
                    "CR_ICO_Water.png",
                    "Assets/CommunityResources/Resource Icons/CR_ICO_Water.png",
                    "klss_resource_water_icon.png"
                }
            },
            {
                "Oxygen",
                new[]
                {
                    "CR_ICO_Oxygen.png",
                    "Assets/CommunityResources/Resource Icons/CR_ICO_Oxygen.png",
                    "klss_resource_oxygen_icon.png"
                }
            }
        };
        
        private Texture2D _appbarIcon;
        private LifeSupportMonitorUIController _lsMonitorUIController;
        private readonly List<AsyncOperationHandle<Sprite>> _resourceIconHandles = new();
        private readonly HashSet<string> _preloadedResourceIconKeys = new();
        private readonly Dictionary<string, string> _resolvedResourceIconAddresses = new();

        // AppBar button IDs
        public const string ToolbarFlightButtonID = "BTN-KLSSMonitor";
        public const string ToolbarOabButtonID = "BTN-KLSSPlanner";

        public override void OnPreInitialized()
        {
            SWConfiguration.Bind(this);
            CreateHarmonyAndPatchAll();
        }

        public override async void OnInitialized()
        {
            Instance = this;

            var lsMonitorUxmlHandle = Assets.LoadAssetAsync<VisualTreeAsset>(LsMonitorUxmlAddress);
            var appbarIconHandle = Assets.LoadAssetAsync<Texture2D>(IconAddress);
            var resourceIconHandles = LsResourceIconAddressCandidates.Values
                .SelectMany(candidates => candidates)
                .Distinct(StringComparer.Ordinal)
                .Select(address => (Address: address, Handle: Assets.LoadAssetAsync<Sprite>(address)))
                .ToArray();

            try
            {
                var pendingTasks = new List<Task> { lsMonitorUxmlHandle.Task, appbarIconHandle.Task };
                pendingTasks.AddRange(resourceIconHandles.Select(entry => entry.Handle.Task));
                await Task.WhenAll(pendingTasks);
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"{ModName}: An exception occurred while loading UI assets/resource icons."
                );
                Debug.LogException(e);
                return;
            }

            if (lsMonitorUxmlHandle.Status != AsyncOperationStatus.Succeeded)
            {
                Debug.LogError(
                    $"{ModName}: Failed to load the window UXML asset. Status: {lsMonitorUxmlHandle.Status}. Exception: {lsMonitorUxmlHandle.OperationException}"
                );
                return;
            }
            var lsMonitorUxml = lsMonitorUxmlHandle.Result;
            var windowOptions = new WindowOptions
            {
                // The ID of the window. It should be unique to your mod.
                WindowId = "KerbalLifeSupportSystem_LSMonitor",
                // The transform of parent game object of the window.
                // If null, it will be created under the main canvas.
                Parent = null,
                // Whether the window can be hidden with F2.
                IsHidingEnabled = true,
                // Whether the UI will use the "Scale" option in the settings.
                UseStockScale = true,
                // Whether to disable game input when typing into text fields.
                DisableGameInputForTextFields = true,
                MoveOptions = new MoveOptions
                {
                    // Whether the window can be moved by dragging.
                    IsMovingEnabled = true,
                    // Whether the window can only be moved within the screen bounds.
                    CheckScreenBounds = true
                }
            };
            var lsMonitor = Window.Create(windowOptions, lsMonitorUxml);
            _lsMonitorUIController = lsMonitor.gameObject.AddComponent<LifeSupportMonitorUIController>();

            if (appbarIconHandle.Status != AsyncOperationStatus.Succeeded)
            {
                Debug.LogError(
                    $"{ModName}: Failed to load the AppBar icon. Status: {appbarIconHandle.Status}. Exception: {appbarIconHandle.OperationException}"
                );
                return;
            }
            _appbarIcon = appbarIconHandle.Result;

            _resourceIconHandles.Clear();
            _preloadedResourceIconKeys.Clear();
            foreach (var handle in resourceIconHandles)
            {
                if (handle.Handle.Status != AsyncOperationStatus.Succeeded)
                {
                    Debug.LogError(
                        $"{ModName}: Failed to preload resource icon '{handle.Address}'. Status: {handle.Handle.Status}. Exception: {handle.Handle.OperationException}"
                    );
                    continue;
                }

                _resourceIconHandles.Add(handle.Handle);
                _preloadedResourceIconKeys.Add(handle.Address);
            }

            _resolvedResourceIconAddresses.Clear();
            foreach (var (resourceName, candidates) in LsResourceIconAddressCandidates)
            {
                var resolved = candidates.FirstOrDefault(_preloadedResourceIconKeys.Contains) ?? candidates[^1];
                _resolvedResourceIconAddresses[resourceName] = resolved;
            }
        }

        public override void OnCampaignLoaded()
        {
            base.OnCampaignLoaded();

            EnsureResourceDefinitions();
            
            Appbar.RegisterOABAppButton(
                new LocalizedString("KLSS/UI/AppBar/Title"),
                ToolbarOabButtonID,
                _appbarIcon,
                isOpen => _lsMonitorUIController.IsWindowOpen = isOpen
            );
            Appbar.RegisterAppButton(
                new LocalizedString("KLSS/UI/AppBar/Title"),
                ToolbarFlightButtonID,
                _appbarIcon,
                isOpen => _lsMonitorUIController.IsWindowOpen = isOpen
            );
        }

        public override void OnCampaignUnloading()
        {
            base.OnCampaignUnloading();
            
            Appbar.Unregister(ToolbarOabButtonID);
            Appbar.Unregister(ToolbarFlightButtonID);
        }

        private void EnsureResourceDefinitions()
        {
            var resourceDb = GameManager.Instance?.Game?.ResourceDefinitionDatabase;
            if (resourceDb == null)
            {
                Debug.LogWarning($"{ModName}: resource database unavailable, cannot patch LS resource definitions.");
                return;
            }

            if (_resolvedResourceIconAddresses.Count == 0)
            {
                foreach (var (resourceName, candidates) in LsResourceIconAddressCandidates)
                {
                    _resolvedResourceIconAddresses[resourceName] = candidates[^1];
                }
            }

            var definitionDataType = Type.GetType("KSP.Sim.ResourceSystem.ResourceDefinitionData, Ksp2Redux");
            var iconField = definitionDataType?.GetField("resourceIconAssetAddress",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (iconField == null)
            {
                Debug.LogWarning($"{ModName}: resource icon field not found, cannot patch LS resource definitions.");
                return;
            }

            foreach (var (resourceName, iconAddress) in _resolvedResourceIconAddresses)
            {
                var resourceId = resourceDb.GetResourceIDFromName(resourceName);
                var definitionData = resourceDb.GetDefinitionData(resourceId);

                if (definitionData == null)
                {
                    Debug.LogWarning($"{ModName}: resource '{resourceName}' not found, cannot assign icon.");
                    continue;
                }

                iconField.SetValue(definitionData, iconAddress);

                if (!TryUpdateDefinitionWrapper(resourceDb, resourceName, iconAddress))
                    Debug.LogWarning($"{ModName}: failed to patch visibility/icon for resource '{resourceName}'.");
            }
        }

        private static bool TryUpdateDefinitionWrapper(object resourceDb, string resourceName, string iconAddress)
        {
            const BindingFlags allInstanceBindings = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            var dbType = resourceDb.GetType();
            var wrappersField = dbType.GetField("_resourceDefinitionWrappers", allInstanceBindings);
            if (wrappersField?.GetValue(resourceDb) is not IList wrappers) return false;

            var modified = false;
            for (var i = 0; i < wrappers.Count; i++)
            {
                var wrapper = wrappers[i];
                var wrapperType = wrapper.GetType();

                var definitionNameField = wrapperType.GetField("definitionName", allInstanceBindings);
                var definitionName = definitionNameField?.GetValue(wrapper) as string;
                if (!string.Equals(definitionName, resourceName, StringComparison.OrdinalIgnoreCase)) continue;

                var originalDefinitionField = wrapperType.GetField("originalResourceDefinition", allInstanceBindings);
                var nullableDefinition = originalDefinitionField?.GetValue(wrapper);
                if (nullableDefinition == null) continue;

                var nullableDefinitionType = nullableDefinition.GetType();
                var hasValue = nullableDefinitionType.GetProperty("HasValue", allInstanceBindings)?.GetValue(nullableDefinition) as bool?;
                if (hasValue != true) continue;

                var definitionValue = nullableDefinitionType.GetProperty("Value", allInstanceBindings)?.GetValue(nullableDefinition);
                if (definitionValue == null) continue;

                var definitionType = definitionValue.GetType();
                var iconField = definitionType.GetField("resourceIconAssetAddress", allInstanceBindings);
                var isVisibleField = definitionType.GetField("isVisible", allInstanceBindings);
                var isTweakableField = definitionType.GetField("isTweakable", allInstanceBindings);
                if (iconField == null || isVisibleField == null || isTweakableField == null) continue;

                iconField.SetValue(definitionValue, iconAddress);
                isVisibleField.SetValue(definitionValue, true);
                isTweakableField.SetValue(definitionValue, true);
                var updatedNullable = Activator.CreateInstance(nullableDefinitionType, definitionValue);
                originalDefinitionField?.SetValue(wrapper, updatedNullable);

                if (wrapperType.IsValueType) wrappers[i] = wrapper;
                modified = true;
            }

            if (!modified) return false;

            dbType.GetMethod("UpdateCacheIfDirty", allInstanceBindings)?.Invoke(resourceDb, new object[] { true });
            dbType.GetMethod("FreezeAndCacheDefinitionValues", allInstanceBindings)?.Invoke(resourceDb, null);
            return true;
        }
    }
}