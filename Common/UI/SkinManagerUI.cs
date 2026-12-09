using customskin.Common.Players;
using customskin.Common.Skins;
using customskin.Config;
using Microsoft.Xna.Framework;
using System;
using Terraria;
using Terraria.GameContent.UI.Elements;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.UI;
using Terraria.Utilities.FileBrowser;

namespace customskin.Common.UI
{
	internal sealed class SkinManagerUI : SkinBrowserUI
	{
		private string? pendingDeleteHash;
		private string? pendingPermanentDeletePath;
		private string? displayedSelection;
		private string displayedUsage = string.Empty;
		private bool showingTrash;

		private SkinRepositorySystem Repository => ModContent.GetInstance<SkinRepositorySystem>();

		public override void OnInitialize()
		{
			InitializeBrowser(SkinBrowserPage.Library);
			AddHeaderAction("import", () => Text("ImportAndUse"), ImportSkin);
			AddHeaderAction("trash", () => showingTrash ? Existing("ViewLibrary") : Text("SkinTrash"),
				ToggleTrash, () => showingTrash);
		}

		public override void OnActivate()
		{
			base.OnActivate();
			RefreshContents();
			SetStatus(Existing("ImportSkinHint"), Color.Silver);
		}

		public override void OnDeactivate()
		{
			base.OnDeactivate();
			pendingDeleteHash = null;
			pendingPermanentDeletePath = null;
			ModContent.GetInstance<SkinTextureSystem>().ClearCharacterPreviews();
		}

		public override void Update(GameTime gameTime)
		{
			base.Update(gameTime);
			if (displayedSelection != Repository.SelectedSkin?.Hash || displayedUsage != SelectionUsage())
				RefreshContents();
		}

		internal void Refresh()
		{
			pendingDeleteHash = null;
			pendingPermanentDeletePath = null;
			RefreshContents();
			SetStatus(Existing("ImportSkinHint"), Color.Silver);
		}

		private string SelectionUsage()
		{
			if (Repository.SelectedSkin == null) return Text("OriginalAppearance");
			CustomSkinClientConfig config = ModContent.GetInstance<CustomSkinClientConfig>();
			if (config.EnableMode == SkinEnableMode.Disabled) return Text("SelectedDisabled");
			if (config.EnableMode == SkinEnableMode.AccessoryOnly && !Main.LocalPlayer.GetModPlayer<SkinPlayer>().CoreAccessoryVisible)
				return Text("NeedsAccessory");
			return Text("Using");
		}

		private void RefreshContents()
		{
			displayedSelection = Repository.SelectedSkin?.Hash;
			displayedUsage = SelectionUsage();
			ClearItems();
			if (showingTrash)
			{
				var trash = Repository.TrashSkins;
				SetListHeading(Text("SkinTrash"), trash.Count);
				foreach (SkinRecord skin in trash) ItemList.Add(CreateTrashRow(skin));
				if (trash.Count == 0) AddEmptyMessage(Existing("EmptyTrash"));
				PreviewHost.RemoveAllChildren();
				SetPreviewText(Text("SkinTrash"), Text("SkinTrash"), string.Empty, Text("TrashPreviewHint"));
				return;
			}

			var skins = Repository.Skins;
			SetListHeading(Text("MySkins"), skins.Count);
			ItemList.Add(new SkinBrowserRow(Text("NoSkin"), Text("OriginalAppearance"),
				() => Repository.SelectedSkin == null, ClearSelection, radio: true));
			foreach (SkinRecord skin in skins) ItemList.Add(CreateSkinRow(skin));
			if (skins.Count == 0) AddEmptyMessage(Text("LibraryEmpty"));
			RefreshPreview();
		}

		private void AddEmptyMessage(string text)
		{
			ItemList.Add(new UIText(text, 0.72f)
			{
				Width = new StyleDimension(-12, 1), IsWrapped = true, TextOriginX = 0,
				PaddingTop = 6, PaddingBottom = 6
			});
		}

