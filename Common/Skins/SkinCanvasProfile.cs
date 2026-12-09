using System;

namespace customskin.Common.Skins
{
	public sealed class SkinCanvasProfile
	{
		public const string StandardId = "terraria-humanoid-v1";
		public const string ExpandedId = "terraria-humanoid-v2";
		public const int NativeWidth = 40;
		public const int NativeHeight = 56;
		public const int NativeFeetInset = 4;
		public const int GridStep = 2;
		public static SkinCanvasProfile Standard { get; } = new(StandardId, NativeWidth, NativeHeight);
		public static SkinCanvasProfile Expanded { get; } = new(ExpandedId, 64, 80);

		private SkinCanvasProfile(string id, int width, int height)
			=> (Id, Width, Height) = (id, width, height);

		public string Id { get; }
		public int Width { get; }
		public int Height { get; }
		public int PadX => (Width - NativeWidth) / 2;
		public int PadY => (Height - NativeHeight) / 2;
		public int GroundY => PadY + NativeHeight - NativeFeetInset;
		public bool IsExpanded => Id == ExpandedId;
		public int VerticalHeight => Height * 20;
		public int BodyWidth => Width * 9;
		public int BodyHeight => Height * 4;
		public int VerticalBytes => Width * VerticalHeight * 4;
		public int BodyBytes => BodyWidth * BodyHeight * 4;

		public static SkinCanvasProfile FromId(string id) => id switch
		{
			StandardId => Standard,
			ExpandedId => Expanded,
			_ => throw new SkinPackageException("manifest.profile", $"Unsupported profile: {id}.")
		};

		public static bool IsLightChecker(int x, int y) => ((x / GridStep + y / GridStep) & 1) != 0;

		// Include padding only on sides touched by the native source rectangle.
		// Cropped vanilla draws keep their crop and do not sample adjacent atlas cells.
		public bool TryExpandFrame(int nativeX, int nativeY, int nativeWidth, int nativeHeight, bool body, out SkinExpandedFrame frame)
		{
			frame = default;
			if (!IsExpanded || nativeX < 0 || nativeY < 0 || nativeWidth <= 0 || nativeHeight <= 0)
				return false;
			int column = nativeX / NativeWidth, row = nativeY / NativeHeight;
			int x = nativeX % NativeWidth, y = nativeY % NativeHeight;
			if (column >= (body ? 9 : 1) || row >= (body ? 4 : 20) ||
				nativeWidth > NativeWidth - x || nativeHeight > NativeHeight - y)
				return false;
			int left = x == 0 ? PadX : 0, top = y == 0 ? PadY : 0;
			int right = nativeWidth == NativeWidth - x ? PadX : 0;
			int bottom = nativeHeight == NativeHeight - y ? PadY : 0;
			frame = new(column * Width + PadX + x - left, row * Height + PadY + y - top,
				nativeWidth + left + right, nativeHeight + top + bottom, left, right, top, bottom);
			return true;
		}

		// Pad each frame separately; padding the entire atlas would displace later slots.
		public static byte[] ExpandAtlas(byte[] pixels, bool body)
		{
			int columns = body ? 9 : 1, rows = body ? 4 : 20;
			int sourceWidth = NativeWidth * columns;
			if (pixels.Length != sourceWidth * NativeHeight * rows * 4)
				throw new ArgumentException("Invalid standard atlas length.", nameof(pixels));
			int targetWidth = Expanded.Width * columns;
			byte[] result = new byte[targetWidth * Expanded.Height * rows * 4];
			for (int row = 0; row < rows; row++)
			for (int col = 0; col < columns; col++)
			for (int y = 0; y < NativeHeight; y++)
			{
				int source = ((row * NativeHeight + y) * sourceWidth + col * NativeWidth) * 4;
				int target = ((row * Expanded.Height + Expanded.PadY + y) * targetWidth + col * Expanded.Width + Expanded.PadX) * 4;
				pixels.AsSpan(source, NativeWidth * 4).CopyTo(result.AsSpan(target));
			}
			return result;
		}
	}

	public readonly record struct SkinExpandedFrame(int X, int Y, int Width, int Height, int Left, int Right, int Top, int Bottom)
	{
		public (int X, int Y) OriginOffset(bool flipX, bool flipY) => (flipX ? Right : Left, flipY ? Bottom : Top);
	}
}
