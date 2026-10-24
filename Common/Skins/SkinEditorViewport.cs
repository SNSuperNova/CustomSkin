using System;

namespace customskin.Common.Skins
{
	/// <summary>
	/// A single coordinate transform for pixel drawing, overlays and hit testing.
	/// Pan values are measured in source pixels, independently of zoom/UI scale.
	/// </summary>
	public static class SkinEditorViewport
	{
		public static (float X, float Y) GetOrigin(float viewportX, float viewportY,
			float viewportWidth, float viewportHeight, int zoom, float panX, float panY)
		{
			int scale = Math.Clamp(zoom, 1, 32);
			return (viewportX + (viewportWidth - SkinEditorDocument.CellWidth * scale) / 2f + panX * scale,
				viewportY + (viewportHeight - SkinEditorDocument.CellHeight * scale) / 2f + panY * scale);
		}

		/// <summary>Keeps the continuous source coordinate under the cursor stationary.</summary>
		public static (float PanX, float PanY) ZoomAt(float viewportX, float viewportY,
			float viewportWidth, float viewportHeight, int oldZoom, int newZoom,
			float panX, float panY, float mouseX, float mouseY)
		{
			int previousScale = Math.Clamp(oldZoom, 1, 32);
			int nextScale = Math.Clamp(newZoom, 1, 32);
			float scaleDifference = 1f / nextScale - 1f / previousScale;
			return (panX + (mouseX - viewportX - viewportWidth / 2f) * scaleDifference,
				panY + (mouseY - viewportY - viewportHeight / 2f) * scaleDifference);
		}

		public static bool TryGetPixel(float viewportX, float viewportY,
			float viewportWidth, float viewportHeight, int zoom, float panX, float panY,
			float mouseX, float mouseY, bool mirror, out int x, out int y)
		{
			x = y = -1;
			if (viewportWidth <= 0 || viewportHeight <= 0 ||
				mouseX < viewportX || mouseY < viewportY ||
				mouseX >= viewportX + viewportWidth || mouseY >= viewportY + viewportHeight)
				return false;
			int scale = Math.Clamp(zoom, 1, 32);
			(float originX, float originY) = GetOrigin(viewportX, viewportY, viewportWidth, viewportHeight, scale, panX, panY);
			int visualX = (int)MathF.Floor((mouseX - originX) / scale);
			int visualY = (int)MathF.Floor((mouseY - originY) / scale);
			if ((uint)visualX >= SkinEditorDocument.CellWidth || (uint)visualY >= SkinEditorDocument.CellHeight)
				return false;
			x = mirror ? SkinEditorDocument.CellWidth - 1 - visualX : visualX;
			y = visualY;
			return true;
		}
	}
}
