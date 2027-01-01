# KerbalLifeSupportSystem agent quick guide

Short context file for coding agents so common repo facts do not need rediscovery each session.

## Snapshot

- **Engine**: Unity `6000.6.8f1` (`ProjectSettings/ProjectVersion.txt`)
- **SDK**: `ksp2redux.sdk` `0.2.9-26w47a` (`Packages/manifest.json`)
- **Primary artifact**: `Deploy/KerbalLifeSupportSystem.zip`

## Project layout

- `Assets/KerbalLifeSupportSystem/Code/` - runtime mod code (modules, UI controllers, data)
- `Assets/KerbalLifeSupportSystem/Definitions/` - part/resource definitions
- `Assets/KerbalLifeSupportSystem/Pipelines/` - ThunderKit pipeline + manifests
- `Assets/Utilities/Editor/` - repo-specific editor automation/workarounds
- `Assets/ThunderKitSettings/Logs/` - per-pipeline structured execution logs
- `Logs/Editor.log` - Unity batch/editor diagnostics

## Build and deploy flow

1. **C# compile sanity** (fast check):
   - `dotnet build KerbalLifeSupportSystem.csproj`
2. **Deploy pipeline** (headless):
   - `Unity -batchmode -nographics -projectPath <repo> -executeMethod Utilities.Editor.RunDeployPipeline.Execute -logFile <repo>/Logs/RunDeployPipeline.log`
3. **Expected output**:
   - `Deploy/KerbalLifeSupportSystem.zip`

`RunDeployPipeline` lives at `Assets/Utilities/Editor/RunDeployPipeline.cs` and executes:
`Assets/KerbalLifeSupportSystem/Pipelines/Deploy to Zip File.asset` with its manifest.

## Linux-specific stability hooks already in repo

- `EnsureLegacyAssemblyCSharp.cs`:
  materializes `Library/ScriptAssemblies/Assembly-CSharp*.dll` from `Packages/**/Assembly-CSharp*.dll` before/around compilation to satisfy legacy ThunderKit copy behavior.
- `StageAddressablesMetadata.cs`:
  copies `catalog.hash`, `catalog.json`, `settings.json`, `AddressablesLink/link.xml` into deploy addressables folder.
- Deploy pipeline includes `StageAddressablesMetadata` after `StageAddressablesGroups`.

## Release/version touchpoints

When bumping mod version, keep these in sync:

- `Assets/KerbalLifeSupportSystem/swinfo.json`
- `Assets/KerbalLifeSupportSystem/KerbalLifeSupportSystem.asset`
- `Assets/KerbalLifeSupportSystem/Pipelines/Build for Editor Manifest.asset`
- `Assets/KerbalLifeSupportSystem/Pipelines/Build for Player Manifest.asset`
- `Assets/KerbalLifeSupportSystem/Pipelines/Deploy to Zip File Manifest.asset`
