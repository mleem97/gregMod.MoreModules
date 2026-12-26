using System;
using System.Collections.Generic;

namespace GregModMoreModules
{
    internal static class ModuleIdentity
    {
        // With no extraction tag, require an actual change from the vanilla
        // speed and a unique registry match for form factor and base ID.
        internal static int FindUniqueVariant(int baseId, int form, float speed, float vanillaSpeed,
            IReadOnlyDictionary<int, ModuleRegistry.Entry> entries, Func<float, float, bool> approximately)
        {
            if (approximately(speed, vanillaSpeed)) return -1;
            int candidate = -1;
            foreach (var (id, entry) in entries)
            {
                if (entry.BasePrefabID != baseId || entry.ModuleSfpType != form ||
                    !approximately(entry.SpeedInternal, speed)) continue;
                if (candidate >= 0) return -1;
                candidate = id;
            }
            return candidate;
        }
    }
}
