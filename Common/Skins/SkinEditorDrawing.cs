using System;
using System.Collections.Generic;

namespace customskin.Common.Skins
{
	/// <summary>Shared integer pixel geometry for the canvas ghost and committed shapes.</summary>
	public static class SkinEditorDrawing
	{
		public static bool FillColorsMatch(SkinEditorColor first, SkinEditorColor second)
			=> first.A == 0 && second.A == 0 || first == second;

		public static IReadOnlyList<(int X, int Y)> GetShapePixels(SkinEditorTool tool,
			int x0, int y0, int x1, int y1, bool filled)
		{
			if (tool is not (SkinEditorTool.Line or SkinEditorTool.Rectangle or SkinEditorTool.Ellipse))
				throw new ArgumentException("The selected tool does not draw a shape.", nameof(tool));
			List<(int X, int Y)> result = new();
			bool[] included = new bool[SkinEditorDocument.CellWidth * SkinEditorDocument.CellHeight];
			int left = Math.Min(x0, x1), right = Math.Max(x0, x1);
			int top = Math.Min(y0, y1), bottom = Math.Max(y0, y1);
			if (right < 0 || left >= SkinEditorDocument.CellWidth || bottom < 0 || top >= SkinEditorDocument.CellHeight)
				return result;

			if (tool == SkinEditorTool.Line)
			{
				RasterLine(x0, y0, x1, y1, Add);
			}
			else if (tool == SkinEditorTool.Rectangle)
			{
				for (int y = Math.Max(0, top); y <= Math.Min(SkinEditorDocument.CellHeight - 1, bottom); y++)
					for (int x = Math.Max(0, left); x <= Math.Min(SkinEditorDocument.CellWidth - 1, right); x++)
						if (filled || x == left || x == right || y == top || y == bottom)
							Add(x, y);
			}
			else if (left == right || top == bottom)
			{
				RasterLine(left, top, right, bottom, Add);
			}
			else if (filled)
			{
				// Derive filled scanlines from the exact same outline rasterizer. This
				// keeps the silhouette stable when toggling between outline and solid.
				Dictionary<int, (int Left, int Right)> rows = new();
				RasterEllipse(left, top, right, bottom, (x, y) =>
				{
					if ((uint)y >= SkinEditorDocument.CellHeight) return;
					if (rows.TryGetValue(y, out var row))
						rows[y] = (Math.Min(row.Left, x), Math.Max(row.Right, x));
					else rows[y] = (x, x);
				});
				foreach (var row in rows)
					for (int x = Math.Max(0, row.Value.Left); x <= Math.Min(SkinEditorDocument.CellWidth - 1, row.Value.Right); x++)
						Add(x, row.Key);
			}
			else
			{
				RasterEllipse(left, top, right, bottom, Add);
			}
			return result;

			void Add(int x, int y)
			{
				if ((uint)x >= SkinEditorDocument.CellWidth || (uint)y >= SkinEditorDocument.CellHeight)
					return;
				int index = y * SkinEditorDocument.CellWidth + x;
				if (included[index]) return;
				included[index] = true;
				result.Add((x, y));
			}
		}

		private static void RasterLine(int x0, int y0, int x1, int y1, Action<int, int> add)
		{
			if (x0 > x1 || x0 == x1 && y0 > y1)
				(x0, y0, x1, y1) = (x1, y1, x0, y0);
			long dx = Math.Abs((long)x1 - x0), dy = -Math.Abs((long)y1 - y0);
			int stepX = x0 < x1 ? 1 : -1, stepY = y0 < y1 ? 1 : -1;
			long error = dx + dy;
			while (true)
			{
				add(x0, y0);
				if (x0 == x1 && y0 == y1) break;
				long twiceError = 2 * error;
				if (twiceError >= dy) { error += dy; x0 += stepX; }
				if (twiceError <= dx) { error += dx; y0 += stepY; }
			}
		}

		private static void RasterEllipse(int left, int top, int right, int bottom, Action<int, int> add)
		{
			// Integer midpoint ellipse over inclusive bounds. Both endpoints are
			// retained, including odd/even diameters and very thin ellipses.
			long a = (long)right - left, b = (long)bottom - top, parity = b & 1;
			long dx = 4 * (1 - a) * b * b, dy = 4 * (parity + 1) * a * a;
			long error = dx + dy + parity * a * a;
			int x0 = left, x1 = right;
			int y0 = top + (int)((b + 1) / 2), y1 = y0 - (int)parity;
			long stepY = 8 * a * a, stepX = 8 * b * b;
			do
			{
				add(x1, y0); add(x0, y0); add(x0, y1); add(x1, y1);
				long twiceError = 2 * error;
				if (twiceError <= dy) { y0++; y1--; dy += stepY; error += dy; }
				if (twiceError >= dx || 2 * error > dy) { x0++; x1--; dx += stepX; error += dx; }
			} while (x0 <= x1);
			while ((long)y0 - y1 < b)
			{
				add(x0 - 1, y0); add(x1 + 1, y0++);
				add(x0 - 1, y1); add(x1 + 1, y1--);
			}
		}
	}
}
