using System;
using System.Threading.Tasks;
using ThunderKit.Core.Manifests;
using ThunderKit.Core.Pipelines;
using UnityEditor;
using UnityEngine;

namespace Utilities.Editor
{
    public static class RunDeployPipeline
    {
        private const string PipelinePath = "Assets/KerbalLifeSupportSystem/Pipelines/Deploy to Zip File.asset";
        private const string ManifestPath = "Assets/KerbalLifeSupportSystem/Pipelines/Deploy to Zip File Manifest.asset";

        public static void Execute()
        {
            _ = ExecuteAsync();
        }

        private static async Task ExecuteAsync()
        {
            try
            {
                var pipeline = AssetDatabase.LoadAssetAtPath<Pipeline>(PipelinePath);
                var manifest = AssetDatabase.LoadAssetAtPath<Manifest>(ManifestPath);
                if (pipeline == null)
                {
                    throw new InvalidOperationException($"Failed to load pipeline at '{PipelinePath}'.");
                }

                if (manifest == null)
                {
                    throw new InvalidOperationException($"Failed to load manifest at '{ManifestPath}'.");
                }

                await Pipeline.RunPipelineWithManifest(pipeline, manifest);
                AssetDatabase.SaveAssets();
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError($"Deploy pipeline failed: {ex}");
                EditorApplication.Exit(1);
            }
        }
    }
}