		private SkinBrowserRow CreateSkinRow(SkinRecord skin)
		{
			SkinBrowserRow row = new(skin.Manifest.Name, skin.Manifest.Author,
				() => Repository.SelectedSkin?.Hash == skin.Hash, () => SelectSkin(skin), radio: true,
				badge: Repository.SelectedSkin?.Hash == skin.Hash ? displayedUsage : null);
			row.SetThumbnail(CreatePreviewPlayer(skin.Hash), SkinCanvasProfile.FromId(skin.Manifest.Profile));
			row.AddAction("info", () => Text("Details"), () => ShowSkinDetails(skin));
			row.AddAction("trash", () => pendingDeleteHash == skin.Hash
				? Existing("ConfirmDelete", skin.Manifest.Name) : Text("MoveToTrash"), () => DeleteSkin(skin), danger: true);
			return row;
		}

		private SkinBrowserRow CreateTrashRow(SkinRecord skin)
		{
			SkinBrowserRow row = new(skin.Manifest.Name, skin.Manifest.Author, () => false, () => ShowSkinDetails(skin));
			row.AddAction("restore", () => Existing("Restore"), () => RestoreTrashSkin(skin));
			row.AddAction("trash", () => pendingPermanentDeletePath == skin.DirectoryPath
				? Existing("ConfirmPermanentDelete", skin.Manifest.Name) : Existing("PermanentDelete"),
				() => PermanentlyDeleteTrashSkin(skin), danger: true);
			return row;
		}

		private Player CreatePreviewPlayer(string? hash)
		{
			Player player = Main.LocalPlayer.SerializedClone();
			player.dead = false; player.active = true;
			SkinPlayer preview = player.GetModPlayer<SkinPlayer>();
			preview.IsManagerPreview = true;
			preview.IsCreatorPreview = false;
			preview.IsEditorActionPreview = false;
			preview.IsVanillaAnimationPreview = false;
			preview.ManagerPreviewSkinHash = hash;
			return player;
		}

		private void RefreshPreview()
		{
			PreviewHost.RemoveAllChildren();
			SkinRecord? selected = Repository.SelectedSkin;
			if (selected == null)
				SetPreviewText(Text("OriginalAppearance"), Text("NoSkin"), string.Empty, Text("SavedPerCharacter"));
			else
				SetPreviewText(displayedUsage, selected.Manifest.Name, Text("Author", selected.Manifest.Author), Text("SavedPerCharacter"));
			if (Main.LocalPlayer.active) SetPlayerPreview(PreviewHost, CreatePreviewPlayer(selected?.Hash),
				layout: selected == null ? SkinCanvasProfile.Standard : SkinCanvasProfile.FromId(selected.Manifest.Profile));
		}

		private void ShowSkinDetails(SkinRecord skin)
		{
			pendingDeleteHash = null; pendingPermanentDeletePath = null;
			SkinTextureSystem textures = ModContent.GetInstance<SkinTextureSystem>();
			string details = Text("SkinDetailsBody", skin.Manifest.Name, skin.Manifest.Author, skin.Manifest.Version, skin.ShortHash);
			if (!string.IsNullOrWhiteSpace(skin.Manifest.Description)) details += "\n\n" + skin.Manifest.Description;
			details += "\n\n" + Existing("TextureDiagnostics", textures.LiveTextureCount, textures.CreatedTextureCount, textures.DisposedTextureCount);
			ShowDetails(skin.Manifest.Name, details);
		}

		private void ClearSelection()
		{
			Repository.ClearSelection();
			pendingDeleteHash = null; pendingPermanentDeletePath = null;
			SetStatus(Text("OriginalAppearance"), Color.LightGreen);
			RefreshContents();
		}

