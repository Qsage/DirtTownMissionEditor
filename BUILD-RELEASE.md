# Building Dirt Town Mission Editor

Run from the repository root on Windows with .NET 10 SDK and PowerShell:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\Build-Release.ps1
```

The default builds the sole public Windows x64 edition (Lite). Use `-Edition Portable` or
`-Edition Both` only for internal testing; these builds are not intended for public distribution. `-SkipTests` is available for local experiments,
not recommended for public releases. Tests run once before publication.

- Portable: self-contained, no separate .NET installation required.
- Lite: framework-dependent; requires .NET 10 Desktop Runtime x64:
  https://dotnet.microsoft.com/en-us/download/dotnet/10.0

Both editions use normal multi-file publication, without single-file bundling,
trimming or ReadyToRun. English resource filtering is applied; remaining
non-English resource-only directories are removed from the staging output.
The script does not remove core runtime libraries.

Outputs are in `dist`: each edition has a versioned directory, ZIP and SHA-256
sidecar. Existing outputs are not overwritten. Move previous outputs away before
rebuilding the same edition and version. Older unsuffixed outputs can coexist.

The material catalog is required. README, USER-GUIDE, LICENSE, THIRD-PARTY-NOTICES and CHANGELOG files are copied
when available. Published files are checked for expected dependencies and
unexpected private files. Both requested packages are staged and validated before
moving them to their final paths. Final moves are not transactional.

Extract each ZIP outside the repository and launch Editor.App.exe. Test map
loading, materials, editing, saving, settings and the About dialog. Test Portable
on a supported Windows x64 machine without .NET Desktop Runtime, and Lite on one
with the required runtime. Distribute the complete ZIP, not the EXE alone.
