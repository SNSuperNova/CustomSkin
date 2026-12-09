using System;
using System.Collections.Generic;
using customskin.Common.Skins;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent.UI.Elements;
using Terraria.GameInput;
using Terraria.Localization;
using Terraria.UI;

namespace customskin.Common.UI
{
	internal enum SkinBrowserPage { Library, Projects }

	/// <summary>Common navigation, preview and list chrome for ready skins and editable projects.</summary>
	internal abstract class SkinBrowserUI : SkinTooltipState
	{
		private UIPanel panel = null!, previewPanel = null!;
		private UIElement header = null!, listArea = null!;
		private SkinBrowserLabel brand = null!, previewState = null!, previewName = null!, previewAuthor = null!, previewDetail = null!;
		private SkinBrowserLabel listTitle = null!, listCount = null!, characterScope = null!, status = null!;
		private SkinBrowserTab libraryTab = null!, projectsTab = null!;
		private SkinEditorSeparator headerLine = null!, footerLine = null!;
		private readonly List<SkinBrowserIconButton> headerButtons = new();
		private UIElement? dialogOverlay;
		private SkinBrowserPage page;
		private (float Width, float Height, int Buttons) lastLayout;
		protected UIList ItemList { get; private set; } = null!;
		protected UIElement PreviewHost { get; private set; } = null!;

		protected void InitializeBrowser(SkinBrowserPage activePage)
		{
			page = activePage;
			panel = new UIPanel { HAlign = 0.5f, VAlign = 0.5f, BackgroundColor = new Color(25, 35, 62, 250), BorderColor = new Color(72, 100, 143), OverflowHidden = true };
			panel.SetPadding(16); Append(panel);
			header = new UIElement { Width = new StyleDimension(0, 1) }; panel.Append(header);
			brand = new SkinBrowserLabel("CustomSkin", 0.88f); header.Append(brand);
			libraryTab = new SkinBrowserTab("library", () => Text("Library"), () => page == SkinBrowserPage.Library,
				() => { if (page != SkinBrowserPage.Library) IngameFancyUI.OpenUIState(new SkinManagerUI()); });
			projectsTab = new SkinBrowserTab("projects", () => Text("Projects"), () => page == SkinBrowserPage.Projects,
				() => { if (page != SkinBrowserPage.Projects) IngameFancyUI.OpenUIState(new SkinCreatorUI()); });
			header.Append(libraryTab); header.Append(projectsTab);
			SkinBrowserIconButton exit = new("exit", () => Text("Close"), IngameFancyUI.Close);
			headerButtons.Add(exit); header.Append(exit);
			headerLine = new SkinEditorSeparator { Width = new StyleDimension(0, 1), Height = new StyleDimension(1, 0) }; panel.Append(headerLine);
			previewPanel = new UIPanel { BackgroundColor = new Color(16, 25, 46, 245), BorderColor = new Color(67, 94, 133), OverflowHidden = true };
			previewPanel.SetPadding(10); panel.Append(previewPanel);
			PreviewHost = new UIElement { OverflowHidden = true, IgnoresMouseInteraction = true }; previewPanel.Append(PreviewHost);
			previewState = new SkinBrowserLabel("", 0.65f) { TextColor = new Color(103, 228, 218), TextAlignment = 0.5f }; previewPanel.Append(previewState);
			previewName = new SkinBrowserLabel("", 0.87f) { MaxLines = 2, TextAlignment = 0.5f }; previewPanel.Append(previewName);
			previewAuthor = new SkinBrowserLabel("", 0.65f) { TextAlignment = 0.5f, TextColor = new Color(181, 201, 228) }; previewPanel.Append(previewAuthor);
			previewDetail = new SkinBrowserLabel("", 0.62f) { TextAlignment = 0.5f, TextColor = new Color(181, 201, 228), MaxLines = 2 }; previewPanel.Append(previewDetail);
			listArea = new UIElement(); panel.Append(listArea);
			listTitle = new SkinBrowserLabel("", 0.78f); listArea.Append(listTitle);
			listCount = new SkinBrowserLabel("", 0.65f) { TextAlignment = 1, TextColor = new Color(181, 201, 228) }; listArea.Append(listCount);
			ItemList = new UIList { ListPadding = 8, OverflowHidden = true };
			ItemList.SetScrollbar(new UIScrollbar()); // Keep wheel state without reserving or drawing a scrollbar.
			listArea.Append(ItemList);
			footerLine = new SkinEditorSeparator { Width = new StyleDimension(0, 1), Height = new StyleDimension(1, 0) }; panel.Append(footerLine);
			characterScope = new SkinBrowserLabel("", 0.65f) { TextColor = new Color(181, 201, 228) }; panel.Append(characterScope);
			status = new SkinBrowserLabel("", 0.65f) { TextColor = new Color(103, 228, 218), MaxLines = 2 }; panel.Append(status);
			Recalculate(); Layout(true);
		}

