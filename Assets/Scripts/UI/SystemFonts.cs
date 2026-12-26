using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Unity draws nothing and logs an error every frame when an OS font list names a missing family.
public static class SystemFonts
{
    private static HashSet<string> installed;

    // Null when none of the families is installed.
    public static Font Create(int size, params string[] families)
    {
        installed ??= new HashSet<string>(Font.GetOSInstalledFontNames(), StringComparer.OrdinalIgnoreCase);
        var available = families.Where(installed.Contains).ToArray();
        return available.Length == 0 ? null : Font.CreateDynamicFontFromOSFont(available, size);
    }
}
