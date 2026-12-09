using System;

namespace customskin.Common.Skins
{
	public readonly record struct SkinBrowserLayoutResult(float HeaderHeight, float FooterHeight,
		float PreviewX, float PreviewY, float PreviewWidth, float PreviewHeight,
		float ListX, float ListY, float ListWidth, float ListHeight, bool Stacked);

	public readonly record struct SkinBrowserRowLayoutResult(float Height, float RadioX, float ThumbnailX,
		float TextX, float TextWidth, float ActionsX, float ActionsY, float ActionSize, float ActionGap, bool Wrapped);

	/// <summary>Responsive geometry shared by the library and authoring project pages.</summary>
	public static class SkinBrowserLayout
	{
		public static SkinBrowserLayoutResult Calculate(float availableWidth, float availableHeight)
		{
			float width = FiniteSize(availableWidth), height = FiniteSize(availableHeight);
			if (width == 0 || height == 0) return default;
			float header = Math.Min(height, width < 820 ? 94 : 50);
			float footer = Math.Min(64, Math.Max(0, height - header));
			float contentY = Math.Min(height, header + 12);
			float contentHeight = Math.Max(0, height - contentY - footer - 12);
			bool stacked = width < 620;
			if (stacked)
			{
				float previewHeight = Math.Min(136, contentHeight * 0.36f);
				float listY = Math.Min(height, contentY + previewHeight + Math.Min(14, contentHeight - previewHeight));
				float listHeight = Math.Max(0, contentY + contentHeight - listY);
				return new(header, footer, 0, contentY, width, previewHeight, 0, listY, width, listHeight, true);
			}
			float preview = Math.Min(width, Math.Clamp(width * 0.24f, 200, 280));
			float listX = Math.Min(width, preview + 20);
			return new(header, footer, 0, contentY, preview, contentHeight,
				listX, contentY, Math.Max(0, width - listX), contentHeight, false);
		}

		public static SkinBrowserRowLayoutResult Row(float availableWidth, int actionCount, bool radio)
		{
			float width = FiniteSize(availableWidth);
			int count = Math.Clamp(actionCount, 0, 8);
			const float size = 34, gap = 6;
			float actionsWidth = count == 0 ? 0 : count * size + (count - 1) * gap;
			float thumbnailX = Math.Min(width, radio ? 42 : 12);
			float textX = Math.Min(width, thumbnailX + 48);
			float actionsX = Math.Max(0, width - 12 - actionsWidth);
			bool wrapped = count > 0 && actionsX - textX - 12 < 116;
			float actualSize = size;
			float actualGap = gap;
			if (wrapped && actionsWidth > Math.Max(0, width - 24))
			{
				actualGap = Math.Min(gap, Math.Max(0, width / Math.Max(1, count) * 0.12f));
				actualSize = Math.Max(0, (width - Math.Min(24, width) - Math.Max(0, count - 1) * actualGap) / Math.Max(1, count));
				actionsWidth = count * actualSize + Math.Max(0, count - 1) * actualGap;
				actionsX = Math.Max(0, width - 12 - actionsWidth);
			}
			float textWidth = Math.Max(0, (wrapped ? width - 12 : actionsX - 12) - textX);
			if (count == 0) textWidth = Math.Max(0, width - textX - 12);
			return new(wrapped ? 116 : 82, Math.Min(16, width), thumbnailX, textX, textWidth,
				actionsX, wrapped ? 72 : 24, actualSize, actualGap, wrapped);
		}

		private static float FiniteSize(float value) => float.IsFinite(value) ? Math.Max(0, value) : 0;
	}
}
