using customskin.Common.Players;
using customskin.Common.Skins;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using Terraria;
using Terraria.GameContent.UI.Elements;
using Terraria.ModLoader;
using Terraria.ModLoader.UI;
using Terraria.UI;

namespace customskin.Common.UI
{
	internal sealed class SkinCreatorUI : SkinBrowserUI
	{
		private static string? lastSelectedDirectory;
		private SkinCreatorProject? selectedProject;
		private string? pendingDeleteProjectPath;
		private string CanvasText(string key, params object[] args)
			=> Terraria.Localization.Language.GetTextValue($"Mods.customskin.UI.{key}", args);

		private SkinCreatorSystem Creator => ModContent.GetInstance<SkinCreatorSystem>();
		private SkinRepositorySystem Repository => ModContent.GetInstance<SkinRepositorySystem>();

		public override void OnInitialize()
		{
			InitializeBrowser(SkinBrowserPage.Projects);
			AddHeaderAction("folder-plus", () => Text("NewProject"), ChooseCanvasSize);
			AddHeaderAction("select-copy", () => CanvasText("CreateExpandedCopy"), CreateExpandedCopy,
				enabled: () => selectedProject is { IsValid: true, Layout.IsExpanded: false });
			AddHeaderAction("trash", () => Text("OpenProjectTrash"), OpenProjectTrash);
		}

		public override void OnActivate()
		{
			base.OnActivate();
			RefreshProjects(lastSelectedDirectory);
		}

		public override void OnDeactivate()
		{
			lastSelectedDirectory = selectedProject?.DirectoryPath;
			ModContent.GetInstance<SkinTextureSystem>().ClearCreatorPreview();
			pendingDeleteProjectPath = null;
			base.OnDeactivate();
		}

		private void RefreshProjects(string? preferredDirectory = null)
		{
			string? selectedPath = preferredDirectory ?? selectedProject?.DirectoryPath;
			IReadOnlyList<SkinCreatorProject> projects = Creator.GetProjects();
			selectedProject = projects.FirstOrDefault(project => SameDirectory(project.DirectoryPath, selectedPath))
				?? projects.FirstOrDefault();

			ClearItems();
			SetListHeading(Text("MyProjects"), projects.Count);
			foreach (SkinCreatorProject project in projects)
				ItemList.Add(CreateProjectRow(project));
			if (projects.Count == 0)
			{
				ItemList.Add(new UIText(Text("EmptyProjects"), 0.75f)
				{
					Width = new Terraria.UI.StyleDimension(-12, 1),
					PaddingTop = 4,
					IsWrapped = true,
					TextOriginX = 0
				});
			}
			RefreshDetailsAndPreview();
		}

		private SkinBrowserRow CreateProjectRow(SkinCreatorProject project)
		{
			string state = ProjectState(project);
			string subtitle = string.IsNullOrWhiteSpace(project.Author)
				? state : project.Author + " · " + state;
			SkinBrowserRow row = new(project.DisplayName, subtitle,
				() => SameDirectory(selectedProject?.DirectoryPath, project.DirectoryPath),
				() => SelectProject(project),
				badge: IsSelectedForCharacter(project) ? Text("ProjectApplied") : null);
			if (project.IsValid) row.SetProjectThumbnail(() => Creator.ReadPreviewPackage(project));

			// Each operation captures its own project, not a mutable list selection.
			// Keep all five actions visible; the shared row only reflows at narrow widths.
			row.AddAction("edit", () => Text("EditProject"),
				() => RunProjectAction(project, OpenPixelEditor), () => project.IsValid);
			row.AddAction("use", () => Text("UseProject"),
				() => RunProjectAction(project, RefreshAndUse), () => project.IsValid);
			row.AddAction("export", () => Existing("ExportPackage"),
				() => RunProjectAction(project, ExportPackage), () => project.IsValid);
			row.AddAction("folder", () => Text("OpenProjectDirectory"),
				() => RunProjectAction(project, OpenProjectFolder));
			row.AddAction("trash", () => Existing("DeleteProject"),
				() => RunProjectAction(project, DeleteProject, preserveDeleteConfirmation: true), danger: true);
			return row;
		}

		private static bool SameDirectory(string? first, string? second)
			=> string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

