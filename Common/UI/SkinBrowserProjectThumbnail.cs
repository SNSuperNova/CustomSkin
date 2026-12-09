using System;
using customskin.Common.Players;
using customskin.Common.Skins;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent.UI.Elements;
using Terraria.ModLoader;
using Terraria.UI;

namespace customskin.Common.UI
{
	/// <summary>A row-owned idle model. Never replaces the selected project or equipped skin textures.</summary>
	internal sealed class SkinBrowserProjectThumbnail : UIElement, IDisposable
	{
		private readonly Func<NormalizedSkinPackage> load;
		private SkinTextureSystem.TextureSet? textures;
		private SkinPlayer? preview;
		private bool failed, disposed;

		internal SkinBrowserProjectThumbnail(Func<NormalizedSkinPackage> load)
		{
			this.load = load;
			Width.Set(0, 1); Height.Set(0, 1);
			IgnoresMouseInteraction = true; OverflowHidden = true;
		}

		public override void Update(GameTime gameTime)
		{
			// UIList culls drawing, but still updates offscreen rows. Retire those
			// models here, before drawing starts, so a long project list stays bounded.
			for (UIElement? ancestor = Parent; ancestor != null; ancestor = ancestor.Parent)
				if (ancestor is UIList list)
				{
					if (!GetDimensions().ToRectangle().Intersects(list.GetInnerDimensions().ToRectangle()))
						ReleasePreview();
					break;
				}
			base.Update(gameTime);
		}

		protected override void DrawSelf(SpriteBatch spriteBatch)
		{
			if (disposed || failed || textures != null) return;
			try
			{
				textures = ModContent.GetInstance<SkinTextureSystem>().TryCreateBrowserPreview(load);
				if (textures == null) return;
				Player player = Main.LocalPlayer.SerializedClone();
				player.dead = false; player.active = true; player.direction = 1;
				preview = player.GetModPlayer<SkinPlayer>();
				preview.IsManagerPreview = true;
				preview.IsCreatorPreview = true;
				preview.IsEditorActionPreview = false;
				preview.IsVanillaAnimationPreview = false;
				preview.ManagerPreviewSkinHash = null;
				preview.ManagerPreviewState = "idle";
				preview.BrowserPreviewTextures = textures;
				Append(new SkinBrowserCharacter(player, 0.8f, textures.Layout));
				Recalculate();
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				failed = true; ReleasePreview();
				ModContent.GetInstance<CustomSkinMod>().Logger.Warn($"Could not create project idle thumbnail: {exception.Message}");
			}
		}

		private void ReleasePreview()
		{
			if (preview != null) preview.BrowserPreviewTextures = null;
			preview = null;
			RemoveAllChildren();
			textures?.Dispose(); textures = null;
		}

		public void Dispose()
		{
			disposed = true; ReleasePreview();
		}
	}
}