		private void SelectSkin(SkinRecord skin)
		{
			try
			{
				Repository.SelectSkin(skin.Hash);
				pendingDeleteHash = null;
				pendingPermanentDeletePath = null;
				SetStatus(Existing("Selected", skin.Manifest.Name), Color.LightGreen);
				RefreshContents();
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				SetStatus(SkinErrorText.FormatOperationFailure(exception), Color.OrangeRed);
			}
		}

		private void DeleteSkin(SkinRecord skin)
		{
			if (pendingDeleteHash != skin.Hash)
			{
				pendingDeleteHash = skin.Hash;
				SetStatus(Existing("ConfirmDelete", skin.Manifest.Name), Color.Orange);
				return;
			}

			try
			{
				Repository.DeleteSkin(skin.Hash);
				pendingDeleteHash = null;
				SetStatus(Existing("Deleted", skin.Manifest.Name), Color.LightGreen);
				RefreshContents();
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				SetStatus(SkinErrorText.FormatOperationFailure(exception), Color.OrangeRed);
			}
		}

		private void ToggleTrash()
		{
			showingTrash = !showingTrash;
			pendingDeleteHash = null; pendingPermanentDeletePath = null;
			CloseDialog();
			SetStatus(showingTrash ? Existing("TrashHint", Repository.TrashPath) : Existing("ImportSkinHint"), Color.Silver);
			RefreshContents();
		}

		private void RestoreTrashSkin(SkinRecord skin)
		{
			try
			{
				Repository.RestoreTrashSkin(skin);
				pendingPermanentDeletePath = null;
				SetStatus(Existing("Restored", skin.Manifest.Name), Color.LightGreen);
				RefreshContents();
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				SetStatus(SkinErrorText.FormatOperationFailure(exception), Color.OrangeRed);
			}
		}

		private void PermanentlyDeleteTrashSkin(SkinRecord skin)
		{
			if (!string.Equals(pendingPermanentDeletePath, skin.DirectoryPath, StringComparison.OrdinalIgnoreCase))
			{
				pendingPermanentDeletePath = skin.DirectoryPath;
				SetStatus(Existing("ConfirmPermanentDelete", skin.Manifest.Name), Color.OrangeRed);
				return;
			}

			try
			{
				Repository.PermanentlyDeleteTrashSkin(skin);
				pendingPermanentDeletePath = null;
				SetStatus(Existing("PermanentlyDeleted", skin.Manifest.Name), Color.LightGreen);
				RefreshContents();
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				SetStatus(SkinErrorText.FormatOperationFailure(exception), Color.OrangeRed);
			}
		}

		private void ImportSkin()
		{
			try
			{
				string selected = FileBrowser.OpenFilePanel(Existing("ImportSkinDialogTitle"), "cskin");
				if (string.IsNullOrWhiteSpace(selected))
					return;

				SkinImportResult result = Repository.ImportPackage(selected);
				if (!result.Success)
				{
					SetImportFailure(result);
					return;
				}

				Repository.SelectSkin(result.Skin!.Hash);
				showingTrash = false;
				SetStatus(Language.GetTextValue(result.WasNew
					? "Mods.customskin.UI.ImportedSkin"
					: "Mods.customskin.UI.ImportedExistingSkin", result.Skin.Manifest.Name), Color.LightGreen);

				pendingDeleteHash = null;
				pendingPermanentDeletePath = null;
				RefreshContents();
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				SetStatus(SkinErrorText.FormatOperationFailure(exception), Color.OrangeRed);
			}
		}

		private void SetImportFailure(SkinImportResult result)
		{
			string code = SkinImportErrorPresentation.SanitizeForDisplay(result.ErrorCode ?? "unknown", 80);
			string file = SkinImportErrorPresentation.SanitizeForDisplay(result.FileName, 120);
			string detail = SkinErrorText.LocalizedDetail(result.ErrorCode, result.ErrorMessage);
			string hint = Language.GetTextValue(SkinImportErrorPresentation.GetHintKey(result.ErrorCode));
			SetStatus(Existing("ImportFailed", file, code, detail, hint), Color.OrangeRed);
		}

	}
}
