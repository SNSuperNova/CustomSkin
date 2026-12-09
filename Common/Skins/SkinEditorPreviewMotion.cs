using System;

namespace customskin.Common.Skins
{
	internal static class SkinEditorPreviewMotion
	{
		internal static float WeaponArmAim(bool upward) => upward ? -MathF.PI / 2f : 0f;
		internal const int DownwardStaffBodyFrame = 4;
		internal const float DownwardStaffAim = MathF.PI / 4f;
		internal static bool IsDownwardStaffPose(SkinEditorPose pose)
			=> pose.State == "body-action" && pose.BodyFrame == DownwardStaffBodyFrame;

		internal static int GetBodyActionPreviewFrame(bool downwardStaff, int remaining, int duration)
			=> downwardStaff ? DownwardStaffBodyFrame - 1 : GetBroadswordPreviewFrame(remaining, duration);

		// Vanilla broadswords use body atlas frames 1–3, while the held item
		// rotates on every tick. Body Action 4 is not part of this swing.
		internal static int GetBroadswordPreviewFrame(int remaining, int duration)
		{
			double phase = remaining / (double)Math.Max(1, duration);
			return phase < 0.333 ? 2 : phase < 0.666 ? 1 : 0;
		}

		internal static (int From, int To, float Blend) GetBroadswordPreviewBlend(int remaining, int duration)
		{
			float progress = 1f - Math.Clamp(remaining / (float)Math.Max(1, duration), 0f, 1f);
			// Place interpolation keys at the centers of the three native poses.
			// Clamp the ends: a new swing must never blend back through the old one.
			float pose = Math.Clamp(progress * 3f - 0.5f, 0f, 2f);
			int from = Math.Min((int)pose, 1);
			float between = pose - from;
			return (from, from + 1, between * between * (3f - 2f * between));
		}

		internal static float GetCanvasGripRotation(SkinEditorPose pose, int direction)
			=> pose.State == "weapon-arm" ? WeaponArmAim(upward: true) * (direction < 0 ? -1 : 1)
				: IsDownwardStaffPose(pose) ? (DownwardStaffAim + MathF.PI / 4f) * (direction < 0 ? -1 : 1)
				: GetWeaponRotation(pose, direction);

		internal static (int X, int Y) GetHandAnchor(int frontArmSlot) => frontArmSlot switch
		{
			2 or 7 => (8, 42),
			3 => (8, 15),
			4 => (29, 17),
			5 => (31, 34),
			6 => (29, 42),
			16 => (8, 40),
			25 => (8, 38),
			34 => (8, 36),
			_ => (20, 28)
		};

		internal static float GetWeaponRotation(SkinEditorPose pose, int direction)
		{
			if (pose.State == "weapon-arm")
				return WeaponArmAim(upward: false);
			if (!string.Equals(pose.State, "body-action", StringComparison.Ordinal))
				return 0f;

			// Body Action 1-4 represent the four authored phases of a normal
			// broadsword swing. The gold broadsword texture already points
			// diagonally upward at rotation zero, so rotating it from -90 to +90
			// degrees makes the blade sweep roughly 180 degrees around the hand.
			int phase = Math.Clamp(pose.BodyFrame - 1, 0, 3);
			float rotation = -MathF.PI / 2f + phase * (MathF.PI / 3f);
			return direction >= 0 ? rotation : -rotation;
		}
	}
}
