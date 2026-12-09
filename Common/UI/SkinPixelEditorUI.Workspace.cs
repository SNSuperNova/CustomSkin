using System;
using customskin.Common.Skins;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent.UI.Elements;
using Terraria.Localization;
using Terraria.UI;

namespace customskin.Common.UI
{
	internal sealed partial class SkinPixelEditorUI
	{
		private UIPanel workspacePanel = null!;
		private UIElement workspace = null!;
		private UIElement canvasArea = null!;
		private SkinEditorScrollPane railPane = null!;
		private SkinEditorScrollPane colorPane = null!;
		private SkinEditorScrollPane framePane = null!;
		private SkinEditorSplitter leftSplitter = null!;
		private SkinEditorSplitter rightSplitter = null!;
		private SkinEditorFloatingPreview floatingPreview = null!;
		private SkinEditorPartWindow floatingParts = null!;
		private UIElement shapeOptions = null!;
		private UIText currentToolText = null!;
		private UIText shortcutHints = null!;
		private UITextPanel<string> shapeOutline = null!;
		private UITextPanel<string> shapeFill = null!;
		private UIElement referenceBody = null!;
		private (float Width, float Height, float Left, float Right) lastLayout;

		private void InitializeWorkspace()
		{
			workspacePanel = new UIPanel
			{
				HAlign = 0.5f, VAlign = 0.5f,
				Width = new StyleDimension(-16, 1), Height = new StyleDimension(-16, 1),
				BackgroundColor = new Color(22, 31, 57, 250), BorderColor = new Color(70, 105, 150)
			};
			workspacePanel.SetPadding(8);
			Append(workspacePanel);
			UIElement header = new() { Width = new StyleDimension(0, 1), Height = new StyleDimension(38, 0) };
			workspacePanel.Append(header);
			header.Append(new UIText("CustomSkin", 0.86f) { Top = new StyleDimension(7, 0) });
			projectNameInput = new SkinEditorTextInput(Language.GetTextValue("Mods.customskin.UI.EditorProjectNameHint"), 80)
			{ Left = new StyleDimension(132, 0), Width = new StyleDimension(-136, 0.52f), Height = new StyleDimension(32, 0) };
			projectNameInput.SetText(project.DisplayName);
			projectNameInput.Submitted += RenameProject;
			projectNameInput.Cancelled += () => projectNameInput.SetText(project.DisplayName);
			header.Append(projectNameInput);
			currentToolText = new UIText("", 0.65f) { Left = new StyleDimension(8, 0.52f), Top = new StyleDimension(8, 0) };
			header.Append(currentToolText);
			shapeOptions = new UIElement { Width = new StyleDimension(0, 1), Height = new StyleDimension(36, 0) };
			shapeOutline = StyledPercentButton(WorkspaceText("Outline"), 0, 0.5f, 0, !settings.ShapeFilled);
			shapeOutline.OnLeftClick += (_, _) => { settings.ShapeFilled = false; RefreshWorkspaceOptions(); };
			shapeFill = StyledPercentButton(WorkspaceText("Solid"), 0.5f, 0.5f, 0, settings.ShapeFilled);
			shapeFill.OnLeftClick += (_, _) => { settings.ShapeFilled = true; RefreshWorkspaceOptions(); };
			shapeOptions.Append(shapeOutline); shapeOptions.Append(shapeFill);

			workspace = new UIElement { Top = new StyleDimension(42, 0), Width = new StyleDimension(0, 1), Height = new StyleDimension(-112, 1) };
			workspacePanel.Append(workspace);
			railPane = new SkinEditorScrollPane(574); workspace.Append(railPane);
			toolHost = railPane.Content;
			colorPane = new SkinEditorScrollPane(settings.ReferenceExpanded ? 1050 : 575, topInset: 40); workspace.Append(colorPane);
			colorPane.Append(shapeOptions);
			BuildColorsPanel();
			canvasArea = new UIElement { OverflowHidden = true }; workspace.Append(canvasArea);
			canvasControlHost = new UIElement { Width = new StyleDimension(0, 1), Height = new StyleDimension(36, 0) };
			canvasArea.Append(canvasControlHost);
			UIElement viewport = new() { Top = new StyleDimension(40, 0), Width = new StyleDimension(0, 1), Height = new StyleDimension(-40, 1), OverflowHidden = true };
			canvasArea.Append(viewport);
			canvas = new SkinEditorCanvas(document, settings, () => activePart, () => Pose, () => referenceImage,
				() => settings.GetReferenceFrame(settings.PoseIndex), OnCanvasChanged, PickColor, OnSelectionStateChanged)
			{ Width = new StyleDimension(0, 1), Height = new StyleDimension(0, 1) };
			viewport.Append(canvas);
			BuildActionPreview(canvasArea);
			floatingParts = new SkinEditorPartWindow(settings, () =>
			{
				var bounds = canvas.GetDimensions(); var parent = canvasArea.GetInnerDimensions();
				return new Rectangle((int)(bounds.X - parent.X), (int)(bounds.Y - parent.Y), (int)bounds.Width, (int)bounds.Height);
			}, () => activePart, SelectPart, PartName);
			canvasArea.Append(floatingParts);
			canvas.InputBlocked = () => projectNameInput.Focused || leftSplitter.Dragging || rightSplitter.Dragging ||
				floatingPreview.Capturing || SkinEditorInput.Hit(floatingPreview) || floatingParts.Capturing || SkinEditorInput.Hit(floatingParts);

			framePane = new SkinEditorScrollPane(FrameActionsHeight); workspace.Append(framePane);
			UIElement right = framePane.Content;
			AddHeading(right, WorkspaceText("Actions"), 0, 0, 0.48f);
			AddHeading(right, WorkspaceText("Frames"), 0.52f, 0, 0.48f);
			animationGroupHost = new UIElement { Top = new StyleDimension(28, 0), Width = new StyleDimension(-4, 0.48f), Height = new StyleDimension(408, 0) };
			frameHost = new UIElement { Left = new StyleDimension(0, 0.52f), Top = new StyleDimension(28, 0), Width = new StyleDimension(-4, 0.48f), Height = new StyleDimension(408, 0) };
			right.Append(animationGroupHost); right.Append(frameHost);
			slotText = Label(0, 0, 0.55f); // Long atlas diagnostics live in hover text, not in the layout.
			copyPreviousButton = PercentButton(UiText("EditorCopyPrevious"), 0, 1, 440);
			copyPreviousButton.OnLeftClick += (_, _) => CopyToAdjacentFrame(-1); right.Append(copyPreviousButton);
			copyNextButton = PercentButton(UiText("EditorCopyNext"), 0, 1, 478);
			copyNextButton.OnLeftClick += (_, _) => CopyToAdjacentFrame(1); right.Append(copyNextButton);
			UITextPanel<string> import = PercentButton(WorkspaceText("ImportSequence"), 0, 1, 516);
			import.OnLeftClick += (_, _) => ImportAnimationSequence();
			right.Append(import);
			gripResetButton = PercentButton(UiText("ResetCurrentGrip"), 0, 1, 554);
			gripResetButton.OnLeftClick += (_, _) =>
			{
				if (!canvas.CanCalibrateGrip) return;
				EndStroke();
				if (!document.SetGrip(SkinWeaponGrip.PreviewFrame(Pose), 0, 0)) return;
				pendingDiscard = false;
				RefreshLabels();
			};

			leftSplitter = new SkinEditorSplitter(delta => { settings.ColorPanelWidth = Math.Clamp(settings.ColorPanelWidth + delta, 140, 360); LayoutWorkspace(true); });
			rightSplitter = new SkinEditorSplitter(delta => { settings.FramePanelWidth = Math.Clamp(settings.FramePanelWidth - delta, 180, 380); LayoutWorkspace(true); });
			workspace.Append(leftSplitter); workspace.Append(rightSplitter);
			shortcutHints = new UIText(WorkspaceText("Shortcuts"), 0.78f)
			{ Width = new StyleDimension(0, 1), IsWrapped = true, WrappedTextBottomPadding = 4, TextOriginX = 0, PaddingTop = 4 };
			workspacePanel.Append(shortcutHints);
			statusText = new UIText("", 0.61f)
			{ Top = new StyleDimension(-24, 1), Width = new StyleDimension(0, 1), Height = new StyleDimension(24, 0), IsWrapped = true,
				WrappedTextBottomPadding = 4, TextOriginX = 0, PaddingTop = 4 };
			workspacePanel.Append(statusText);
			BuildToolButtons(); BuildAnimationGroupButtons(); BuildFrameButtons(); BuildPartButtons(); BuildCanvasControlButtons();
			ReloadReference(false); RefreshLabels();
			Recalculate(); LayoutWorkspace(true);
		}

