using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.UI;

namespace customskin.Common.UI
{
	internal sealed class SkinEditorWeaponFrameButton : UIElement
	{
		private readonly int itemType;
		private readonly string? badge;
		private readonly string hint;
		private readonly Func<bool> selected;

		internal SkinEditorWeaponFrameButton(int itemType, string? badge, string hint, Func<bool> selected)
		{
			this.itemType = itemType;
			this.badge = badge;
			this.hint = hint;
			this.selected = selected;
			Main.instance.LoadItem(itemType);
		}

		protected override void DrawSelf(SpriteBatch batch)
		{
			Rectangle bounds = GetDimensions().ToRectangle();
			if (bounds.Width <= 0 || bounds.Height <= 0) return;
			bool active = selected();
			SkinEditorIconButton.DrawBox(batch, bounds,
				active ? new Color(21, 77, 91) : IsMouseHovering ? new Color(54, 71, 112) : new Color(40, 54, 91),
				active ? new Color(56, 230, 226) : new Color(77, 99, 148));
			Texture2D icon = TextureAssets.Item[itemType].Value;
			int badgeWidth = badge != null && bounds.Width >= 30 ? 13 : 0;
			float scale = Math.Min((bounds.Width - badgeWidth - 6f) / icon.Width, (bounds.Height - 6f) / icon.Height);
			if (scale > 0)
			{
				int width = Math.Max(1, (int)(scale * icon.Width)), height = Math.Max(1, (int)(scale * icon.Height));
				batch.Draw(icon, new Rectangle(bounds.X + (bounds.Width - badgeWidth - width) / 2,
					bounds.Y + (bounds.Height - height) / 2, width, height), Color.White);
			}
			if (badgeWidth > 0)
				Utils.DrawBorderString(batch, badge!, new Vector2(bounds.Right - 3, bounds.Bottom - 13), Color.White, 0.55f, 1f);
			if (IsMouseHovering) SkinTooltipState.ShowTooltip(hint);
		}
	}
}
