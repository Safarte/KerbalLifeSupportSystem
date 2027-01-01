using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace Utilities.Editor
{
    [InitializeOnLoad]
    public static class EnsureLegacyAssemblyCSharp
    {
        private const string ScriptAssembliesDir = "Library/ScriptAssemblies";

        static EnsureLegacyAssemblyCSharp()
        {
            CompilationPipeline.compilationStarted -= OnCompilationStarted;
            CompilationPipeline.compilationStarted += OnCompilationStarted;
            EditorApplication.delayCall += EnsureTargetFilesExist;
        }

        private static void OnCompilationStarted(object _)
        {
            EnsureTargetFilesExist();
        }

        private static void EnsureTargetFilesExist()
        {
            try
            {
                var sourceFiles = Directory.GetFiles("Packages", "Assembly-CSharp*.dll", SearchOption.AllDirectories);
                if (!sourceFiles.Any())
                {
                    return;
                }

                Directory.CreateDirectory(ScriptAssembliesDir);

                foreach (var sourcePath in sourceFiles)
                {
                    var targetPath = Path.Combine(ScriptAssembliesDir, Path.GetFileName(sourcePath));
                    if (File.Exists(targetPath))
                    {
                        File.SetAttributes(targetPath, FileAttributes.Normal);
                        var sourceTime = File.GetLastWriteTimeUtc(sourcePath);
                        var targetTime = File.GetLastWriteTimeUtc(targetPath);
                        if (targetTime >= sourceTime)
                        {
                            continue;
                        }
                    }

                    File.Copy(sourcePath, targetPath, true);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"Failed to prepare legacy Assembly-CSharp compatibility files: {ex.Message}");
            }
        }
    }
}
