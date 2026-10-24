using System;

namespace customskin.Common.Skins
{
	internal static class SkinEditorPreviewMotion
	{
		internal static float GetWeaponRotation(SkinEditorPose pose, int direction)
		{
			if (!string.Equals(pose.State, "body-action", StringComparison.Ordinal))
				return 0f;

			// Body Action 1-4 represent the four authored phases of a normal
			// broadsword swing. The copper broadsword texture already points
			// diagonally upward at rotation zero, so rotating it from -90 to +90
			// degrees makes the blade sweep roughly 180 degrees around the hand.
			int phase = Math.Clamp(pose.BodyFrame - 1, 0, 3);
			float rotation = -MathF.PI / 2f + phase * (MathF.PI / 3f);
			return direction >= 0 ? rotation : -rotation;
		}
	}
}
