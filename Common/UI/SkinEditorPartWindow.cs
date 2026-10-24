using System;
using System.Collections.Generic;
using customskin.Common.Skins;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.GameInput;
using Terraria.Localization;
using Terraria.ModLoader.UI;
using Terraria.UI;

namespace customskin.Common.UI
{
	/// <summary>Screen-space anatomy map over the existing seven authoring layers.</summary>
	internal sealed class SkinEditorPartWindow : UIElement
	{
		private readonly SkinEditorSettings settings;
		private readonly Func<Rectangle> availableBounds;
		private readonly Func<SkinEditorPart> selectedPart;
		private readonly Action<SkinEditorPart> selectPart;
		private readonly Func<SkinEditorPart, string> partName;
		private readonly UIElement grid = new() { Top = new StyleDimension(29, 0), Width = new StyleDimension(0, 1), Height = new StyleDimension(-37, 1), OverflowHidden = true };
		private readonly List<(SkinEditorPartCell Cell, SkinEditorIconButton Button)> buttons = new();
		private bool? displayedMirror;
		private Vector2 lastMouse, resizeOrigin;
		private bool dragging, resizing;
		internal bool Capturing => dragging || resizing;

		internal SkinEditorPartWindow(SkinEditorSettings settings, Func<Rectangle> availableBounds,
			Func<SkinEditorPart> selectedPart, Action<SkinEditorPart> selectPart, Func<SkinEditorPart, string> partName)
		{
			this.settings = settings; this.availableBounds = availableBounds;
			this.selectedPart = selectedPart; this.selectPart = selectPart; this.partName = partName;
			OverflowHidden = true;
			Append(grid);
			SyncLayout();
		}

		internal void SyncLayout()
		{
			if (displayedMirror == settings.MirrorPreview) return;
			grid.RemoveAllChildren(); buttons.Clear();
			foreach (SkinEditorPartCell cell in SkinEditorPartLayout.GetCells(settings.MirrorPreview))
			{
				SkinEditorIconButton button = new(cell.Icon,
					() => PartTooltip(cell), () => selectedPart() == cell.Part) { IconSize = 36 };
				button.OnLeftClick += (_, _) => selectPart(cell.Part);
				grid.Append(button); buttons.Add((cell, button));
			}
			displayedMirror = settings.MirrorPreview;
		}

		private string PartTooltip(SkinEditorPartCell cell)
		{
			string key = (cell.Row, cell.Column) switch
			{
				(0, _) => "EditorParts.Head", (3, _) => "EditorParts.Legs",
				(1, 0) => "EditorWorkspace.LeftShoulder", (1, 2) => "EditorWorkspace.RightShoulder",
				(2, 0) => "EditorWorkspace.LeftHand", (2, 2) => "EditorWorkspace.RightHand",
				_ => "EditorWorkspace.Body"
			};
			string label = Language.GetTextValue("Mods.customskin.UI." + key);
			string layer = partName(cell.Part);
			return label == layer ? label : label + " · " + layer;
		}

		public override void LeftMouseDown(UIMouseEvent evt)
		{
			base.LeftMouseDown(evt);
			Vector2 mouse = SkinEditorInput.Mouse;
			Rectangle bounds = GetDimensions().ToRectangle();
			lastMouse = mouse;
			if (mouse.Y < bounds.Y + 25)
			{
				if (mouse.X > bounds.Right - 28) settings.PartWindowMinimized = !settings.PartWindowMinimized;
				else dragging = true;
			}
			else if (mouse.X >= bounds.Right - 18 && mouse.Y >= bounds.Bottom - 18)
			{
				resizing = true; resizeOrigin = new Vector2(Left.Pixels, Top.Pixels);
			}
			UIElement? parent = Parent;
			if (parent != null) { Remove(); parent.Append(this); }
		}

