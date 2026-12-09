using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.UI;
using Terraria.UI.Chat;

namespace customskin.Common.UI
{
	// Draw CustomSkin hints as UI text, never as item tooltips. Draw after all
	// children so scroll panes and floating windows do not clip the popup.
	internal abstract class SkinTooltipState : UIState
	{
		private static SkinTooltipState? drawingState;
		private string? tooltip;

		internal static void ShowTooltip(string text)
		{
			if (drawingState != null && !string.IsNullOrWhiteSpace(text))
				drawingState.tooltip = text;
		}

		public override void Draw(SpriteBatch spriteBatch)
		{
			tooltip = null;
			SkinTooltipState? previous = drawingState;
			drawingState = this;
			try { base.Draw(spriteBatch); }
			finally { drawingState = previous; }
			if (tooltip is not string text) return;

			const int padding = 7, margin = 4;
			Rectangle viewport = GetDimensions().ToRectangle();
			if (viewport.Width <= (margin + padding) * 2 || viewport.Height <= (margin + padding) * 2) return;
			var font = FontAssets.MouseText.Value;
			Vector2 size = ChatManager.GetStringSize(font, text, Vector2.One);
			float scale = Math.Min(1f, Math.Min(
				(viewport.Width - (margin + padding) * 2) / Math.Max(1f, size.X),
				(viewport.Height - (margin + padding) * 2) / Math.Max(1f, size.Y)));
			int width = Math.Min(viewport.Width - margin * 2, (int)MathF.Ceiling(size.X * scale) + padding * 2);
			int height = Math.Min(viewport.Height - margin * 2, (int)MathF.Ceiling(size.Y * scale) + padding * 2);
			Vector2 mouse = SkinEditorInput.Mouse;
			int x = Math.Clamp((int)mouse.X + 16, viewport.Left + margin, viewport.Right - margin - width);
			int preferredY = (int)mouse.Y + 16;
			if (preferredY + height > viewport.Bottom - margin) preferredY = (int)mouse.Y - height - 8;
			int y = Math.Clamp(preferredY, viewport.Top + margin, viewport.Bottom - margin - height);

			if (Main.SettingsEnabled_OpaqueBoxBehindTooltips)
				SkinEditorIconButton.DrawBox(spriteBatch, new Rectangle(x, y, width, height),
					new Color(25, 32, 79, 252), new Color(8, 12, 27));
			ChatManager.DrawColorCodedStringWithShadow(spriteBatch, font, text,
				new Vector2(x + padding, y + padding), Color.White, 0f, Vector2.Zero, new Vector2(scale));
		}
	}
}
