using System;
using customskin.Common.Skins;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.GameContent.UI.Elements;
using Terraria.GameInput;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.UI;

namespace customskin.Common.UI
{
	internal static class SkinEditorInput
	{
		internal static Vector2 Mouse => UserInterface.ActiveInstance?.MousePosition ?? new Vector2(Main.mouseX, Main.mouseY);
		internal static bool Hit(UIElement element) => element.ContainsPoint(Mouse);
	}

	/// <summary>Fits localized labels to their assigned cell instead of widening the panel.</summary>
	internal sealed class SkinEditorTextButton : UITextPanel<string>
	{
		private readonly float preferredTextScale;
		private string? measuredText;
		private object? measuredFont;
		private float unscaledTextWidth;
		private bool reducedText;
		internal Func<string>? Tooltip { get; set; }

		internal SkinEditorTextButton(string text, float textScale = 0.66f) : base(text, textScale)
		{
			preferredTextScale = float.IsFinite(textScale) && textScale > 0 ? textScale : 0.66f;
		}

		public override void SetText(string text, float textScale, bool large)
		{
			// The base constructor and base Recalculate both dispatch through this
			// method. It must not depend on initialized derived fields. UITextPanel
			// otherwise sets MinWidth to the entire untranslated/unfitted label.
			base.SetText(text, textScale, large);
			MinWidth.Set(0, 0);
		}

		public override void Recalculate()
		{
			if (Parent != null && preferredTextScale > 0)
			{
				float parentWidth = Parent.GetInnerDimensions().Width;
				if (!float.IsFinite(parentWidth)) parentWidth = 0;
				float assignedWidth = Width.GetValue(parentWidth);
				float maximumWidth = MaxWidth.GetValue(parentWidth);
				if (!float.IsFinite(assignedWidth)) assignedWidth = 0;
				if (!float.IsFinite(maximumWidth)) maximumWidth = Math.Max(0, parentWidth);
				assignedWidth = Math.Clamp(assignedWidth, 0, Math.Max(0, maximumWidth));
				float textWidth = Math.Max(0, assignedWidth - MarginLeft - MarginRight - PaddingLeft - PaddingRight - 4);
				var font = IsLarge ? FontAssets.DeathText.Value : FontAssets.MouseText.Value;
				string text = Text;
				if (!string.Equals(measuredText, text, StringComparison.Ordinal) || !ReferenceEquals(measuredFont, font))
				{
					measuredText = text; measuredFont = font;
					unscaledTextWidth = Terraria.UI.Chat.ChatManager.GetStringSize(font, text, Vector2.One).X;
				}
				float scale = unscaledTextWidth > 0 ? Math.Min(preferredTextScale, textWidth / unscaledTextWidth) : preferredTextScale;
				reducedText = scale < preferredTextScale - 0.001f;
				SetText(text, scale, IsLarge);
			}
			base.Recalculate();
		}

		protected override void DrawSelf(SpriteBatch spriteBatch)
		{
			var bounds = GetDimensions();
			if (bounds.Width <= 0 || bounds.Height <= 0) return;
			base.DrawSelf(spriteBatch);
			if (IsMouseHovering)
			{
				if (Tooltip != null) SkinTooltipState.ShowTooltip(Tooltip());
				else if (reducedText && Text.Length > 3) SkinTooltipState.ShowTooltip(Text);
			}
		}
	}

	/// <summary>Displays packaged open-source artwork; selection never repaints the glyph.</summary>
	internal sealed class SkinEditorIconButton : UIElement
	{
		private readonly string icon;
		private readonly Func<string> tooltip;
		private readonly Func<bool> selected;
		private readonly Func<bool> enabled;
		private readonly string? badge;
		internal int IconSize { get; set; } = 28;
		internal SkinEditorIconButton(string icon, Func<string> tooltip, Func<bool>? selected = null,
			Func<bool>? enabled = null, string? badge = null)
		{
			this.icon = icon;
			this.tooltip = tooltip;
			this.selected = selected ?? (() => false);
			this.enabled = enabled ?? (() => true);
			this.badge = badge;
		}

