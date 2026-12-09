using System;
using System.Collections.Generic;

namespace customskin.Common.Skins
{
	internal static class SkinSelectionHistory
	{
		internal static string? Resolve(string? hash, IReadOnlyDictionary<string, string> replacements, Func<string, bool> isInstalled)
		{
			if (hash == null) return null;
			for (int remaining = replacements.Count; remaining >= 0; remaining--)
			{
				if (isInstalled(hash)) return hash;
				if (!replacements.TryGetValue(hash, out string? next)) return null;
				hash = next;
			}
			return null; // Cycles cannot name a currently installed skin.
		}
	}
}
