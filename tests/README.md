# tests — gregMod.MoreModules

Tests, fixtures, and test documentation.

Back: [README.md](../README.md) · Docs: [docs/INDEX.md](../docs/INDEX.md).

## Persistence regression test
Run: `dotnet run --project tests/identity/IdentityTests.csproj -c Release`.
Covers the ambiguity guard in the save-time resolver, including vanilla twins.
In-game regression (not automated): on a copy of a save, buy a custom 100G
module and a vanilla QSFP+ module, leave one custom module loose, install
another, return one to a box, save, exit fully, relaunch, and verify identities,
speed, box counts, and that no extra objects spawned. Repeat two full cycles.
Check a custom RJ45/SFP+/SFP28 box and a vanilla twin separately. Repeat with
a compatible gregCore version that yields to MoreModules (e.g. v1.3.0).