		protected override void DrawSelf(SpriteBatch spriteBatch)
		{
			Rectangle bounds = GetDimensions().ToRectangle();
			bool active = selected(), available = enabled();
			Color background = active ? new Color(21, 77, 91) : new Color(40, 54, 91);
			Color border = active ? new Color(56, 230, 226) : IsMouseHovering ? new Color(140, 176, 213) : new Color(67, 88, 126);
			if (!available) { background *= 0.6f; border *= 0.6f; }
			DrawBox(spriteBatch, bounds, background, border);
			Texture2D texture = ModContent.Request<Texture2D>("customskin/Assets/UI/Icons/" + icon).Value;
			int size = Math.Max(10, Math.Min(IconSize, Math.Min(bounds.Width, bounds.Height) - 10));
			spriteBatch.Draw(texture, new Rectangle(bounds.Center.X - size / 2, bounds.Center.Y - size / 2, size, size),
				available ? Color.White : Color.Gray);
			if (badge != null)
				Utils.DrawBorderString(spriteBatch, badge, new Vector2(bounds.Right - 3, bounds.Bottom - 15), Color.White, 0.55f, 1f);
			if (IsMouseHovering) SkinTooltipState.ShowTooltip(tooltip());
		}

		internal static void DrawBox(SpriteBatch batch, Rectangle bounds, Color fill, Color border)
		{
			Texture2D pixel = TextureAssets.MagicPixel.Value;
			batch.Draw(pixel, bounds, fill);
			batch.Draw(pixel, new Rectangle(bounds.X, bounds.Y, bounds.Width, 1), border);
			batch.Draw(pixel, new Rectangle(bounds.X, bounds.Bottom - 1, bounds.Width, 1), border);
			batch.Draw(pixel, new Rectangle(bounds.X, bounds.Y, 1, bounds.Height), border);
			batch.Draw(pixel, new Rectangle(bounds.Right - 1, bounds.Y, 1, bounds.Height), border);
		}

		internal static void DrawWindowTitle(SpriteBatch batch, Rectangle bounds, string text)
		{
			float available = Math.Max(0, bounds.Width - 34);
			float textWidth = FontAssets.MouseText.Value.MeasureString(text).X;
			float scale = textWidth > 0 ? Math.Min(0.6f, available / textWidth) : 0.6f;
			Utils.DrawBorderString(batch, text, new Vector2(bounds.X + 7, bounds.Y + 5), Color.White, scale);
		}
	}

	internal sealed class SkinEditorSeparator : UIElement
	{
		protected override void DrawSelf(SpriteBatch spriteBatch)
			=> spriteBatch.Draw(TextureAssets.MagicPixel.Value, GetDimensions().ToRectangle(), new Color(78, 107, 149));
	}

	internal sealed class SkinEditorScrollPane : UIElement
	{
		internal UIElement Content { get; }
		internal SkinEditorScrollPane(float contentHeight, float topInset = 0)
		{
			OverflowHidden = true;
			UIList list = new() { Top = new StyleDimension(topInset, 0), Width = new StyleDimension(0, 1), Height = new StyleDimension(-topInset, 1), ListPadding = 0 };
			// UIList owns wheel handling and updates this object's view range itself.
			// Keeping only the scroll state (not a UI child) removes both the visual
			// scrollbar and its former hit strip without disabling wheel scrolling.
			UIScrollbar scrollbar = new();
			Content = new UIElement { Width = new StyleDimension(0, 1), Height = new StyleDimension(contentHeight, 0) };
			Append(list);
			list.SetScrollbar(scrollbar);
			list.Add(Content);
		}

		public override void Update(GameTime gameTime)
		{
			base.Update(gameTime);
			if (IsMouseHovering) PlayerInput.LockVanillaMouseScroll("CustomSkinEditorPanel");
		}
	}

