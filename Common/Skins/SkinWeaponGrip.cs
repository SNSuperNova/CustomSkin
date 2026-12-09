using System;
using System.Linq;

namespace customskin.Common.Skins
{
	public readonly record struct SkinGripOffset(int X, int Y);
	internal enum LiveWeaponGripTrack { Swing, Hold, AllArms }

	// Separate four-frame tracks for swings and weapon-arm poses.
	// Positive X/Y follow the right-facing canvas.
	public static class SkinWeaponGrip
	{
		public const int FrameCount = 4;
		public const int Limit = 64;

		// Prefer the actual front-arm atlas cell. If another animation overrides
		// it, the body frame or swing progress can still select a calibrated pose.
		public static int ResolveSwingFrame(int frontArmSlot, int bodyFrame, int animation, int duration)
		{
			if (frontArmSlot is >= 3 and <= 6) return frontArmSlot - 2;
			if (bodyFrame is >= 1 and <= FrameCount) return bodyFrame;
			if (animation <= 0 || duration <= 0) return 0;
			int elapsed = duration - Math.Clamp(animation, 1, duration);
			return 1 + (int)((long)elapsed * FrameCount / duration);
		}

		public static int PreviewFrame(SkinEditorPose pose) => pose.State switch
		{
			"body-action" when pose.BodyFrame is >= 1 and <= FrameCount => pose.BodyFrame,
			"weapon-arm" when pose.ExplicitFrontArm is int slot && WeaponArmFrame(slot) is > 0 and var frame => FrameCount + frame,
			_ => 0
		};

		internal static int WeaponArmFrame(int frontArmSlot)
			=> frontArmSlot switch { 7 => 1, 16 => 2, 25 => 3, 34 => 4, _ => 0 };

		internal static int ResolveLiveFrame(LiveWeaponGripTrack track, int frontArmSlot, int bodyFrame, int animation, int duration)
		{
			if (track == LiveWeaponGripTrack.Swing)
				return ResolveSwingFrame(frontArmSlot, bodyFrame, animation, duration);
			int exact = WeaponArmFrame(frontArmSlot);
			if (exact != 0) return exact;
			if (track == LiveWeaponGripTrack.Hold || animation <= 0 || duration <= 0) return 1;
			int elapsed = duration - Math.Clamp(animation, 1, duration);
			return 1 + (int)((long)elapsed * FrameCount / duration);
		}

		internal static SkinGripOffset ResolveLiveOffset(LiveWeaponGripTrack track, int frame,
			SkinGripOffset[]? swingOffsets, SkinGripOffset[]? weaponArmOffsets)
			=> At(track == LiveWeaponGripTrack.Swing ? swingOffsets : weaponArmOffsets, frame);

		public static bool ShowsByDefault(SkinCanvasProfile layout, SkinEditorPose pose)
			=> layout.IsExpanded && PreviewFrame(pose) != 0;

		public static SkinGripOffset At(SkinGripOffset[]? offsets, int bodyFrame)
			=> offsets != null && (uint)(bodyFrame - 1) < (uint)offsets.Length ? offsets[bodyFrame - 1] : default;

		public static SkinGripOffset Clamp(int x, int y) => new(Math.Clamp(x, -Limit, Limit), Math.Clamp(y, -Limit, Limit));

		public static SkinGripOffset[]? Canonical(SkinGripOffset[] offsets)
			=> offsets.Any(offset => offset != default) ? (SkinGripOffset[])offsets.Clone() : null;

		public static SkinGripOffset ForDirection(SkinGripOffset offset, int direction)
			=> new(direction < 0 ? -offset.X : offset.X, offset.Y);
	}
}