		protected SkinBrowserIconButton AddHeaderAction(string icon, Func<string> hint, Action callback,
			Func<bool>? selected = null, Func<bool>? enabled = null, bool danger = false)
		{
			SkinBrowserIconButton button = new(icon, hint, callback, selected, enabled, danger);
			headerButtons.Insert(Math.Max(0, headerButtons.Count - 1), button); header.Append(button);
			Layout(true); return button;
		}

		protected void SetListHeading(string title, int count)
		{
			listTitle.SetText(title);
			listCount.SetText(Text(page == SkinBrowserPage.Library ? "SkinCount" : "ProjectCount", count));
		}

		protected void SetPreviewText(string state, string name, string author, string detail)
		{
			previewState.SetText(state); previewName.SetText(name); previewAuthor.SetText(author); previewDetail.SetText(detail);
		}

		protected void SetStatus(string message, Color color) { status.SetText(message); status.TextColor = color; }
		protected static string Text(string key, params object[] args) => Language.GetTextValue("Mods.customskin.UI.Browser." + key, args);
		protected static string Existing(string key, params object[] args) => Language.GetTextValue("Mods.customskin.UI." + key, args);

		protected static void SetPlayerPreview(UIElement host, Player player, float scale = 2.4f, SkinCanvasProfile? layout = null)
		{
			host.RemoveAllChildren(); host.Append(new SkinBrowserCharacter(player, scale, layout)); host.Recalculate();
		}

		protected void ClearItems()
		{
			foreach (UIElement item in ItemList) if (item is IDisposable disposable) disposable.Dispose();
			ItemList.Clear();
		}

		protected void ShowDetails(string title, string body)
		{
			UIPanel dialog = OpenDialog(title, 620, 420, () => Text("CloseDetails"));
			SkinBrowserLabel bodyLabel = new(body, 0.72f) { Top = new StyleDimension(52, 0), Height = new StyleDimension(-56, 1), Width = new StyleDimension(0, 1), MaxLines = 40 }; dialog.Append(bodyLabel);
			dialog.Recalculate();
		}

		protected void ShowTwoChoices(string title, string firstLabel, Action first, string secondLabel, Action second)
		{
			UIPanel dialog = OpenDialog(title, 440, 200, () => Text("Close"), titleLines: 2);
			AddChoice(firstLabel, first, 66);
			AddChoice(secondLabel, second, 112);
			dialog.Recalculate();

			void AddChoice(string label, Action choose, int top)
			{
				SkinEditorTextButton button = new(label, 0.8f)
				{
					Width = new StyleDimension(0, 1), Height = new StyleDimension(40, 0),
					Top = new StyleDimension(top, 0), BackgroundColor = new Color(44, 63, 101)
				};
				button.SetPadding(6);
				button.OnLeftClick += (_, _) => { CloseDialog(); choose(); };
				dialog.Append(button);
			}
		}

