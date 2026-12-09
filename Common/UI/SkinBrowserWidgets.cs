using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using customskin.Common.Skins;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.GameContent.UI.Elements;
using Terraria.ModLoader;
using Terraria.UI;

namespace customskin.Common.UI
{
	internal sealed class SkinBrowserIconButton : UIElement
	{
		private readonly string icon;
		private readonly Func<string> hint;
		private readonly Action click;
		private readonly Func<bool> selected, enabled;
		private readonly bool danger;
		internal SkinBrowserIconButton(string icon, Func<string> hint, Action click,
			Func<bool>? selected = null, Func<bool>? enabled = null, bool danger = false)
		{
			this.icon = icon; this.hint = hint; this.click = click;
			this.selected = selected ?? (() => false); this.enabled = enabled ?? (() => true); this.danger = danger;
			Width.Set(36, 0); Height.Set(36, 0);
		}
		public override void LeftClick(UIMouseEvent evt)
		{
			base.LeftClick(evt);
			if (enabled()) click();
		}
		protected override void DrawSelf(SpriteBatch spriteBatch)
		{
			Rectangle bounds = GetDimensions().ToRectangle();
			if (bounds.Width < 1 || bounds.Height < 1) return;
			bool active = selected(), available = enabled();
			Color fill = active ? new Color(23, 66, 79) : IsMouseHovering ? new Color(53, 74, 111) : new Color(40, 56, 89);
			Color border = active ? new Color(88, 220, 213) : IsMouseHovering ? new Color(134, 163, 198) : new Color(69, 90, 125);
			if (danger) fill = IsMouseHovering ? new Color(102, 48, 61) : new Color(67, 43, 60);
			if (!available) { fill *= 0.55f; border *= 0.55f; }
			SkinEditorIconButton.DrawBox(spriteBatch, bounds, fill, border);
			Texture2D texture = ModContent.Request<Texture2D>("customskin/Assets/UI/Icons/" + icon).Value;
			int size = Math.Max(1, Math.Min(23, Math.Min(bounds.Width, bounds.Height) - 10));
			spriteBatch.Draw(texture, new Rectangle(bounds.Center.X - size / 2, bounds.Center.Y - size / 2, size, size),
				!available ? Color.Gray : danger ? new Color(245, 158, 168) : Color.White);
			if (IsMouseHovering) SkinTooltipState.ShowTooltip(hint());
		}
	}

	internal sealed class SkinBrowserLabel : UIElement
	{
		private string text;
		private float cachedWidth = -1, cachedScale = -1, cachedHeight = -1;
		private int cachedLimit = -1;
		private bool truncated;
		private string? cachedSource;
		private readonly List<string> lines = new();
		internal float Scale { get; set; }
		internal Color TextColor { get; set; } = Color.White;
		internal float TextAlignment { get; set; }
		internal int MaxLines { get; set; } = 1;
		internal bool ShowTooltip { get; set; } = true;
		internal SkinBrowserLabel(string text = "", float scale = 0.75f)
		{
			this.text = text; Scale = scale; Height.Set(28, 0); Width.Set(0, 1);
		}
		internal void SetText(string value) { text = value ?? string.Empty; }
		internal string Text => text;
		protected override void DrawSelf(SpriteBatch spriteBatch)
		{
			var bounds = GetDimensions();
			if (bounds.Width < 1 || bounds.Height < 1) return;
			float width = Math.Max(0, bounds.Width - 4), scale = Math.Max(0.1f, Scale);
			int limit = Math.Max(1, Math.Min(MaxLines, (int)MathF.Floor(Math.Max(0, bounds.Height - 4) / (30 * scale))));
			if (cachedSource != text || cachedWidth != width || cachedScale != scale || cachedHeight != bounds.Height || cachedLimit != limit)
			{
				cachedSource = text; cachedWidth = width; cachedScale = scale; cachedHeight = bounds.Height; cachedLimit = limit; truncated = false; lines.Clear();
				if (limit <= 1)
				{
					string line = text.Replace('\n', ' '); lines.Add(Fit(line, width, scale)); truncated = lines[0] != line;
				}
				else
				{
					string current = "";
					TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(text.Replace("\r", ""));
					while (elements.MoveNext())
					{
						string character = elements.GetTextElement();
						if (character == "\n" || (current.Length > 0 && Measure(current + character, scale) > width))
						{
							lines.Add(current.TrimEnd()); current = "";
							if (lines.Count >= limit) { truncated = true; break; }
							if (character == "\n") continue;
						}
						current += character;
					}
					if (lines.Count < limit && current.Length > 0) lines.Add(current.TrimEnd());
					if (lines.Count == 0) lines.Add("");
					if (truncated) lines[^1] = Fit(lines[^1] + "…", width, scale);
				}
			}
			float y = bounds.Y + 4, lineHeight = 30 * scale;
			foreach (string line in lines)
			{
				if (y + lineHeight > bounds.Y + bounds.Height + 1) break;
				float x = bounds.X + 2 + Math.Max(0, width - Measure(line, scale)) * TextAlignment;
				Utils.DrawBorderString(spriteBatch, line, new Vector2(x, y), TextColor, scale);
				y += lineHeight;
			}
			if (ShowTooltip && IsMouseHovering && truncated)
				SkinTooltipState.ShowTooltip(text);
		}
		internal static float Measure(string value, float scale) => FontAssets.MouseText.Value.MeasureString(value).X * scale;
		internal static string Fit(string value, float width, float scale)
		{
			if (Measure(value, scale) <= width) return value;
			if (Measure("…", scale) > width) return string.Empty;
			int length = value.Length;
			while (length > 0 && Measure(value[..length] + "…", scale) > width)
			{
				length--;
				if (length > 0 && char.IsHighSurrogate(value[length - 1])) length--;
			}
			return value[..length].TrimEnd() + "…";
		}
	}