		private bool IsSelectedForCharacter(SkinCreatorProject project)
			=> project.LastImportedHash != null && Repository.SelectedSkin?.Hash == project.LastImportedHash;

		private string ProjectState(SkinCreatorProject project)
			=> Text(!project.IsValid ? "ProjectNeedsRepair" :
				project.LastImportedHash == null ? "ProjectDraft" : "ProjectReady");

		private void SelectProject(SkinCreatorProject project)
		{
			pendingDeleteProjectPath = null;
			selectedProject = project;
			lastSelectedDirectory = project.DirectoryPath;
			RefreshDetailsAndPreview();
			if (!project.IsValid)
				SetProjectFailure(project.ErrorCode, project.ErrorMessage);
		}

		private void RunProjectAction(SkinCreatorProject project, Action action, bool preserveDeleteConfirmation = false)
		{
			bool differentProject = !SameDirectory(selectedProject?.DirectoryPath, project.DirectoryPath);
			if (differentProject || !preserveDeleteConfirmation)
				pendingDeleteProjectPath = null;
			selectedProject = project;
			lastSelectedDirectory = project.DirectoryPath;
			if (differentProject)
				RefreshDetailsAndPreview();
			action();
		}

		private void RefreshDetailsAndPreview()
		{
			PreviewHost.RemoveAllChildren();
			if (selectedProject == null)
			{
				ModContent.GetInstance<SkinTextureSystem>().ClearCreatorPreview();
				SetPreviewText(Text("ProjectPreview"), Text("NoProject"), "", Text("EmptyProjects"));
				return;
			}

			SetPreviewText(Text("ProjectPreview"), selectedProject.DisplayName,
				string.IsNullOrWhiteSpace(selectedProject.Author) ? "" : Text("Author", selectedProject.Author),
				$"{ProjectState(selectedProject)} · {selectedProject.Layout.Width}×{selectedProject.Layout.Height}");
			if (!selectedProject.IsValid || !Main.LocalPlayer.active)
			{
				ModContent.GetInstance<SkinTextureSystem>().ClearCreatorPreview();
				return;
			}

			try
			{
				string previewHash = Creator.LoadPreview(selectedProject);
				Player previewPlayer = Main.LocalPlayer.SerializedClone();
				previewPlayer.dead = false;
				previewPlayer.active = true;
				SkinPlayer previewSkinPlayer = previewPlayer.GetModPlayer<SkinPlayer>();
				previewSkinPlayer.IsManagerPreview = true;
				previewSkinPlayer.IsCreatorPreview = true;
				previewSkinPlayer.ManagerPreviewSkinHash = previewHash;
				SetPlayerPreview(PreviewHost, previewPlayer, layout: selectedProject.Layout);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				SetProjectFailure(exception is SkinPackageException package ? package.ErrorCode : "project.preview", exception.Message);
			}
		}

		private void ChooseCanvasSize()
		{
			ShowTwoChoices(Text("NewProject"),
				CanvasText("NewStandardProject"), () => CreateTemplate(false),
				CanvasText("NewExpandedProject"), () => CreateTemplate(true));
		}

		private void CreateTemplate(bool expanded)
		{
			try
			{
				pendingDeleteProjectPath = null;
				SkinCreatorProject project = Creator.CreateTemplate(expanded);
				RefreshProjects(project.DirectoryPath);
				SetStatus(Text("ProjectCreated", project.DisplayName), Color.LightGreen);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				SetProjectFailure(exception is SkinPackageException package ? package.ErrorCode : "project.create", exception.Message);
			}
		}

		private void CreateExpandedCopy()
		{
			if (selectedProject is { IsValid: true, Layout.IsExpanded: false } source)
				CreateExpandedCopy(source, openEditor: false);
		}

		private void CreateExpandedCopy(SkinCreatorProject source, bool openEditor)
		{
			try
			{
				SkinCreatorProject copy = Creator.CreateExpandedCopy(source);
				if (openEditor)
				{
					selectedProject = copy;
					lastSelectedDirectory = copy.DirectoryPath;
					OpenEditor(copy);
					return;
				}
				RefreshProjects(copy.DirectoryPath);
				SetStatus(Text("ProjectCreated", copy.DisplayName), Color.LightGreen);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				SetProjectFailure(exception is SkinPackageException package ? package.ErrorCode : "project.create", exception.Message);
			}
		}