		public override void Update(GameTime gameTime)
		{
			SyncLayout();
			Rectangle area = availableBounds();
			float maxWidth = Math.Max(1, area.Width), maxHeight = Math.Max(1, area.Height);
			float width = Math.Clamp(settings.PartWindowWidth, Math.Min(168, maxWidth), maxWidth);
			float height = settings.PartWindowMinimized ? Math.Min(26, maxHeight) : Math.Clamp(settings.PartWindowHeight, Math.Min(222, maxHeight), maxHeight);
			Vector2 mouse = SkinEditorInput.Mouse;
			if (!Main.mouseLeft || !Main.hasFocus) dragging = resizing = false;
			if (dragging)
			{
				settings.PartWindowX += (mouse.X - lastMouse.X) / Math.Max(1, area.Width - width);
				settings.PartWindowY += (mouse.Y - lastMouse.Y) / Math.Max(1, area.Height - height);
			}
			if (resizing)
			{
				width = settings.PartWindowWidth = Math.Clamp(width + mouse.X - lastMouse.X, Math.Min(168, maxWidth), maxWidth);
				height = settings.PartWindowHeight = Math.Clamp(height + mouse.Y - lastMouse.Y, Math.Min(222, maxHeight), maxHeight);
				settings.PartWindowX = (resizeOrigin.X - area.X) / Math.Max(1, area.Width - width);
				settings.PartWindowY = (resizeOrigin.Y - area.Y) / Math.Max(1, area.Height - height);
			}
			settings.PartWindowX = Math.Clamp(settings.PartWindowX, 0, 1);
			settings.PartWindowY = Math.Clamp(settings.PartWindowY, 0, 1);
			Left.Set(area.X + Math.Max(0, area.Width - width) * settings.PartWindowX, 0);
			Top.Set(area.Y + Math.Max(0, area.Height - height) * settings.PartWindowY, 0);
			Width.Set(width, 0); Height.Set(height, 0);
			grid.Height.Set(settings.PartWindowMinimized ? 0 : -37, settings.PartWindowMinimized ? 0 : 1);
			float gridHeight = Math.Max(0, height - 37);
			const float gap = 6;
			float size = Math.Max(1, Math.Min(50, Math.Min((width - 24 - gap * 2) / 3, (gridHeight - gap * 3) / 4)));
			float originX = Math.Max(0, (width - (size * 3 + gap * 2)) * 0.5f);
			float originY = Math.Max(0, (gridHeight - (size * 4 + gap * 3)) * 0.5f);
			foreach (var item in buttons)
			{
				item.Button.Left.Set(originX + (size + gap) * item.Cell.Column, 0);
				item.Button.Top.Set(originY + (size + gap) * item.Cell.Row, 0);
				item.Button.Width.Set(size, 0); item.Button.Height.Set(size, 0);
			}
			Recalculate(); lastMouse = mouse;
			if (IsMouseHovering) PlayerInput.LockVanillaMouseScroll("CustomSkinEditorParts");
			base.Update(gameTime);
		}

		protected override void DrawSelf(SpriteBatch spriteBatch)
		{
			Rectangle bounds = GetDimensions().ToRectangle();
			SkinEditorIconButton.DrawBox(spriteBatch, bounds, new Color(17, 26, 49, 250), new Color(79, 132, 164));
			spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(bounds.X + 1, bounds.Y + 1, Math.Max(1, bounds.Width - 2), Math.Min(23, bounds.Height)), new Color(37, 56, 100));
			SkinEditorIconButton.DrawWindowTitle(spriteBatch, bounds, Language.GetTextValue("Mods.customskin.UI.EditorWorkspace.PartsTitle"));
			Utils.DrawBorderString(spriteBatch, settings.PartWindowMinimized ? "+" : "−", new Vector2(bounds.Right - 18, bounds.Y + 4), Color.White, 0.7f);
			if (settings.PartWindowMinimized) return;
			Utils.DrawBorderString(spriteBatch, "◢", new Vector2(bounds.Right - 14, bounds.Bottom - 16), Color.Silver, 0.6f);
			if (IsMouseHovering && SkinEditorInput.Mouse.Y < bounds.Y + 25)
				UICommon.TooltipMouseText(Language.GetTextValue("Mods.customskin.UI.EditorWorkspace.WindowHint"));
		}
	}
}