		private UIPanel OpenDialog(string title, int maxWidth, int maxHeight, Func<string> closeHint, int titleLines = 1)
		{
			CloseDialog();
			SkinBrowserDimmer overlay = new() { Width = new StyleDimension(0, 1), Height = new StyleDimension(0, 1) };
			UIPanel dialog = new() { HAlign = 0.5f, VAlign = 0.5f, Width = new StyleDimension(-24, 1), MaxWidth = new StyleDimension(maxWidth, 0), Height = new StyleDimension(-24, 1), MaxHeight = new StyleDimension(maxHeight, 0), BackgroundColor = new Color(31, 44, 76, 255), BorderColor = new Color(99, 139, 172), OverflowHidden = true };
			dialog.SetPadding(18); overlay.Append(dialog);
			SkinBrowserLabel titleLabel = new(title, titleLines > 1 ? 0.78f : 0.9f)
			{ Width = new StyleDimension(-42, 1), Height = new StyleDimension(titleLines > 1 ? 60 : 32, 0), MaxLines = titleLines };
			dialog.Append(titleLabel);
			SkinBrowserIconButton close = new("cancel", closeHint, CloseDialog)
			{ Left = new StyleDimension(-34, 1), Width = new StyleDimension(34, 0), Height = new StyleDimension(34, 0) }; dialog.Append(close);
			dialogOverlay = overlay; panel.Append(overlay); panel.Recalculate();
			return dialog;
		}

		protected void CloseDialog() { dialogOverlay?.Remove(); dialogOverlay = null; }
		internal bool BlockInventoryClose()
		{
			if (dialogOverlay == null) return false;
			CloseDialog(); return true;
		}

		public override void OnDeactivate()
		{
			CloseDialog();
			if (ItemList != null) foreach (UIElement item in ItemList) if (item is IDisposable disposable) disposable.Dispose();
			base.OnDeactivate();
		}

		public override void Update(GameTime gameTime)
		{
			Layout(); base.Update(gameTime);
			if (panel.IsMouseHovering) Main.LocalPlayer.mouseInterface = true;
			if (ItemList.IsMouseHovering) PlayerInput.LockVanillaMouseScroll("CustomSkinBrowser");
		}

		private void Layout(bool force = false)
		{
			if (panel == null) return;
			var size = GetInnerDimensions();
			float width = Math.Max(1, Math.Min(1240, size.Width - 24)), height = Math.Max(1, Math.Min(760, size.Height - 24));
			var key = (width, height, headerButtons.Count);
			if (!force && key == lastLayout) return;
			panel.Width.Set(width, 0); panel.Height.Set(height, 0); panel.Recalculate();
			var inner = panel.GetInnerDimensions();
			SkinBrowserLayoutResult layout = SkinBrowserLayout.Calculate(inner.Width, inner.Height);
			Place(header, 0, 0, inner.Width, layout.HeaderHeight);
			Place(headerLine, 0, layout.HeaderHeight, inner.Width, 1);
			float buttonsWidth = headerButtons.Count * 42;
			for (int index = 0; index < headerButtons.Count; index++) Place(headerButtons[index], Math.Max(0, inner.Width - buttonsWidth + index * 42), 0, 36, 36);
			bool twoRows = inner.Width < 820;
			Place(brand, 0, 8, Math.Max(0, twoRows ? inner.Width - buttonsWidth - 10 : 135), 30);
			float tabX = twoRows ? 0 : 145, tabY = twoRows ? 47 : 0;
			float tabWidth = Math.Max(0, Math.Min(170, ((twoRows ? inner.Width : Math.Max(0, inner.Width - buttonsWidth - tabX - 12)) - 8) / 2));
			Place(libraryTab, tabX, tabY, tabWidth, 38); Place(projectsTab, tabX + tabWidth + 8, tabY, tabWidth, 38);
			Place(previewPanel, layout.PreviewX, layout.PreviewY, layout.PreviewWidth, layout.PreviewHeight);
			Place(listArea, layout.ListX, layout.ListY, layout.ListWidth, layout.ListHeight);
			Place(listTitle, 0, 0, Math.Max(0, layout.ListWidth - 85), 30); Place(listCount, Math.Max(0, layout.ListWidth - 85), 0, Math.Min(85, layout.ListWidth), 30);
			Place(ItemList, 0, 36, layout.ListWidth, Math.Max(0, layout.ListHeight - 36));
			previewPanel.Recalculate(); var p = previewPanel.GetInnerDimensions();
			if (layout.Stacked)
			{
				float modelWidth = Math.Min(100, p.Width * 0.3f), textX = Math.Min(p.Width, modelWidth + 10), textWidth = Math.Max(0, p.Width - textX);
				Place(PreviewHost, 0, 0, modelWidth, p.Height);
				Place(previewState, textX, 0, textWidth, 23); Place(previewName, textX, 25, textWidth, 32);
				Place(previewAuthor, textX, 59, textWidth, 24); Place(previewDetail, textX, 84, textWidth, Math.Max(0, p.Height - 84));
				previewState.TextAlignment = previewName.TextAlignment = previewAuthor.TextAlignment = previewDetail.TextAlignment = 0;
			}
			else
			{
				Place(previewState, 0, 0, p.Width, 27);
				Place(PreviewHost, 0, 35, p.Width, Math.Max(0, p.Height - 155));
				Place(previewName, 0, Math.Max(0, p.Height - 110), p.Width, 52);
				Place(previewAuthor, 0, Math.Max(0, p.Height - 57), p.Width, 26);
				Place(previewDetail, 0, Math.Max(0, p.Height - 30), p.Width, 30);
				previewState.TextAlignment = previewName.TextAlignment = previewAuthor.TextAlignment = previewDetail.TextAlignment = 0.5f;
			}
			float footerY = Math.Max(0, inner.Height - layout.FooterHeight);
			Place(footerLine, 0, footerY, inner.Width, 1);
			float scopeWidth = Math.Min(225, inner.Width * 0.35f);
			Place(characterScope, 0, footerY + 14, scopeWidth, Math.Max(0, layout.FooterHeight - 14));
			Place(status, scopeWidth + 16, footerY + 10, Math.Max(0, inner.Width - scopeWidth - 16), Math.Max(0, layout.FooterHeight - 10));
			characterScope.SetText(Text("CharacterScope", Main.LocalPlayer.name));
			panel.Recalculate(); lastLayout = key;
		}