		private const int FrameActionsHeight = 560;
		private const int FrameActionsWithResetHeight = 598;
		private UITextPanel<string> gripResetButton = null!;

		private void RefreshGripResetButton()
		{
			bool visible = canvas.CanCalibrateGrip;
			if ((gripResetButton.Parent != null) == visible) return;
			if (visible) framePane.Content.Append(gripResetButton);
			else gripResetButton.Remove();
			framePane.Content.Height.Set(visible ? FrameActionsWithResetHeight : FrameActionsHeight, 0);
			framePane.Recalculate();
		}

		private void BuildColorsPanel()
		{
			UIElement host = colorPane.Content;
			AddHeading(host, WorkspaceText("CommonColors"), 0, 0, 1);
			paletteHost = new UIElement { Top = new StyleDimension(28, 0), Width = new StyleDimension(0, 1), Height = new StyleDimension(70, 0) };
			host.Append(paletteHost); BuildPaletteButtons();
			colorText = Label(0, 100, 0.59f, 36); host.Append(colorText);
			AddHeading(host, WorkspaceText("FixedPalette"), 0, 142, 1);
			host.Append(new SkinEditorColorPalette(() => settings.Color, SetColor)
			{ Top = new StyleDimension(169, 0), Width = new StyleDimension(0, 1), Height = new StyleDimension(126, 0) });
			AddHeading(host, WorkspaceText("FreeColor"), 0, 309, 1);
			host.Append(new SkinEditorFreeColorPicker(() => settings.Color, SetColor)
			{ Top = new StyleDimension(336, 0), Width = new StyleDimension(0, 1), Height = new StyleDimension(168, 0) });
			UITextPanel<string> toggle = PercentButton(WorkspaceText("Reference") + "  ▾", 0, 1, 520);
			toggle.OnLeftClick += (_, _) =>
			{
				settings.ReferenceExpanded = !settings.ReferenceExpanded;
				if (settings.ReferenceExpanded) { if (referenceBody.Parent == null) host.Append(referenceBody); }
				else referenceBody.Remove();
				host.Height.Set(settings.ReferenceExpanded ? 1050 : 575, 0);
				host.Recalculate(); colorPane.Recalculate();
			};
			host.Append(toggle);
			referenceBody = new UIElement { Top = new StyleDimension(560, 0), Width = new StyleDimension(0, 1), Height = new StyleDimension(470, 0) };
			referenceText = Label(0, 0, 0.59f, 68); referenceBody.Append(referenceText);
			BuildReferenceControls(referenceBody, 74);
			if (settings.ReferenceExpanded) host.Append(referenceBody);
		}

