using System;
using System.Collections.Generic;
using System.Linq;

namespace customskin.Common.Skins
{
	internal static class SkinEditorAnimationGroups
	{
		private static readonly IReadOnlyDictionary<string, SkinEditorPose[]> Groups = SkinEditorDocument.Poses
			.GroupBy(pose => pose.State, StringComparer.Ordinal)
			.ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);

		internal static IReadOnlyList<SkinEditorPose> Get(string state)
			=> Groups.TryGetValue(state, out SkinEditorPose[]? poses) ? poses : SkinEditorDocument.Poses;
	}
}