	internal sealed class SkinBrowserCharacter : UIElement
	{
		private readonly Player player;
		private readonly float preferredScale;
		private readonly SkinCanvasProfile layout;
		private float appliedScale = -1;
		private UICharacter? character;
		internal SkinBrowserCharacter(Player player, float scale, SkinCanvasProfile? layout = null)
		{
			this.player = player; preferredScale = Math.Max(0.1f, scale);
			this.layout = layout ?? SkinCanvasProfile.Standard;
			OverflowHidden = true; IgnoresMouseInteraction = true;
			Width.Set(0, 1); Height.Set(0, 1);
		}
		public override void Update(GameTime gameTime)
		{
			var size = GetInnerDimensions();
			float scale = Math.Max(0.1f, Math.Min(preferredScale, Math.Min(Math.Max(0, size.Width - 8) / layout.Width, Math.Max(0, size.Height - 6) / layout.Height)));
			if (scale != appliedScale)
			{
				RemoveAllChildren();
				character = new UICharacter(player, animated: false, hasBackPanel: false, characterScale: scale, useAClone: false)
				{ HAlign = 0.5f, VAlign = 0.5f, IgnoresMouseInteraction = true };
				character.Top.Set(scale * (layout.GroundY - layout.Height / 2f) - player.height / 2f, 0);
				Append(character); appliedScale = scale; Recalculate();
			}
			base.Update(gameTime);
		}
	}