		private void LayoutWorkspace(bool force = false)
		{
			if (workspace == null) return;
			CalculatedStyle panel = workspacePanel.GetInnerDimensions();
			float width = Math.Max(0, panel.Width);
			var key = (width, panel.Height, settings.ColorPanelWidth, settings.FramePanelWidth);
			if (!force && key == lastLayout) return;
			// UIText recomputes wrapped MinHeight after seeing its actual parent width.
			// Reserve that measured height instead of letting larger hints overlap the canvas.
			shortcutHints.Recalculate(); statusText.Recalculate();
			float hintHeight = MathF.Ceiling(shortcutHints.MinHeight.Pixels) + 8;
			float statusHeight = Math.Max(24, MathF.Ceiling(statusText.MinHeight.Pixels) + 4);
			shortcutHints.Height.Set(hintHeight, 0);
			shortcutHints.Top.Set(-statusHeight - hintHeight - 4, 1);
			statusText.Height.Set(statusHeight, 0); statusText.Top.Set(-statusHeight, 1);
			workspace.Height.Set(-42 - statusHeight - hintHeight - 10, 1);
			workspace.Recalculate();
			float height = Math.Max(0, workspace.GetInnerDimensions().Height);
			var layout = SkinEditorWorkspaceLayout.Calculate(width, settings.ColorPanelWidth, settings.FramePanelWidth);
			Place(railPane, 0, 0, layout.RailWidth, height);
			Place(colorPane, layout.ColorX, 0, layout.ColorWidth, height);
			Place(leftSplitter, layout.LeftSplitterX, 0, layout.Gap, height);
			Place(canvasArea, layout.CanvasX, 0, layout.CanvasWidth, height);
			Place(rightSplitter, layout.RightSplitterX, 0, layout.Gap, height);
			Place(framePane, layout.FrameX, 0, layout.FrameWidth, height);
			if (width < 720) projectNameInput.Width.Set(Math.Max(60, width - 308), 0);
			else projectNameInput.Width.Set(-136, 0.52f);
			workspacePanel.Recalculate();
			lastLayout = key;
			RefreshWorkspaceOptions();
		}

		private static void Place(UIElement element, float x, float y, float width, float height)
		{ element.Left.Set(x, 0); element.Top.Set(y, 0); element.Width.Set(width, 0); element.Height.Set(height, 0); }

		private static string UiText(string key) => Language.GetTextValue("Mods.customskin.UI." + key);
		private static string WorkspaceText(string key) => UiText("EditorWorkspace." + key);

		private static void AddHeading(UIElement host, string text, float left, float top, float width)
		{
			// Terraria draws normal text slightly above its element, plus an outer shadow.
			// Keep both inside scroll-pane clipping even for the first heading.
			host.Append(new UIText(text, 0.66f) { Left = new StyleDimension(0, left), Top = new StyleDimension(top + 4, 0),
				Width = new StyleDimension(0, width), Height = new StyleDimension(23, 0), TextColor = new Color(151, 206, 223) });
		}

		private SkinEditorIconButton MakeIcon(string name, string hint, float left, float top,
			Func<bool>? selected = null, Func<bool>? enabled = null, string? badge = null)
			=> new(name, () => hint, selected, enabled, badge)
			{ Left = new StyleDimension(left, 0), Top = new StyleDimension(top, 0), Width = new StyleDimension(36, 0), Height = new StyleDimension(34, 0) };

		private void RefreshWorkspaceOptions()
		{
			if (currentToolText == null) return;
			currentToolText.SetText(workspace.GetInnerDimensions().Width < 720 ? "" : ToolName(settings.Tool));
			ApplySelectedButtonStyle(shapeOutline, !settings.ShapeFilled); ApplySelectedButtonStyle(shapeFill, settings.ShapeFilled);
		}
	}
}
