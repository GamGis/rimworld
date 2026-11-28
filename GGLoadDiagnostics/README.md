# Personal GG Load Diagnostics and compatibility

Local only; not for Workshop distribution. RN no longer owns the independent
compatibility fixes. RN's diversity, grooming, modular workbench and workbench
quality integration remain in RN, without a dependency on this personal mod.

The existing `1.6/Assemblies/GGLoadDiagnostics.dll` and About metadata were
imported byte-for-byte from the existing playable local mod on2026-10-22 because
its old editable source was not present in this shared workspace. The original
DLL is preserved, not reconstructed. About metadata now documents the added
diagnostics/compatibility modules and both supported versions.

`Source/GGLoadDiagnostics.csproj` builds the separate
`GGLoadDiagnostics.FloorTrace.dll`: passive load/movement/path-grid diagnostics,
relocated independent compatibility fixes and the Elder Dragon Maid guard.
`Source/Compatibility/` is their sole editable home. Relocated
`SpeciesDiversity.*` type names and Harmony IDs intentionally remain unchanged
to preserve map-component identity and patch ordering. Existing log prefixes
can retain RN names; there is no RN or HAR hard reference.

Diagnostics remain passive; compatibility guards are separate gameplay changes.
Tucked Furniture/DDLF cost repair is NOT implemented by this extraction.

## Versions and building

- 1.6: net472/cached Krafs references, Source/Assemblies output.
- 1.7: net10/installed1.7 game and Harmony, Source/Assemblies17 output.
- LoadFolders shares root XML and the original DLL;1.7 overrides the companion.
- `build-deploy.ps1 GGLoadDiagnostics -NoDeploy` builds/syncs both using its
  Separate17Binary opt-in, preventing old Unity native-array references on1.7.
- The first migration must update RN and Diagnostics together and remove the
  single stale deployed RN XML patch after backup. Use
  `tools/deploy-diagnostics-extraction.ps1 -Deploy`; without -Deploy it validates
  only. Both game process names must be absent before deployment.
- Removing Diagnostics disables the personal fixes, not RN's own gameplay.
