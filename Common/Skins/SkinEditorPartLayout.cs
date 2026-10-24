using System;
using System.Collections.Generic;

namespace customskin.Common.Skins
{
	public record SkinEditorPartCell(SkinEditorPart Part, int Column, int Row, string Icon, string Label);

	/// <summary>Screen-space anatomy for the part selector, independent of game UI elements.</summary>
	public static class SkinEditorPartLayout
	{
		private static readonly IReadOnlyList<SkinEditorPartCell> FacingRightCells = Array.AsReadOnly(new[]
		{
			new SkinEditorPartCell(SkinEditorPart.Head, 1, 0, "head", "头部"),
			new SkinEditorPartCell(SkinEditorPart.BackShoulder, 0, 1, "shoulder-front", "左肩"),
			new SkinEditorPartCell(SkinEditorPart.Torso, 1, 1, "torso", "身体"),
			new SkinEditorPartCell(SkinEditorPart.FrontShoulder, 2, 1, "shoulder-back", "右肩"),
			new SkinEditorPartCell(SkinEditorPart.BackArm, 0, 2, "arm-front", "左手"),
			new SkinEditorPartCell(SkinEditorPart.FrontArm, 2, 2, "arm-back", "右手"),
			new SkinEditorPartCell(SkinEditorPart.Legs, 1, 3, "legs", "腿部")
		});

		private static readonly IReadOnlyList<SkinEditorPartCell> FacingLeftCells = Array.AsReadOnly(new[]
		{
			new SkinEditorPartCell(SkinEditorPart.Head, 1, 0, "head", "头部"),
			new SkinEditorPartCell(SkinEditorPart.FrontShoulder, 0, 1, "shoulder-front", "左肩"),
			new SkinEditorPartCell(SkinEditorPart.Torso, 1, 1, "torso", "身体"),
			new SkinEditorPartCell(SkinEditorPart.BackShoulder, 2, 1, "shoulder-back", "右肩"),
			new SkinEditorPartCell(SkinEditorPart.FrontArm, 0, 2, "arm-front", "左手"),
			new SkinEditorPartCell(SkinEditorPart.BackArm, 2, 2, "arm-back", "右手"),
			new SkinEditorPartCell(SkinEditorPart.Legs, 1, 3, "legs", "腿部")
		});

		public static IReadOnlyList<SkinEditorPartCell> GetCells(bool mirrored)
			=> mirrored ? FacingLeftCells : FacingRightCells;
	}
}
