using System;
using System.Collections.Generic;
using System.Linq;

namespace customskin.Common.Skins
{
	internal enum WeaponArmExample { Megashark, StellarTune }

	internal readonly record struct WeaponPreviewTick(int FrameIndex, int AnimationRemaining, int ItemTimeRemaining);

	internal static class SkinEditorAnimationGroups
	{
		private static readonly IReadOnlyDictionary<string, SkinEditorPose[]> Groups = SkinEditorDocument.Poses
			.GroupBy(pose => pose.State, StringComparer.Ordinal)
			.ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);

		internal static IReadOnlyList<SkinEditorPose> Get(string state)
			=> Groups.TryGetValue(state, out SkinEditorPose[]? poses) ? poses : SkinEditorDocument.Poses;

		private static readonly SkinEditorPose[] HoldFrames = Groups["weapon-arm"].Take(1).ToArray();
		internal static WeaponArmExample ExampleFor(SkinEditorPose pose)
			=> pose.ExplicitFrontArm == 7 ? WeaponArmExample.Megashark : WeaponArmExample.StellarTune;

		internal static IReadOnlyList<SkinEditorPose> GetWeaponArmPreview(WeaponArmExample example) => example switch
		{
			WeaponArmExample.Megashark => HoldFrames,
			_ => Groups["weapon-arm"]
		};

		internal static WeaponPreviewTick GetWeaponPreviewTick(ulong elapsedTicks, int useAnimation, int useTime, int frameCount)
		{
			int duration = Math.Max(1, useAnimation), cadence = Math.Max(1, useTime);
			int elapsed = (int)(elapsedTicks % (ulong)duration);
			// Smallest elapsed phase is the first frame, including held weapons
			// that intentionally use only one frame for an entire use cycle.
			return new WeaponPreviewTick((int)((long)elapsed * Math.Max(1, frameCount) / duration),
				duration - elapsed, cadence - elapsed % cadence);
		}

		internal static WeaponPreviewTick GetGuitarPreviewTick(ulong elapsedTicks, int useAnimation, int useTime)
		{
			const ulong holdTicks = 30, ticksPerNativeTick = 4;
			ulong cycle = holdTicks + (ulong)Math.Max(1, useAnimation) * ticksPerNativeTick;
			ulong phase = elapsedTicks % cycle;
			return phase < holdTicks ? default
				: GetWeaponPreviewTick((phase - holdTicks) / ticksPerNativeTick, useAnimation, useTime, 1);
		}
	}
}