		private static void Place(UIElement element, float x, float y, float width, float height)
		{ element.Left.Set(x, 0); element.Top.Set(y, 0); element.Width.Set(Math.Max(0, width), 0); element.Height.Set(Math.Max(0, height), 0); }
	}

	internal sealed class SkinBrowserTab : UIElement
	{
		private readonly string icon;
		private readonly Func<string> text;
		private readonly Func<bool> selected;
		private readonly Action clicked;
		internal SkinBrowserTab(string icon, Func<string> text, Func<bool> selected, Action clicked)
		{ this.icon = icon; this.text = text; this.selected = selected; this.clicked = clicked; }
		public override void LeftClick(UIMouseEvent evt) { base.LeftClick(evt); clicked(); }
		protected override void DrawSelf(Microsoft.Xna.Framework.Graphics.SpriteBatch spriteBatch)
		{
			Rectangle bounds = GetDimensions().ToRectangle();
			if (bounds.Width < 1 || bounds.Height < 1) return;
			bool active = selected();
			SkinEditorIconButton.DrawBox(spriteBatch, bounds, active ? new Color(22, 67, 79) : IsMouseHovering ? new Color(41, 59, 92) : new Color(25, 35, 62),
				active ? new Color(88, 220, 213) : new Color(39, 55, 85));
			var texture = Terraria.ModLoader.ModContent.Request<Microsoft.Xna.Framework.Graphics.Texture2D>("customskin/Assets/UI/Icons/" + icon).Value;
			spriteBatch.Draw(texture, new Rectangle(bounds.X + 10, bounds.Center.Y - 9, 18, 18), active ? new Color(111, 232, 220) : new Color(185, 202, 228));
			float available = Math.Max(0, bounds.Width - 42);
			string label = SkinBrowserLabel.Fit(text(), available, 0.75f);
			Utils.DrawBorderString(spriteBatch, label, new Vector2(bounds.X + 35, bounds.Y + 10), Color.White, 0.75f);
			if (IsMouseHovering && label != text()) SkinTooltipState.ShowTooltip(text());
		}
	}

	internal sealed class SkinBrowserDimmer : UIElement
	{
		protected override void DrawSelf(Microsoft.Xna.Framework.Graphics.SpriteBatch spriteBatch)
			=> spriteBatch.Draw(Terraria.GameContent.TextureAssets.MagicPixel.Value, GetDimensions().ToRectangle(), new Color(8, 13, 25, 225));
	}
}
