using customskin.Common.Players;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using Terraria;
using Terraria.GameContent;
using Terraria.GameContent.UI.Elements;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader.UI;
using Terraria.UI;

namespace customskin.Common.UI
{
	/// <summary>Native player pose selector; never consumes editor or library textures.</summary>
	internal sealed class SkinEditorAnimationButton : UIElement
	{
		private readonly string state;
		private readonly Func<bool> selected;
		private readonly UICharacter character;

		internal SkinEditorAnimationButton(string state, Func<bool> selected)
		{
			this.state = state;
			this.selected = selected;
			Width.Set(56f, 0f);
			Height.Set(64f, 0f);
			SetPadding(0f);
			OverflowHidden = true;

			Player player = new()
			{
				active = true,
				dead = false,
				whoAmI = -1,
				direction = 1,
				skinVariant = 0,
				hair = 0,
				head = -1,
				body = -1,
				legs = -1,
				hairColor = new Color(88, 58, 39),
				skinColor = new Color(255, 215, 175),
				eyeColor = new Color(50, 75, 110),
				shirtColor = new Color(70, 155, 190),
				underShirtColor = new Color(225, 235, 235),
				pantsColor = new Color(55, 70, 110),
				shoeColor = new Color(110, 75, 50)
			};
			SkinPlayer skin = player.GetModPlayer<SkinPlayer>();
			skin.IsVanillaAnimationPreview = true;
			skin.VanillaPreviewState = state;
			skin.VanillaPreviewWeaponType = state == "weapon-arm" ? ItemID.AmethystStaff : ItemID.CopperBroadsword;
			if (SkinPlayer.ShowsEditorPreviewWeapon(state))
				Main.instance.LoadItem(skin.VanillaPreviewWeaponType);

			character = new UICharacter(player, animated: false, hasBackPanel: false, characterScale: 0.85f, useAClone: false)
			{
				HAlign = 0.5f,
				VAlign = 0.5f,
				IgnoresMouseInteraction = true
			};
			Append(character);
		}

		protected override void DrawSelf(SpriteBatch spriteBatch)
		{
			base.DrawSelf(spriteBatch);
			Rectangle bounds = GetDimensions().ToRectangle();
			Color fill = selected() ? new Color(22, 80, 95) : IsMouseHovering ? new Color(54, 71, 112) : new Color(32, 44, 77);
			Color edge = selected() ? new Color(63, 225, 225) : new Color(92, 110, 160);
			Texture2D pixel = TextureAssets.MagicPixel.Value;
			spriteBatch.Draw(pixel, bounds, fill);
			spriteBatch.Draw(pixel, new Rectangle(bounds.X, bounds.Y, bounds.Width, 2), edge);
			spriteBatch.Draw(pixel, new Rectangle(bounds.X, bounds.Bottom - 2, bounds.Width, 2), edge);
			spriteBatch.Draw(pixel, new Rectangle(bounds.X, bounds.Y, 2, bounds.Height), edge);
			spriteBatch.Draw(pixel, new Rectangle(bounds.Right - 2, bounds.Y, 2, bounds.Height), edge);
			if (IsMouseHovering)
				UICommon.TooltipMouseText(Language.GetTextValue($"Mods.customskin.UI.EditorStates.{StateKey(state)}"));
		}

		private static string StateKey(string state) => state switch
		{
			"body-action" => "BodyAction",
			"jump-air" => "JumpAir",
			"ground-move" => "GroundMove",
			"weapon-arm" => "WeaponArm",
			"native-special" => "NativeSpecial",
			_ => "Idle"
		};
	}
}
