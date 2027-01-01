using System;
using System.IO;
using System.Threading.Tasks;
using ThunderKit.Core.Attributes;
using ThunderKit.Core.Pipelines;
using ThunderKit.Core.Paths;

namespace Utilities.Editor
{
    [PipelineSupport(typeof(Pipeline))]
    [ManifestProcessor]
    public class StageAddressablesMetadata : PipelineJob
    {
        private static readonly string[] RelativeFiles =
        {
            "catalog.hash",
            "catalog.json",
            "settings.json",
            "AddressablesLink/link.xml"
        };

        [PathReferenceResolver]
        public string targetFolder = "Deploy/KerbalLifeSupportSystem/addressables";

        public override Task Execute(Pipeline pipeline)
        {
            var sourceRoot = ResolveSourceRoot();
            if (string.IsNullOrEmpty(sourceRoot))
            {
                pipeline.Log(LogLevel.Warning, "Addressables metadata source not found under Library/com.unity.addressables/aa");
                return Task.CompletedTask;
            }

            var targetRoot = PathReference.ResolvePath(targetFolder, pipeline, this);
            var copied = 0;

            foreach (var relativePath in RelativeFiles)
            {
                var sourcePath = Path.Combine(sourceRoot, relativePath).Replace('\\', '/');
                if (!File.Exists(sourcePath))
                {
                    pipeline.Log(LogLevel.Warning, $"Addressables metadata file missing: {sourcePath}");
                    continue;
                }

                var destinationPath = Path.Combine(targetRoot, relativePath).Replace('\\', '/');
                var destinationDirectory = Path.GetDirectoryName(destinationPath);
                if (!string.IsNullOrEmpty(destinationDirectory))
                {
                    Directory.CreateDirectory(destinationDirectory);
                }

                File.Copy(sourcePath, destinationPath, true);
                copied++;
            }

            pipeline.Log(LogLevel.Information, $"Copied {copied} addressables metadata file(s) to {targetRoot}");
            return Task.CompletedTask;
        }

        private static string ResolveSourceRoot()
        {
            var linuxPath = "Library/com.unity.addressables/aa/Linux";
            if (Directory.Exists(linuxPath))
            {
                return linuxPath;
            }

            var windowsPath = "Library/com.unity.addressables/aa/Windows";
            if (Directory.Exists(windowsPath))
            {
                return windowsPath;
            }

            return null;
        }
    }
}