	internal sealed class SkinEditorSplitter : UIElement
	{
		private readonly Action<float> moved;
		private float previousX;
		internal bool Dragging { get; private set; }
		internal SkinEditorSplitter(Action<float> moved) => this.moved = moved;
		public override void LeftMouseDown(UIMouseEvent evt)
		{
			base.LeftMouseDown(evt);
			Dragging = true;
			previousX = SkinEditorInput.Mouse.X;
		}
		public override void Update(GameTime gameTime)
		{
			base.Update(gameTime);
			if (!Main.mouseLeft || !Main.hasFocus) Dragging = false;
			if (!Dragging) return;
			float x = SkinEditorInput.Mouse.X;
			moved(x - previousX);
			previousX = x;
		}
		protected override void DrawSelf(SpriteBatch spriteBatch)
		{
			Rectangle bounds = GetDimensions().ToRectangle();
			spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(bounds.Center.X - 1, bounds.Center.Y - 22, 2, 44),
				Dragging || IsMouseHovering ? new Color(53, 225, 221) : new Color(75, 93, 126));
			if (IsMouseHovering) SkinTooltipState.ShowTooltip(Language.GetTextValue("Mods.customskin.UI.EditorWorkspace.ResizePanels"));
		}
	}

	/// <summary>A document preview with its own input capture, position and zoom.</summary>
	internal sealed class SkinEditorFloatingPreview : UIElement
	{
		private readonly SkinEditorSettings settings;
		private readonly Func<Rectangle> availableBounds;
		private Player? player;
		private Player? upwardPlayer;
		private readonly UIElement bodyViewport;
		private bool stacked;
		private const float StackedGap = 6f;
		private Vector2 lastMouse;
		private Vector2 resizeOrigin;
		private bool dragging, resizing;
		private float appliedScale = -1;
		internal bool Capturing => dragging || resizing;
		internal SkinEditorFloatingPreview(SkinEditorSettings settings, Func<Rectangle> availableBounds)
		{
			this.settings = settings;
			this.availableBounds = availableBounds;
			OverflowHidden = true;
			bodyViewport = new UIElement { Top = new StyleDimension(25, 0), Width = new StyleDimension(0, 1), Height = new StyleDimension(-29, 1), OverflowHidden = true, IgnoresMouseInteraction = true };
			Append(bodyViewport);
		}
		internal void SetPlayers(Player horizontal, Player upward)
		{
			player = horizontal;
			upwardPlayer = upward;
			RebuildCharacter();
		}

		internal void SetStacked(bool value)
		{
			if (stacked == value) return;
			stacked = value;
			RebuildCharacter();
		}

		private void RebuildCharacter()
		{
			bodyViewport.RemoveAllChildren();
			appliedScale = settings.PreviewScale;
			if (player == null || settings.PreviewMinimized) return;
			if (!stacked || upwardPlayer == null)
			{
				AppendCharacter(bodyViewport, player);
				return;
			}
			AddPane(player, 0f, false);
			AddPane(upwardPlayer, 0.5f, true);

			void AddPane(Player model, float fraction, bool aimUp)
			{
				UIElement pane = new()
				{
					Width = new StyleDimension(0, 1), Height = new StyleDimension(-StackedGap / 2, 0.5f),
					Top = new StyleDimension(fraction == 0 ? 0 : StackedGap / 2, fraction),
					OverflowHidden = true, IgnoresMouseInteraction = true
				};
				bodyViewport.Append(pane);
				AppendCharacter(pane, model, aimUp);
			}
		}

		private void AppendCharacter(UIElement pane, Player model, bool aimUp = false)
		{
			UICharacter character = new(model, animated: false, hasBackPanel: false, characterScale: settings.PreviewScale, useAClone: false)
			{ HAlign = 0.5f, VAlign = 0.5f, IgnoresMouseInteraction = true };
			// UICharacter centers the unscaled hitbox, but DrawPlayer scales about
			// the feet. Native 40x56 layers begin at feetY - frameHeight + 4.
			// Compensate from that shared frame center, not a zoom-specific guess,
			// so every pose stays centered as the window or preview scale changes.
			float headroom = aimUp ? Math.Min(24, settings.PreviewScale * 8) : 0;
			character.Top.Set(settings.PreviewScale * (SkinEditorDocument.CellHeight / 2f - 4f) - model.height / 2f + headroom, 0);
			pane.Append(character);
		}
		public override void LeftMouseDown(UIMouseEvent evt)
		{
			base.LeftMouseDown(evt);
			Rectangle bounds = GetDimensions().ToRectangle();
			Vector2 mouse = SkinEditorInput.Mouse;
			lastMouse = mouse;
			if (mouse.Y < bounds.Y + 24)
			{
				if (mouse.X > bounds.Right - 28)
				{
					settings.PreviewMinimized = !settings.PreviewMinimized;
					RebuildCharacter();
				}
				else dragging = true;
			}
			else if (mouse.X >= bounds.Right - 18 && mouse.Y >= bounds.Bottom - 18)
			{
				resizing = true;
				resizeOrigin = new Vector2(Left.Pixels, Top.Pixels);
			}
			UIElement? parent = Parent;
			if (parent != null) { Remove(); parent.Append(this); }
		}
		public override void Update(GameTime gameTime)
		{
			Rectangle area = availableBounds();
			float maximumWidth = Math.Max(1, area.Width), maximumHeight = Math.Max(1, area.Height);
			float width = Math.Clamp(settings.PreviewWidth, Math.Min(140, maximumWidth), maximumWidth);
			// Header (25) + a complete 56px cell at the default 2x zoom + bottom padding.
			float minimumHeight = Math.Min(stacked ? 294 : 144, maximumHeight);
			float targetHeight = stacked ? 29 + (settings.PreviewHeight - 29) * 2 + StackedGap + 32 : settings.PreviewHeight;
			float height = settings.PreviewMinimized ? Math.Min(26, maximumHeight) : Math.Clamp(targetHeight, minimumHeight, maximumHeight);
			Vector2 mouse = SkinEditorInput.Mouse;
			if (!Main.mouseLeft || !Main.hasFocus) dragging = resizing = false;
			if (dragging)
			{
				settings.PreviewX += (mouse.X - lastMouse.X) / Math.Max(1, area.Width - width);
				settings.PreviewY += (mouse.Y - lastMouse.Y) / Math.Max(1, area.Height - height);
			}
			if (resizing)
			{
				width = settings.PreviewWidth = Math.Clamp(width + mouse.X - lastMouse.X, Math.Min(140, maximumWidth), maximumWidth);
				height = Math.Clamp(height + mouse.Y - lastMouse.Y, minimumHeight, maximumHeight);
				settings.PreviewHeight = Math.Max(144, stacked ? 29 + (height - 29 - StackedGap - 32) / 2 : height);
				settings.PreviewX = (resizeOrigin.X - area.X) / Math.Max(1, area.Width - width);
				settings.PreviewY = (resizeOrigin.Y - area.Y) / Math.Max(1, area.Height - height);
			}
			settings.PreviewX = Math.Clamp(settings.PreviewX, 0, 1);
			settings.PreviewY = Math.Clamp(settings.PreviewY, 0, 1);
			Left.Set(area.X + Math.Max(0, area.Width - width) * settings.PreviewX, 0);
			Top.Set(area.Y + Math.Max(0, area.Height - height) * settings.PreviewY, 0);
			Width.Set(width, 0);
			Height.Set(height, 0);
			bodyViewport.Height.Set(settings.PreviewMinimized ? 0 : -29, settings.PreviewMinimized ? 0 : 1);
			if (IsMouseHovering)
			{
				PlayerInput.LockVanillaMouseScroll("CustomSkinEditorPreview");
				int wheel = PlayerInput.ScrollWheelDeltaForUI;
				if (wheel != 0 && !settings.PreviewMinimized)
					settings.AdjustPreviewScale(wheel);
			}
			if (appliedScale != settings.PreviewScale) RebuildCharacter();
			Recalculate();
			lastMouse = mouse;
			base.Update(gameTime);
		}
		protected override void DrawSelf(SpriteBatch spriteBatch)
		{
			Rectangle bounds = GetDimensions().ToRectangle();
			SkinEditorIconButton.DrawBox(spriteBatch, bounds, new Color(17, 26, 49, 250), new Color(79, 132, 164));
			spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(bounds.X + 1, bounds.Y + 1, bounds.Width - 2, 23), new Color(37, 56, 100));
			SkinEditorIconButton.DrawWindowTitle(spriteBatch, bounds, Language.GetTextValue("Mods.customskin.UI.EditorWorkspace.PreviewTitle"));
			Utils.DrawBorderString(spriteBatch, settings.PreviewMinimized ? "+" : "−", new Vector2(bounds.Right - 18, bounds.Y + 4), Color.White, 0.7f);
			if (!settings.PreviewMinimized)
			{
				if (stacked && bounds.Width > 6 && bounds.Height > 35)
				{
					CalculatedStyle viewport = bodyViewport.GetDimensions();
					int middle = (int)(viewport.Y + viewport.Height / 2);
					spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(bounds.X + 4, middle, bounds.Width - 8, 1), new Color(79, 132, 164));
				}
				Utils.DrawBorderString(spriteBatch, "◢", new Vector2(bounds.Right - 14, bounds.Bottom - 16), Color.Silver, 0.6f);
			}
		}
	}
}
