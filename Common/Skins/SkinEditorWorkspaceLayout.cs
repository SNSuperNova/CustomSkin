using System;

namespace customskin.Common.Skins
{
	public readonly record struct SkinEditorWorkspaceLayoutResult(
		float RailWidth, float ColorX, float ColorWidth,
		float CanvasX, float CanvasWidth, float FrameX, float FrameWidth,
		float LeftSplitterX, float RightSplitterX, float Gap);

	/// <summary>Width allocation independent of game UI elements and saved preferences.</summary>
	public static class SkinEditorWorkspaceLayout
	{
		public static SkinEditorWorkspaceLayoutResult Calculate(float availableWidth,
			float requestedColorWidth, float requestedFrameWidth)
		{
			float width = float.IsFinite(availableWidth) ? Math.Max(0, availableWidth) : 0;
			float rail = width >= 300 ? 60 : width * 0.15f;
			float gap = Math.Min(8, width / 50);
			float colorRequest = float.IsFinite(requestedColorWidth) ? requestedColorWidth : 220;
			float frameRequest = float.IsFinite(requestedFrameWidth) ? requestedFrameWidth : 180;
			float color = Math.Clamp(colorRequest, 140, Math.Max(140, width * 0.26f));
			float frame = Math.Clamp(frameRequest, 180, Math.Max(180, width * 0.31f));
			float minimumCanvas = Math.Min(180, width * 0.3f);
			float sidebarBudget = Math.Max(0, width - rail - gap * 4 - minimumCanvas);
			float requestedTotal = color + frame;
			if (requestedTotal > sidebarBudget)
			{
				// Neither sidebar wins over the other when the window shrinks. Keep
				// their relative widths and reserve a usable central drawing area.
				float ratio = sidebarBudget / requestedTotal;
				color *= ratio;
				frame = Math.Max(0, sidebarBudget - color);
			}

			float canvas = Math.Max(0, width - rail - color - frame - gap * 4);
			float colorX = rail + gap;
			float canvasX = colorX + color + gap;
			float frameX = canvasX + canvas + gap;
			return new SkinEditorWorkspaceLayoutResult(rail, colorX, color,
				canvasX, canvas, frameX, frame, canvasX - gap, frameX - gap, gap);
		}
	}
}