		private void DeleteProject()
		{
			if (!RequireSelection()) return;
			if (!SameDirectory(pendingDeleteProjectPath, selectedProject!.DirectoryPath))
			{
				pendingDeleteProjectPath = selectedProject.DirectoryPath;
				SetStatus(Existing("ConfirmDeleteProject", selectedProject.DisplayName), Color.OrangeRed);
				return;
			}
			try
			{
				string name = selectedProject.DisplayName;
				string destination = Creator.DeleteProject(selectedProject);
				selectedProject = null;
				pendingDeleteProjectPath = null;
				RefreshProjects();
				SetStatus(Existing("ProjectDeleted", name, destination), Color.LightGreen);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				SetProjectFailure(exception is SkinPackageException package ? package.ErrorCode : "project.delete", exception.Message);
			}
		}

		private void OpenProjectFolder()
		{
			if (!RequireSelection()) return;
			try
			{
				Creator.OpenProjectDirectory(selectedProject!);
				SetStatus(Existing("ProjectFolderOpened", selectedProject!.DirectoryPath), Color.LightGreen);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				SetProjectFailure(exception is SkinPackageException package ? package.ErrorCode : "project.open", exception.Message);
			}
		}

		private void OpenProjectTrash()
		{
			try
			{
				pendingDeleteProjectPath = null;
				Creator.OpenTrashDirectory();
				SetStatus(Text("ProjectTrashOpened", Creator.CreatorTrashPath), Color.LightGreen);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				SetProjectFailure(exception is SkinPackageException package ? package.ErrorCode : "project.trash", exception.Message);
			}
		}

		private void OpenPixelEditor()
		{
			if (!RequireSelection() || selectedProject is not { IsValid: true } project) return;
			if (!project.Layout.IsExpanded && !project.CanvasSizeChosen)
			{
				ShowTwoChoices(CanvasText("UpgradeCanvasPrompt"),
					CanvasText("KeepOriginalCanvas"), () => OpenEditor(project),
					CanvasText("CreateExpandedCopy"), () => CreateExpandedCopy(project, openEditor: true));
				return;
			}
			OpenEditor(project);
		}

		private void OpenEditor(SkinCreatorProject project)
		{
			try
			{
				SkinEditorDocument document = Creator.LoadEditorDocument(project);
				SkinEditorSettings settings = Creator.ReadEditorSettings(project);
				IngameFancyUI.OpenUIState(new SkinPixelEditorUI(project, document, settings));
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				SetProjectFailure(exception is SkinPackageException package ? package.ErrorCode : "editor.open", exception.Message);
			}
		}

		private void RefreshAndUse()
		{
			if (!RequireSelection()) return;
			try
			{
				SkinImportResult result = Creator.RefreshAndUse(selectedProject!);
				if (!result.Success)
				{
					SetProjectFailure(result.ErrorCode, result.ErrorMessage);
					return;
				}
				RefreshProjects(selectedProject!.DirectoryPath);
				SetStatus(Existing("ProjectRefreshed", result.Skin!.Manifest.Name), Color.LightGreen);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				SetProjectFailure(exception is SkinPackageException package ? package.ErrorCode : "project.refresh", exception.Message);
			}
		}

		private void ExportPackage()
		{
			if (!RequireSelection()) return;
			try
			{
				string output = Creator.ExportForSharing(selectedProject!);
				Creator.OpenExportsDirectory();
				SetStatus(Existing("ProjectExported", output), Color.LightGreen);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				SetProjectFailure(exception is SkinPackageException package ? package.ErrorCode : "project.export", exception.Message);
			}
		}

		private bool RequireSelection()
		{
			if (selectedProject != null) return true;
			SetStatus(Existing("NoCreatorProjectSelected"), Color.Orange);
			return false;
		}

		private void SetProjectFailure(string? errorCode, string? errorMessage)
		{
			string code = SkinImportErrorPresentation.SanitizeForDisplay(errorCode ?? "unknown", 80);
			string detail = SkinErrorText.LocalizedDetail(errorCode, errorMessage);
			string hint = Terraria.Localization.Language.GetTextValue(SkinImportErrorPresentation.GetHintKey(errorCode));
			SetStatus(Existing("ProjectFailed", code, detail, hint), Color.OrangeRed);
		}
	}
}