	internal sealed class SkinBrowserRow : UIElement, IDisposable
	{
		private readonly string title, subtitle;
		private readonly Func<bool> selected;
		private readonly Action clicked;
		private readonly bool radio;
		private readonly string? badge;
		private readonly UIElement thumbnail = new() { IgnoresMouseInteraction = true, OverflowHidden = true };
		private readonly UIElement actions = new();
		private readonly List<SkinBrowserIconButton> buttons = new();
		private byte[]? iconBytes;
		private SkinBrowserProjectThumbnail? projectThumbnail;
		private Texture2D? texture;
		private bool ownsTexture, disposed;
		private SkinBrowserRowLayoutResult layout;
		internal SkinBrowserRow(string title, string subtitle, Func<bool> selected, Action clicked, bool radio = false, string? badge = null)
		{
			this.title = title; this.subtitle = subtitle; this.selected = selected; this.clicked = clicked;
			this.radio = radio; this.badge = badge;
			Width.Set(-2, 1); Height.Set(82, 0); Append(thumbnail); Append(actions);
		}
		internal SkinBrowserIconButton AddAction(string icon, Func<string> hint, Action callback, Func<bool>? enabled = null, bool danger = false)
		{
			SkinBrowserIconButton button = new(icon, hint, callback, enabled: enabled, danger: danger);
			actions.Append(button); buttons.Add(button); return button;
		}
		internal void SetThumbnail(Player player, SkinCanvasProfile? layout = null)
		{
			ResetThumbnail(); thumbnail.Append(new SkinBrowserCharacter(player, 0.8f, layout));
		}
		internal void SetProjectThumbnail(Func<NormalizedSkinPackage> load)
		{
			ResetThumbnail();
			projectThumbnail = new SkinBrowserProjectThumbnail(load);
			thumbnail.Append(projectThumbnail);
		}
		internal void SetIcon(byte[] png)
		{
			ResetThumbnail(); iconBytes = png;
		}
		internal void SetIcon(Texture2D value)
		{
			ResetThumbnail(); texture = value; ownsTexture = false;
		}
		public override void Recalculate()
		{
			base.Recalculate();
			layout = SkinBrowserLayout.Row(GetDimensions().Width, buttons.Count, radio);
			Height.Set(layout.Height, 0);
			thumbnail.Left.Set(layout.ThumbnailX, 0); thumbnail.Top.Set(12, 0); thumbnail.Width.Set(38, 0); thumbnail.Height.Set(56, 0);
			actions.Left.Set(layout.ActionsX, 0); actions.Top.Set(layout.ActionsY, 0);
			actions.Width.Set(Math.Max(0, GetDimensions().Width - layout.ActionsX), 0); actions.Height.Set(layout.ActionSize, 0);
			for (int index = 0; index < buttons.Count; index++)
			{
				buttons[index].Left.Set(index * (layout.ActionSize + layout.ActionGap), 0);
				buttons[index].Width.Set(layout.ActionSize, 0); buttons[index].Height.Set(layout.ActionSize, 0);
			}
			base.Recalculate();
		}
		public override void LeftClick(UIMouseEvent evt)
		{
			base.LeftClick(evt);
			for (UIElement? target = evt.Target; target != null && target != this; target = target.Parent)
				if (target == actions) return;
			clicked();
		}
		protected override void DrawSelf(SpriteBatch spriteBatch)
		{
			Rectangle bounds = GetDimensions().ToRectangle();
			bool active = selected();
			SkinEditorIconButton.DrawBox(spriteBatch, bounds, active ? new Color(24, 62, 76) : new Color(42, 58, 96),
				active ? new Color(88, 220, 213) : IsMouseHovering ? new Color(115, 143, 178) : new Color(65, 88, 126));
			if (radio) DrawRadio(spriteBatch, new Vector2(bounds.X + layout.RadioX + 8, bounds.Y + 41), active);
			if (texture == null && iconBytes != null && !disposed)
			{
				using MemoryStream stream = new(iconBytes, writable: false);
				texture = Texture2D.FromStream(Main.instance.GraphicsDevice, stream); ownsTexture = true; iconBytes = null;
			}
			if (texture != null && !texture.IsDisposed)
				spriteBatch.Draw(texture, new Rectangle(bounds.X + (int)layout.ThumbnailX, bounds.Y + 20, 38, 38), Color.White);
			float textX = bounds.X + layout.TextX, textWidth = layout.TextWidth;
			float badgeWidth = string.IsNullOrEmpty(badge) ? 0 : SkinBrowserLabel.Measure(badge, 0.54f) + 12;
			bool showBadge = badgeWidth > 0 && textWidth > badgeWidth + 60;
			string name = SkinBrowserLabel.Fit(title, Math.Max(0, textWidth - (showBadge ? badgeWidth + 8 : 0)), 0.78f);
			Utils.DrawBorderString(spriteBatch, name, new Vector2(textX, bounds.Y + 17), Color.White, 0.78f);
			string meta = SkinBrowserLabel.Fit(subtitle, textWidth, 0.62f);
			Utils.DrawBorderString(spriteBatch, meta, new Vector2(textX, bounds.Y + 47), new Color(180, 199, 225), 0.62f);
			if (showBadge)
			{
				float badgeX = textX + Math.Min(textWidth - badgeWidth, SkinBrowserLabel.Measure(name, 0.78f) + 8);
				SkinEditorIconButton.DrawBox(spriteBatch, new Rectangle((int)badgeX, bounds.Y + 15, (int)badgeWidth, 22), new Color(32, 83, 94), new Color(32, 83, 94));
				Utils.DrawBorderString(spriteBatch, badge!, new Vector2(badgeX + 6, bounds.Y + 19), new Color(110, 231, 219), 0.54f);
			}
			if (IsMouseHovering && SkinEditorInput.Mouse.X < bounds.X + layout.ActionsX && (name != title || meta != subtitle))
				SkinTooltipState.ShowTooltip(title + "\n" + subtitle);
		}
		private static void DrawRadio(SpriteBatch batch, Vector2 center, bool active)
		{
			if (!active) return;
			// Use a bounded icon rather than rotating/scaling the MagicPixel atlas.
			Texture2D check = ModContent.Request<Texture2D>("customskin/Assets/UI/Icons/check").Value;
			batch.Draw(check, new Rectangle((int)MathF.Round(center.X) - 9, (int)MathF.Round(center.Y) - 9, 18, 18),
				new Color(95, 228, 220));
		}
		private void DisposeIcon()
		{
			if (ownsTexture && texture != null && !texture.IsDisposed) texture.Dispose();
			texture = null; iconBytes = null; ownsTexture = false;
		}
		private void ResetThumbnail()
		{
			projectThumbnail?.Dispose(); projectThumbnail = null;
			DisposeIcon(); thumbnail.RemoveAllChildren();
		}
		public void Dispose() { disposed = true; ResetThumbnail(); }
	}
}
