using customskin.Common.Players;
using customskin.Common.Skins;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using System;
using System.Collections.Generic;
using System.Linq;
using Terraria;
using Terraria.GameContent;
using Terraria.GameContent.UI.Elements;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.UI;
using Terraria.UI;
using Terraria.Utilities.FileBrowser;

namespace customskin.Common.UI
{
	internal sealed partial class SkinPixelEditorUI : SkinTooltipState
	{
		private static readonly string[] AnimationStates =
		{
			"idle", "body-action", "jump-air", "ground-move", "weapon-arm", "native-special"
		};
		private readonly SkinCreatorProject project;
		private readonly SkinEditorDocument document;
		private readonly SkinEditorSettings settings;
		private SkinEditorPart activePart;
		private SkinEditorCanvas canvas = null!;
		private UIText slotText = null!;
		private UIText colorText = null!;
		private UIText statusText = null!;
		private SkinEditorTextInput projectNameInput = null!;
		private UIElement animationGroupHost = null!;
		private UIElement frameHost = null!;
		private UIElement canvasControlHost = null!;
		private UIElement toolHost = null!;
		private UIElement paletteHost = null!;
		private UIText referenceText = null!;
		private UITextPanel<string> referenceVisibleButton = null!;
		private UITextPanel<string> referenceOverlayButton = null!;
		private UITextPanel<string> referenceReplaceButton = null!;
		private UITextPanel<string> copyPreviousButton = null!;
		private UITextPanel<string> copyNextButton = null!;
		private SkinReferenceImage? referenceImage;
		private readonly List<SkinEditorColor> recentColors = new();
		private readonly List<SkinEditorColor> commonColors = new();
		private bool pendingDiscard;
		private int referenceMoveRepeatTicks;
		private KeyboardState previousKeys;
		private bool ownsSinglePlayerPause;
		private bool pauseStateBeforeEditor;
		private readonly string editorPreviewKey = $"editor-{Guid.NewGuid():N}";
		private SkinPlayer? actionPreviewSkinPlayer;
		private SkinPlayer? upwardPreviewSkinPlayer;
		private string? previewState;
		private WeaponArmExample previewExample;
		private bool previewDownwardStaff;
		private ulong previewStartedAt;
		private long actionPreviewRevision = -1;

		private SkinCreatorSystem Creator => ModContent.GetInstance<SkinCreatorSystem>();
		private SkinEditorPose Pose => SkinEditorDocument.Poses[settings.PoseIndex];

		public SkinPixelEditorUI(SkinCreatorProject project, SkinEditorDocument document, SkinEditorSettings settings)
		{
			this.project = project;
			this.document = document;
			this.settings = settings;
			// Terraria stores a few composite body pieces twice for character gender.
			// The editor exposes one skin-owned appearance and synchronizes both cells.
			settings.Gender = SkinEditorGender.Male;
			activePart = Enum.IsDefined(settings.Part) ? settings.Part : SkinEditorPart.Head;
			settings.Part = activePart;
			// Start every editor visit focused on the part being edited. The user can
			// still toggle the complete composite preview from the toolbar.
			settings.OnlySelectedPart = true;
			// Keep the common palette stable for this editing session. Reference-image
			// overlay/replacement can alter thousands of pixels and must not displace
			// the author's existing colors merely because the atlas changed.
			commonColors.AddRange(document.ExtractPalette(10).Where(color => color.A > 0));
		}

		public override void OnInitialize() => InitializeWorkspace();

		public override void OnActivate()
		{
			previousKeys = Main.keyState;
			if (!Main.gameMenu && Main.netMode == NetmodeID.SinglePlayer)
			{
				pauseStateBeforeEditor = Main.gamePaused;
				ownsSinglePlayerPause = true;
				Main.gamePaused = true;
			}
		}

		public override void OnDeactivate()
		{
			EndStroke();
			RestoreSinglePlayerPause();
			ModContent.GetInstance<SkinTextureSystem>().ClearEditorPreview();
			try { Creator.WriteEditorSettings(project, settings); }
			catch (Exception exception) when (exception is not OutOfMemoryException) { ModContent.GetInstance<CustomSkinMod>().Logger.Warn($"Could not save editor state: {exception.Message}"); }
		}

		public override void Update(GameTime gameTime)
		{
			if (ownsSinglePlayerPause)
			{
				if (!Main.gameMenu && Main.netMode == NetmodeID.SinglePlayer)
					Main.gamePaused = true;
				else
					RestoreSinglePlayerPause();
			}
			LayoutWorkspace();
			base.Update(gameTime);
			Main.LocalPlayer.mouseInterface = true;
			HandleShortcuts();
			UpdateActionPreview();
		}

		internal bool BlockInventoryClose()
		{
			if (projectNameInput.Focused)
				return true;
			if (canvas.HasShapePreview) { canvas.CancelShape(); return true; }
			if (canvas.HasFloatingSelection)
			{
				CancelFloatingSelection();
				return true;
			}
			if (canvas.GripMode) { canvas.GripMode = false; return true; }
			EndStroke();
			if (!document.IsDirty)
				return false;
			pendingDiscard = false;
			SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorUnsavedCloseBlocked"), Color.OrangeRed);
			return true;
		}

		private void BuildActionPreview(UIElement panel)
		{
			floatingPreview = new SkinEditorFloatingPreview(settings, () =>
			{
				var bounds = canvas.GetDimensions(); var parent = panel.GetInnerDimensions();
				return new Rectangle((int)(bounds.X - parent.X), (int)(bounds.Y - parent.Y), (int)bounds.Width, (int)bounds.Height);
			});
			panel.Append(floatingPreview);
			RefreshActionPreviewTexture();
			Player horizontal = CreatePreviewPlayer(false, out SkinPlayer horizontalSkin);
			Player upward = CreatePreviewPlayer(true, out SkinPlayer upwardSkin);
			actionPreviewSkinPlayer = horizontalSkin;
			upwardPreviewSkinPlayer = upwardSkin;
			floatingPreview.SetPlayers(horizontal, upward);
			UpdateActionPreview();
		}

		private Player CreatePreviewPlayer(bool aimUp, out SkinPlayer skin)
		{
			Player player = Main.LocalPlayer.SerializedClone();
			player.dead = false; player.active = true;
			player.direction = 1; player.gravDir = 1f; player.whoAmI = -1;
			skin = player.GetModPlayer<SkinPlayer>();
			skin.IsManagerPreview = true; skin.IsEditorActionPreview = true;
			skin.EditorPreviewKey = editorPreviewKey;
			skin.EditorPreviewAimUp = aimUp;
			skin.EditorGrip = document.GetGrip;
			return player;
		}

		private void UpdateActionPreview()
		{
			RefreshActionPreviewTexture();
			if (actionPreviewSkinPlayer == null || upwardPreviewSkinPlayer == null) return;
			string state = Pose.State;
			WeaponArmExample example = state == "weapon-arm" ? SkinEditorAnimationGroups.ExampleFor(Pose) : WeaponArmExample.Megashark;
			bool downwardStaff = SkinEditorPreviewMotion.IsDownwardStaffPose(Pose);
			if (previewState != state || previewExample != example || previewDownwardStaff != downwardStaff)
			{
				previewState = state;
				previewExample = example;
				previewDownwardStaff = downwardStaff;
				previewStartedAt = Main.GameUpdateCount;
			}
			UpdateClone(actionPreviewSkinPlayer);
			UpdateClone(upwardPreviewSkinPlayer);
			floatingPreview.SetStacked(state == "weapon-arm");

			void UpdateClone(SkinPlayer skin)
			{
				skin.EditorPreviewState = state;
				skin.EditorWeaponArmExample = example;
				skin.EditorPreviewDownwardStaff = downwardStaff;
				skin.EditorPreviewStartedAt = previewStartedAt;
			}
		}

		private void RefreshActionPreviewTexture()
		{
			if (actionPreviewRevision == document.ContentRevision)
				return;
			ModContent.GetInstance<SkinTextureSystem>().SetEditorPreview(editorPreviewKey,
				document.Layout, document.CopyHeadRgba(), document.CopyBodyRgba(), document.CopyLegsRgba());
			actionPreviewRevision = document.ContentRevision;
		}

		private void RestoreSinglePlayerPause()
		{
			if (!ownsSinglePlayerPause) return;
			Main.gamePaused = pauseStateBeforeEditor;
			ownsSinglePlayerPause = false;
		}

		private void HandleShortcuts()
		{
			KeyboardState keys = Main.keyState;
			if (projectNameInput.Focused)
			{
				referenceMoveRepeatTicks = 0;
				previousKeys = keys;
				return;
			}
			if (canvas.HasShapePreview && Pressed(keys, Keys.Escape)) { canvas.CancelShape(); previousKeys = keys; return; }
			bool control = keys.IsKeyDown(Keys.LeftControl) || keys.IsKeyDown(Keys.RightControl);
			bool shift = keys.IsKeyDown(Keys.LeftShift) || keys.IsKeyDown(Keys.RightShift);
			if (canvas.HasFloatingSelection)
			{
				if (Pressed(keys, Keys.Enter)) CommitFloatingSelection();
				else if (Pressed(keys, Keys.Escape)) CancelFloatingSelection();
				else
				{
					int step = shift ? 5 : 1;
					if (Pressed(keys, Keys.Left)) canvas.MoveFloatingSelection(-step, 0);
					if (Pressed(keys, Keys.Right)) canvas.MoveFloatingSelection(step, 0);
					if (Pressed(keys, Keys.Up)) canvas.MoveFloatingSelection(0, -step);
					if (Pressed(keys, Keys.Down)) canvas.MoveFloatingSelection(0, step);
				}
				previousKeys = keys;
				return;
			}
			if (control && Pressed(keys, Keys.Z)) Undo();
			if (control && Pressed(keys, Keys.Y)) Redo();
			if (control && Pressed(keys, Keys.S)) Save(apply: false);
			if (canvas.GripMode)
			{
				if (Pressed(keys, Keys.Escape)) canvas.GripMode = false;
				else if (!control && canvas.HasGripKeyboardFocus)
				{
					if (Pressed(keys, Keys.Left)) canvas.NudgeGrip(-1, 0);
					if (Pressed(keys, Keys.Right)) canvas.NudgeGrip(1, 0);
					if (Pressed(keys, Keys.Up)) canvas.NudgeGrip(0, -1);
					if (Pressed(keys, Keys.Down)) canvas.NudgeGrip(0, 1);
				}
			}
			if (!control && !canvas.HasGripKeyboardFocus && referenceImage != null)
				HandleReferenceMovement(keys, shift ? 5 : 1);
			else
				referenceMoveRepeatTicks = 0;
			previousKeys = keys;
		}

		private void HandleReferenceMovement(KeyboardState keys, int step)
		{
			Keys? held = keys.IsKeyDown(Keys.Left) ? Keys.Left :
				keys.IsKeyDown(Keys.Right) ? Keys.Right :
				keys.IsKeyDown(Keys.Up) ? Keys.Up :
				keys.IsKeyDown(Keys.Down) ? Keys.Down : null;
			if (held == null)
			{
				referenceMoveRepeatTicks = 0;
				return;
			}

			bool first = Pressed(keys, held.Value);
			bool repeat = referenceMoveRepeatTicks >= 15 && (referenceMoveRepeatTicks - 15) % 3 == 0;
			if (first || repeat)
			{
				switch (held.Value)
				{
					case Keys.Left: MoveReference(-step, 0); break;
					case Keys.Right: MoveReference(step, 0); break;
					case Keys.Up: MoveReference(0, -step); break;
					case Keys.Down: MoveReference(0, step); break;
				}
			}
			referenceMoveRepeatTicks++;
		}

		private bool Pressed(KeyboardState current, Keys key)
			=> current.IsKeyDown(key) && !previousKeys.IsKeyDown(key);

		private IReadOnlyList<(int GlobalIndex, SkinEditorPose Pose)> GetGroupFrames(string state)
			=> SkinEditorDocument.Poses
				.Select((pose, index) => (GlobalIndex: index, Pose: pose))
				.Where(frame => string.Equals(frame.Pose.State, state, StringComparison.Ordinal))
				.ToArray();

		private void BuildAnimationGroupButtons()
		{
			if (animationGroupHost.Children.Any()) return;
			for (int index = 0; index < AnimationStates.Length; index++)
			{
				string state = AnimationStates[index];
				SkinEditorAnimationButton button = new(state, () => Pose.State == state)
				{ Top = new StyleDimension(index * 67, 0), Width = new StyleDimension(0, 1), Height = new StyleDimension(61, 0) };
				button.OnLeftClick += (_, _) => SelectAnimationGroup(state);
				animationGroupHost.Append(button);
			}
			animationGroupHost.Recalculate();
		}

		private void BuildFrameButtons()
		{
			frameHost.RemoveAllChildren();
			var frames = GetGroupFrames(Pose.State);
			bool weaponArms = Pose.State == "weapon-arm";
			bool bodyAction = Pose.State == "body-action";
			bool iconFrames = weaponArms || bodyAction;
			for (int index = 0; index < frames.Count; index++)
			{
				(int globalIndex, SkinEditorPose framePose) = frames[index];
				if (iconFrames)
				{
					int itemType = SkinPlayer.GetEditorPreviewWeaponType(framePose);
					string itemName = Lang.GetItemNameValue(itemType);
					string hint = bodyAction ? $"{PoseName(framePose)} · {itemName}" +
						(SkinEditorPreviewMotion.IsDownwardStaffPose(framePose) ? $" · {UiText("BodyActionDownwardCast")}" : "") :
						Language.GetTextValue("Mods.customskin.UI.WeaponArmFrameExample",
							index + 1, itemName, FrameButtonName(framePose, index),
							UiText(index == 0 ? "WeaponArmHoldExample" : "WeaponArmGuitarExample"));
					AddWeaponFrameButton(itemType, index * 42, (index + 1).ToString(), hint,
						() => settings.PoseIndex == globalIndex, () => SelectFrame(globalIndex));
					continue;
				}
				var button = StyledPercentButton((index + 1).ToString(), 0, 1, index * 30, globalIndex == settings.PoseIndex);
				button.Height.Set(27, 0);
				button.OnLeftClick += (_, _) => SelectFrame(globalIndex);
				if (button is SkinEditorTextButton textButton) textButton.Tooltip = () => PoseName(framePose);
				frameHost.Append(button);
			}
			RefreshGripResetButton();
			int current = frames.ToList().FindIndex(frame => frame.GlobalIndex == settings.PoseIndex);
			ApplyReferenceActionStyle(copyPreviousButton, current > 0);
			ApplyReferenceActionStyle(copyNextButton, current < frames.Count - 1);
			frameHost.Recalculate();
		}

		private void AddWeaponFrameButton(int itemType, int y, string? badge, string hint, Func<bool> selected, Action click)
		{
			SkinEditorWeaponFrameButton button = new(itemType, badge, hint, selected)
			{ Top = new StyleDimension(y, 0), Width = new StyleDimension(-2, 1), Height = new StyleDimension(37, 0) };
			button.OnLeftClick += (_, _) => click();
			frameHost.Append(button);
		}

		private void SelectAnimationGroup(string state)
		{
			if (string.Equals(Pose.State, state, StringComparison.Ordinal))
				return;
			EndStroke();
			canvas.CancelShape();
			settings.PoseIndex = GetGroupFrames(state)[0].GlobalIndex;
			canvas.RestoreGripDefault();
			pendingDiscard = false;
			BuildAnimationGroupButtons();
			BuildFrameButtons();
			RefreshLabels();
		}

		private void SelectFrame(int globalIndex)
		{
			if (globalIndex == settings.PoseIndex)
				return;
			canvas.CancelShape();
			EndStroke();
			settings.PoseIndex = globalIndex;
			pendingDiscard = false;
			BuildFrameButtons();
			RefreshLabels();
		}

		private void CopyToAdjacentFrame(int delta)
		{
			if (canvas.HasFloatingSelection)
			{
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorSelectionResolveFirst"), Color.Orange);
				return;
			}
			EndStroke();
			IReadOnlyList<(int GlobalIndex, SkinEditorPose Pose)> frames = GetGroupFrames(Pose.State);
			int current = frames.ToList().FindIndex(frame => frame.GlobalIndex == settings.PoseIndex);
			int targetIndex = current + delta;
			if ((uint)targetIndex >= frames.Count)
			{
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorCopyUnavailable",
					delta < 0 ? Language.GetTextValue("Mods.customskin.UI.EditorPreviousFrame") : Language.GetTextValue("Mods.customskin.UI.EditorNextFrame")), Color.Orange);
				BuildFrameButtons();
				return;
			}

			SkinEditorPose source = Pose;
			(int globalIndex, SkinEditorPose target) = frames[targetIndex];
			bool sharedSlot = document.GetSlot(activePart, source, settings.Gender) == document.GetSlot(activePart, target, settings.Gender);
			bool changed = !sharedSlot && document.CopyPartToPose(activePart, source, target, settings.Gender);
			settings.PoseIndex = globalIndex;
			pendingDiscard = false;
			BuildFrameButtons();
			BuildPaletteButtons();
			RefreshLabels();
			if (sharedSlot)
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorCopyShared", PartName(activePart), PoseName(source), PoseName(target)), Color.Orange);
			else if (changed)
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorCopiedPart", PartName(activePart), PoseName(source), PoseName(target)), Color.LightGreen);
			else
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorCopyUnchanged", PartName(activePart), PoseName(target)), Color.Silver);
		}

		private void ImportAnimationSequence()
		{
			if (canvas.HasFloatingSelection)
			{
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorSelectionResolveFirst"), Color.Orange);
				return;
			}

			EndStroke();
			string state = Pose.State;
			SkinEditorPart part = activePart;
			SkinEditorGender gender = settings.Gender;
			IReadOnlyList<(int GlobalIndex, SkinEditorPose Pose)> frames = GetGroupFrames(state);
			int expectedWidth = checked(frames.Count * document.Layout.Width);
			int expectedHeight = document.Layout.Height;
			try
			{
				string title = Language.GetTextValue("Mods.customskin.UI.EditorSequenceDialogTitle",
					PoseStateName(state), PartName(part), expectedWidth, expectedHeight);
				string selected = FileBrowser.OpenFilePanel(title, "png");
				if (string.IsNullOrWhiteSpace(selected))
					return;

				SkinReferenceImage sequence = Creator.LoadAnimationSequenceImage(selected);
				if (sequence.Width != expectedWidth || sequence.Height != expectedHeight)
				{
					SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorSequenceDimensions",
						expectedWidth, expectedHeight, sequence.Width, sequence.Height), Color.OrangeRed);
					return;
				}

				SkinEditorSequenceImportResult result = document.ImportAnimationSequence(part,
					frames.Select(frame => frame.Pose).ToArray(), gender, sequence);
				pendingDiscard = false;
				BuildPaletteButtons();
				RefreshLabels();
				switch (result.Status)
				{
					case SkinEditorSequenceImportStatus.Imported:
						SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorSequenceImported",
							PoseStateName(state), PartName(part), result.FrameCount, result.UniqueSlotCount), Color.LightGreen);
						break;
					case SkinEditorSequenceImportStatus.Unchanged:
						SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorSequenceUnchanged",
							PoseStateName(state), PartName(part)), Color.Silver);
						break;
					case SkinEditorSequenceImportStatus.SharedSlotConflict:
						SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorSequenceSharedSlotConflict",
							PartName(part), PoseStateName(state), result.FirstFrameIndex + 1,
							result.ConflictingFrameIndex + 1, result.SharedSlot), Color.OrangeRed);
						break;
				}
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				SetFailure(exception is SkinPackageException package ? package.ErrorCode : "sequence.import", exception.Message);
			}
		}

		private void BuildPartButtons() => floatingParts?.SyncLayout();

		private void SelectPart(SkinEditorPart part)
		{
			if (canvas.HasFloatingSelection)
			{
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorSelectionResolveFirst"), Color.Orange);
				return;
			}
			EndStroke();
			activePart = part;
			settings.Part = part;
			BuildFrameButtons();
			BuildPartButtons();
			RefreshLabels();
		}

		private void BuildCanvasControlButtons()
		{
			canvasControlHost.RemoveAllChildren();
			(string Icon, string Hint, Func<bool> Selected, Func<bool>? Enabled, Action Click)[] controls =
			{
				("mirror", WorkspaceText("MirrorCanvas"), () => settings.MirrorPreview, null, () => { EndStroke(); canvas.CancelShape(); settings.MirrorPreview = !settings.MirrorPreview; }),
				("isolate", WorkspaceText("OnlySelectedPart"), () => settings.OnlySelectedPart, null, () => settings.OnlySelectedPart = !settings.OnlySelectedPart),
				("highlight", UiText("EditorHighlightPart"), () => settings.HighlightSelectedPart, null, () => settings.HighlightSelectedPart = !settings.HighlightSelectedPart),
				("grid", UiText("EditorGrid"), () => settings.ShowGrid, null, () => settings.ShowGrid = !settings.ShowGrid),
				("background", WorkspaceText("Checkerboard"), () => settings.ShowBackground, null, () => settings.ShowBackground = !settings.ShowBackground),
				("minimize", UiText("CanvasGroundToggle"), () => settings.ShowGroundLine, null, () => settings.ShowGroundLine = !settings.ShowGroundLine),
				("sword", UiText("GripCalibration"), () => canvas.GripMode, () => canvas.CanCalibrateGrip && !canvas.HasFloatingSelection,
					() => { EndStroke(); canvas.CancelShape(); canvas.GripMode = !canvas.GripMode; }),
				("fit", WorkspaceText("FitCanvas"), () => false, null, () => canvas.FitToViewport()),
				("check", WorkspaceText("SelectionConfirm"), () => canvas.HasFloatingSelection, () => canvas.HasFloatingSelection, CommitFloatingSelection),
				("cancel", WorkspaceText("SelectionCancel"), () => false, () => canvas.HasFloatingSelection, CancelFloatingSelection)
			};
			if (!document.Layout.IsExpanded)
				controls = controls.Where(control => control.Icon != "sword").ToArray();
			// Keep selection actions on the canvas itself, with stable positions even
			// before a selection is made. Percentage cells cannot collide on resize.
			for (int index = 0; index < controls.Length; index++)
			{
				var control = controls[index];
				SkinEditorIconButton button = new(control.Icon, () => control.Icon == "sword"
					? UiText(Pose.State == "weapon-arm" ? "ArmGripCalibration" : "GripCalibration") : control.Hint, control.Selected, control.Enabled)
				{ Left = new StyleDimension(0, index / (float)controls.Length), Width = new StyleDimension(-4, 1f / controls.Length), Height = new StyleDimension(34, 0) };
				button.OnLeftClick += (_, _) =>
				{
					if (control.Enabled != null && !control.Enabled()) return;
					control.Click(); RefreshLabels();
				};
				canvasControlHost.Append(button);
			}
			canvasControlHost.Recalculate();
		}

		private void BuildToolButtons()
		{
			toolHost.RemoveAllChildren();
			(SkinEditorTool Tool, string Icon)[] tools =
			{
				(SkinEditorTool.Pencil, "pencil"), (SkinEditorTool.Eraser, "eraser"), (SkinEditorTool.Eyedropper, "eyedropper"),
				(SkinEditorTool.FloodFill, "fill"), (SkinEditorTool.Line, "line"), (SkinEditorTool.Rectangle, "rectangle"),
				(SkinEditorTool.Ellipse, "ellipse"), (SkinEditorTool.RectangleMove, "select-move"), (SkinEditorTool.RectangleCopy, "select-copy")
			};
			float y = 0;
			for (int index = 0; index < tools.Length; index++)
			{
				if (index is 4 or 7)
				{
					toolHost.Append(new SkinEditorSeparator { Top = new StyleDimension(y + 3, 0), Width = new StyleDimension(36, 0), Height = new StyleDimension(1, 0) });
					y += 10;
				}
				var tool = tools[index];
				var button = MakeIcon(tool.Icon, ToolName(tool.Tool), 0, y, () => settings.Tool == tool.Tool);
				button.OnLeftClick += (_, _) => SelectTool(tool.Tool); toolHost.Append(button); y += 38;
			}
			toolHost.Append(new SkinEditorSeparator { Top = new StyleDimension(y + 5, 0), Width = new StyleDimension(36, 0), Height = new StyleDimension(1, 0) });
			y += 14;
			(string Icon, string Hint, Action Run)[] actions =
			{
				("save", WorkspaceText("SaveProject"), () => Save(false)), ("save-apply", UiText("EditorSaveUse"), () => Save(true)),
				("export", UiText("ExportPackage"), Export), ("reload", WorkspaceText("ReloadProject"), Reload), ("exit", WorkspaceText("BackToCreator"), Back)
			};
			foreach (var action in actions)
			{
				var button = MakeIcon(action.Icon, action.Hint, 0, y, () => action.Icon == "save-apply");
				button.OnLeftClick += (_, _) => action.Run(); toolHost.Append(button); y += 38;
			}
			toolHost.Height.Set(y, 0); toolHost.Recalculate(); RefreshWorkspaceOptions();
		}

		private void SelectTool(SkinEditorTool tool)
		{
			if (canvas.HasFloatingSelection && tool != settings.Tool)
			{
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorSelectionResolveFirst"), Color.Orange);
				return;
			}
			EndStroke();
			canvas.CancelShape();
			settings.Tool = tool;
			BuildToolButtons();
			RefreshLabels();
		}

		private void BuildPaletteButtons()
		{
			paletteHost.RemoveAllChildren();
			var palette = recentColors.Concat(commonColors).Where(color => color.A > 0).Distinct().Take(10).ToArray();
			for (int index = 0; index < palette.Length; index++)
			{
				SkinEditorColor color = palette[index];
				var button = PercentButton("■", index % 5 * 0.2f, 0.2f, index / 5 * 34);
				button.TextColor = ToColor(color); button.OnLeftClick += (_, _) => SetColor(color); paletteHost.Append(button);
			}
		}


		private void BuildReferenceControls(UIElement controls, float top)
		{
			UITextPanel<string> Add(string text, Action action, float row)
			{
				var button = StyledPercentButton(text, 0, 1, top + row * 36, false);
				button.OnLeftClick += (_, _) => action(); controls.Append(button); return button;
			}
			Add(UiText("EditorReferenceImport"), ImportReference, 0); Add(UiText("EditorReferenceReload"), () => ReloadReference(true), 1);
			referenceVisibleButton = Add(WorkspaceText("ShowReferenceAllFrames"), () => { if (referenceImage != null) settings.ReferenceVisible = !settings.ReferenceVisible; RefreshLabels(); }, 2);
			Add(UiText("EditorReferenceOpacityDown"), () => ChangeReferenceOpacity(-16), 3); Add(UiText("EditorReferenceOpacityUp"), () => ChangeReferenceOpacity(16), 4);
			Add(UiText("EditorReferenceMirror"), ToggleReferenceMirror, 5); Add(UiText("EditorReferenceReset"), ResetReferencePosition, 6);
			Add(UiText("EditorReferenceFolder"), OpenReferenceFolder, 7);
			referenceOverlayButton = Add(UiText("EditorReferenceOverlay"), () => ApplyReference(false), 8);
			referenceReplaceButton = Add(UiText("EditorReferenceReplace"), () => ApplyReference(true), 9);
		}

		private void ImportReference()
		{
			try
			{
				string selected = FileBrowser.OpenFilePanel(Language.GetTextValue("Mods.customskin.UI.EditorReferenceDialogTitle"), "png");
				if (string.IsNullOrWhiteSpace(selected)) return;
				referenceImage = Creator.ImportReferenceImage(project, selected);
				settings.ReferenceVisible = true;
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorReferenceLoaded", referenceImage.Width, referenceImage.Height), Color.LightGreen);
				RefreshLabels();
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				SetFailure(exception is SkinPackageException package ? package.ErrorCode : "reference.import", exception.Message);
			}
		}

		private void OpenReferenceFolder()
		{
			try
			{
				Creator.OpenReferenceDirectory(project);
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorReferenceFolderOpened", SkinCreatorSystem.ReferenceFileName), Color.LightGreen);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				SetFailure(exception is SkinPackageException package ? package.ErrorCode : "reference.folder", exception.Message);
			}
		}

		private void ReloadReference(bool showStatus)
		{
			try
			{
				referenceImage = Creator.LoadReferenceImage(project);
				if (referenceImage != null)
				{
					settings.ReferenceVisible = true;
					if (showStatus)
						SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorReferenceLoaded", referenceImage.Width, referenceImage.Height), Color.LightGreen);
				}
				else if (showStatus)
				{
					SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorReferenceMissing", SkinCreatorSystem.ReferenceFileName), Color.Orange);
				}
				RefreshLabels();
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				referenceImage = null;
				SetFailure(exception is SkinPackageException package ? package.ErrorCode : "reference.load", exception.Message);
				RefreshLabels();
			}
		}

		private void MoveReference(int deltaX, int deltaY)
		{
			if (referenceImage == null) return;
			SkinReferenceFrameSettings frame = settings.GetReferenceFrame(settings.PoseIndex);
			frame.OffsetX = Math.Clamp(frame.OffsetX + deltaX, -SkinCreatorSystem.MaximumReferenceDimension, SkinCreatorSystem.MaximumReferenceDimension);
			frame.OffsetY = Math.Clamp(frame.OffsetY + deltaY, -SkinCreatorSystem.MaximumReferenceDimension, SkinCreatorSystem.MaximumReferenceDimension);
			RefreshLabels();
		}

		private void ChangeReferenceOpacity(int delta)
		{
			if (referenceImage == null) return;
			settings.ReferenceOpacity = (byte)Math.Clamp(settings.ReferenceOpacity + delta, 16, 255);
			RefreshLabels();
		}

		private void ToggleReferenceMirror()
		{
			if (referenceImage == null) return;
			SkinReferenceFrameSettings frame = settings.GetReferenceFrame(settings.PoseIndex);
			frame.Mirror = !frame.Mirror;
			RefreshLabels();
		}

		private void ResetReferencePosition()
		{
			if (referenceImage == null) return;
			SkinReferenceFrameSettings frame = settings.GetReferenceFrame(settings.PoseIndex);
			frame.OffsetX = 0;
			frame.OffsetY = 0;
			frame.Mirror = false;
			RefreshLabels();
		}

		private void ApplyReference(bool replace)
		{
			if (referenceImage == null)
			{
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorReferenceMissing", SkinCreatorSystem.ReferenceFileName), Color.Orange);
				return;
			}
			if (!settings.ReferenceVisible)
			{
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorReferenceShowRequired"), Color.OrangeRed);
				return;
			}

			EndStroke();
			SkinReferenceFrameSettings frame = settings.GetReferenceFrame(settings.PoseIndex);
			SkinEditorPart targetPart = activePart;
			if (document.ApplyReference(targetPart, Pose, settings.Gender, referenceImage, frame.OffsetX, frame.OffsetY,
				frame.Mirror, settings.MirrorPreview, replace))
			{
				// Hide the translucent source after committing so the author sees
				// only the pixels that actually entered the runtime atlas.
				settings.ReferenceVisible = false;
				pendingDiscard = false;
				int affectedPoseCount = document.GetAffectedPoses(targetPart, Pose, settings.Gender).Count;
				SetStatus(Language.GetTextValue(replace
					? "Mods.customskin.UI.EditorReferenceReplaced"
					: "Mods.customskin.UI.EditorReferenceOverlaid", PartName(targetPart), PoseName(Pose), affectedPoseCount), Color.LightGreen);
			}
			else
			{
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorReferenceNoPixels"), Color.Orange);
			}
			RefreshLabels();
		}


		private void SetColor(SkinEditorColor color)
		{
			settings.Color = color;
			RefreshLabels();
		}

		private void PickColor(SkinEditorColor color)
		{
			settings.Color = color;
			RememberRecentColor(color);
			BuildPaletteButtons();
			RefreshLabels();
		}

		private void OnCanvasChanged()
		{
			pendingDiscard = false;
			if (settings.Tool is SkinEditorTool.Pencil or SkinEditorTool.FloodFill or SkinEditorTool.Line or SkinEditorTool.Rectangle or SkinEditorTool.Ellipse)
				RememberRecentColor(settings.Color);
			BuildPaletteButtons();
			RefreshLabels();
		}

		private void OnSelectionStateChanged()
		{
			BuildToolButtons();
			RefreshLabels();
			if (canvas.HasFloatingSelection)
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorSelectionReady"), Color.LightSkyBlue);
		}

		private void CommitFloatingSelection()
		{
			if (!canvas.HasFloatingSelection)
				return;
			bool changed = canvas.CommitFloatingSelection();
			pendingDiscard = false;
			BuildPaletteButtons();
			RefreshLabels();
			SetStatus(Language.GetTextValue(changed
				? "Mods.customskin.UI.EditorSelectionCommitted"
				: "Mods.customskin.UI.EditorSelectionUnchanged"), changed ? Color.LightGreen : Color.Silver);
		}

		private void CancelFloatingSelection()
		{
			if (!canvas.CancelFloatingSelection())
				return;
			RefreshLabels();
			SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorSelectionCancelled"), Color.Silver);
		}

		private void RememberRecentColor(SkinEditorColor color)
		{
			if (color.A == 0)
				return;
			recentColors.Remove(color);
			recentColors.Insert(0, color);
			if (recentColors.Count > 10)
				recentColors.RemoveRange(10, recentColors.Count - 10);
		}

		private void EndStroke()
		{
			canvas.CancelShape();
			canvas.EndActiveStroke();
			if (document.CommitStroke())
				BuildPaletteButtons();
		}

		private void Undo()
		{
			if (canvas.HasFloatingSelection)
			{
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorSelectionResolveFirst"), Color.Orange);
				return;
			}
			EndStroke();
			BuildFrameButtons();
			if (document.Undo()) { BuildPaletteButtons(); RefreshLabels(); }
		}

		private void Redo()
		{
			if (canvas.HasFloatingSelection)
			{
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorSelectionResolveFirst"), Color.Orange);
				return;
			}
			EndStroke();
			BuildFrameButtons();
			if (document.Redo()) { BuildPaletteButtons(); RefreshLabels(); }
		}

		private void Save(bool apply)
		{
			if (canvas.HasFloatingSelection)
			{
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorSelectionResolveFirst"), Color.Orange);
				return;
			}
			try
			{
				EndStroke();
				Creator.SaveEditorDocument(project, document);
				Creator.WriteEditorSettings(project, settings);
				if (apply)
				{
					SkinImportResult result = Creator.RefreshAndUse(project);
					if (!result.Success) { SetFailure(result.ErrorCode, result.ErrorMessage); return; }
					SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorSavedUsed", result.Skin!.Manifest.Name), Color.LightGreen);
				}
				else
				{
					Creator.LoadPreview(project);
					SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorSaved"), Color.LightGreen);
				}
				RefreshLabels();
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				SetFailure(exception is SkinPackageException package ? package.ErrorCode : "editor.save", exception.Message);
			}
		}

		private void RenameProject()
		{
			try
			{
				Creator.RenameProject(project, projectNameInput.CurrentString);
				projectNameInput.SetText(project.DisplayName);
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorProjectRenamed", project.DisplayName), Color.LightGreen);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				projectNameInput.SetText(project.DisplayName);
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorProjectRenameFailed", exception.Message), Color.OrangeRed);
			}
		}

		private void Export()
		{
			if (canvas.HasFloatingSelection)
			{
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorSelectionResolveFirst"), Color.Orange);
				return;
			}
			try
			{
				Save(apply: false);
				if (document.IsDirty) return;
				string output = Creator.ExportForSharing(project);
				Creator.OpenExportsDirectory();
				SetStatus(Language.GetTextValue("Mods.customskin.UI.ProjectExported", output), Color.LightGreen);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				SetFailure(exception is SkinPackageException package ? package.ErrorCode : "project.export", exception.Message);
			}
		}

		private void Reload()
		{
			if (canvas.HasFloatingSelection)
			{
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorSelectionResolveFirst"), Color.Orange);
				return;
			}
			EndStroke();
			if (document.IsDirty)
			{
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorReloadDirty"), Color.OrangeRed);
				return;
			}
			IngameFancyUI.OpenUIState(new SkinPixelEditorUI(project, Creator.LoadEditorDocument(project), Creator.ReadEditorSettings(project)));
		}

		private void Back()
		{
			if (canvas.HasFloatingSelection)
			{
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorSelectionResolveFirst"), Color.Orange);
				return;
			}
			EndStroke();
			if (document.IsDirty && !pendingDiscard)
			{
				pendingDiscard = true;
				SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorConfirmDiscard"), Color.OrangeRed);
				return;
			}
			IngameFancyUI.OpenUIState(new SkinCreatorUI());
		}

		private void RefreshLabels()
		{
			if (slotText == null) return;
			slotText.SetText(Language.GetTextValue("Mods.customskin.UI.EditorSlots",
				document.GetSlot(SkinEditorPart.Head, Pose, settings.Gender),
				document.GetSlot(SkinEditorPart.Torso, Pose, settings.Gender),
				document.GetSlot(SkinEditorPart.FrontArm, Pose, settings.Gender),
				document.GetSlot(SkinEditorPart.BackArm, Pose, settings.Gender),
				document.GetSlot(SkinEditorPart.Legs, Pose, settings.Gender)));

			SkinEditorColor color = settings.Color;
			colorText.SetText(Language.GetTextValue("Mods.customskin.UI.EditorColor", color.R, color.G, color.B, color.A) + " · " +
				Language.GetTextValue("Mods.customskin.UI.EditorUndo") + $" {document.UndoStrokeCount}/{SkinEditorDocument.MaxUndoStrokes}");
			colorText.TextColor = Color.White;
			RefreshWorkspaceOptions();
			if (referenceText != null)
			{
				if (referenceImage == null)
				{
					referenceText.SetText(Language.GetTextValue("Mods.customskin.UI.EditorReferenceNone", SkinCreatorSystem.ReferenceFileName));
				}
				else
				{
					SkinReferenceFrameSettings frame = settings.GetReferenceFrame(settings.PoseIndex);
					referenceText.SetText(Language.GetTextValue("Mods.customskin.UI.EditorReferenceState", referenceImage.Width, referenceImage.Height,
						frame.OffsetX, frame.OffsetY, settings.ReferenceOpacity, frame.Mirror
							? Language.GetTextValue("Mods.customskin.UI.EditorReferenceMirrored")
							: Language.GetTextValue("Mods.customskin.UI.EditorReferenceNormal")));
				}
				ApplySelectedButtonStyle(referenceVisibleButton, referenceImage != null && settings.ReferenceVisible);
				bool canApplyReference = referenceImage != null && settings.ReferenceVisible;
				ApplyReferenceActionStyle(referenceOverlayButton, canApplyReference);
				ApplyReferenceActionStyle(referenceReplaceButton, canApplyReference);
			}
		}

		private void SetFailure(string? errorCode, string? errorMessage)
		{
			string code = SkinImportErrorPresentation.SanitizeForDisplay(errorCode ?? "unknown", 80);
			string detail = SkinErrorText.LocalizedDetail(errorCode, errorMessage);
			SetStatus(Language.GetTextValue("Mods.customskin.UI.EditorFailed", code, detail), Color.OrangeRed);
		}

		private void SetStatus(string message, Color color)
		{
			statusText.SetText(message);
			statusText.TextColor = color;
			LayoutWorkspace(true);
		}

		private static UIText Label(float left, float top, float scale, float height = 24f) => new(string.Empty, scale)
		{
			Left = new StyleDimension(left, 0f),
			Top = new StyleDimension(top, 0f),
			Width = new StyleDimension(0f, 1f),
			Height = new StyleDimension(height, 0f),
			IsWrapped = true,
			TextOriginX = 0f
		};


		private static UITextPanel<string> PercentButton(string text, float leftPercent, float widthPercent, float top)
		{
			UITextPanel<string> button = new SkinEditorTextButton(text, 0.66f)
			{
				Left = new StyleDimension(0f, leftPercent),
				Top = new StyleDimension(top, 0f),
				Width = new StyleDimension(-4f, widthPercent),
				Height = new StyleDimension(32f, 0f)
			};
			button.WithFadedMouseOver();
			return button;
		}

		private static UITextPanel<string> StyledPercentButton(string text, float leftPercent, float widthPercent, float top, bool selected)
		{
			UITextPanel<string> button = new SkinEditorTextButton(text, 0.66f)
			{
				Left = new StyleDimension(0f, leftPercent),
				Top = new StyleDimension(top, 0f),
				Width = new StyleDimension(-4f, widthPercent),
				Height = new StyleDimension(32f, 0f),
				TextColor = Color.White
			};
			ApplySelectedButtonStyle(button, selected);
			// Do not apply WithFadedMouseOver here. Its default mouse-out handler restores
			// the standard panel color and erases the persistent selected-state color.
			return button;
		}

		private static void ApplySelectedButtonStyle(UITextPanel<string> button, bool selected)
		{
			button.BackgroundColor = selected ? new Color(21, 77, 91, 245) : new Color(49, 66, 108, 235);
			button.BorderColor = selected ? new Color(56, 230, 226) : new Color(67, 88, 126);
			button.TextColor = Color.White;
		}

		private static void ApplyReferenceActionStyle(UITextPanel<string> button, bool enabled)
		{
			button.BackgroundColor = enabled ? new Color(63, 105, 93, 235) : new Color(48, 52, 70, 190);
			button.BorderColor = enabled ? new Color(92, 210, 164, 255) : new Color(18, 24, 48, 220);
			button.TextColor = enabled ? Color.White : Color.Gray;
		}


		private static Color ToColor(SkinEditorColor color) => new(color.R, color.G, color.B, color.A);
		private static string PartName(SkinEditorPart part) => Language.GetTextValue($"Mods.customskin.UI.EditorParts.{part}");
		private static string ToolName(SkinEditorTool tool) => Language.GetTextValue($"Mods.customskin.UI.EditorTools.{tool}");
		private static string PoseStateName(string state) => state switch
		{
			"idle" => Language.GetTextValue("Mods.customskin.UI.EditorStates.Idle"),
			"body-action" => Language.GetTextValue("Mods.customskin.UI.EditorStates.BodyAction"),
			"jump-air" => Language.GetTextValue("Mods.customskin.UI.EditorStates.JumpAir"),
			"ground-move" => Language.GetTextValue("Mods.customskin.UI.EditorStates.GroundMove"),
			"weapon-arm" => Language.GetTextValue("Mods.customskin.UI.EditorStates.WeaponArm"),
			_ => Language.GetTextValue("Mods.customskin.UI.EditorStates.NativeSpecial")
		};

		private static string PoseName(SkinEditorPose pose)
		{
			return pose.State switch
			{
				"idle" => Language.GetTextValue("Mods.customskin.UI.EditorPoses.Idle"),
				"body-action" => Language.GetTextValue("Mods.customskin.UI.EditorPoses.BodyAction", pose.BodyFrame),
				"jump-air" => Language.GetTextValue("Mods.customskin.UI.EditorPoses.JumpAir", pose.BodyFrame - 4),
				"ground-move" => Language.GetTextValue("Mods.customskin.UI.EditorPoses.GroundMove", pose.BodyFrame - 6),
				"weapon-arm" => Language.GetTextValue("Mods.customskin.UI.EditorPoses.WeaponArm", pose.Name.Replace("Weapon Arm ", string.Empty)),
				_ => pose.LegFrame == 6
					? Language.GetTextValue("Mods.customskin.UI.EditorPoses.MountLegs")
					: Language.GetTextValue("Mods.customskin.UI.EditorPoses.CompatibilityLegs", pose.LegFrame)
			};
		}

		private static string FrameButtonName(SkinEditorPose pose, int groupIndex)
		{
			if (pose.State == "weapon-arm")
			{
				string key = pose.ExplicitFrontArm switch
				{
					7 => "Full",
					16 => "ThreeQuarters",
					25 => "Quarter",
					_ => "None"
				};
				return Language.GetTextValue($"Mods.customskin.UI.EditorWeaponFrames.{key}");
			}
			if (pose.State != "native-special")
				return (groupIndex + 1).ToString();
			return pose.LegFrame == 6
				? Language.GetTextValue("Mods.customskin.UI.EditorFrameMount")
				: Language.GetTextValue("Mods.customskin.UI.EditorFrameCompatibility", pose.LegFrame);
		}
	}



	internal sealed class SkinEditorColorPalette : UIElement
	{
		private const int HueColumns = 12;
		private const int Columns = HueColumns + 1;
		private const int Rows = 6;
		private readonly Func<SkinEditorColor> currentColor;
		private readonly Action<SkinEditorColor> selected;
		private bool previousLeft;
		private int lastColumn = -1;
		private int lastRow = -1;

		public SkinEditorColorPalette(Func<SkinEditorColor> currentColor, Action<SkinEditorColor> selected)
		{
			this.currentColor = currentColor;
			this.selected = selected;
		}

		public override void Update(GameTime gameTime)
		{
			base.Update(gameTime);
			bool left = Main.mouseLeft;
			if (IsMouseHovering)
			{
				Main.LocalPlayer.mouseInterface = true;
				if (TryGetCell(out int column, out int row) && left &&
					(!previousLeft || column != lastColumn || row != lastRow))
				{
					selected(GetColor(column, row));
					lastColumn = column;
					lastRow = row;
				}
			}
			if (!left)
			{
				lastColumn = -1;
				lastRow = -1;
			}
			previousLeft = left;
		}

		protected override void DrawSelf(SpriteBatch spriteBatch)
		{
			base.DrawSelf(spriteBatch);
			Rectangle bounds = GetDimensions().ToRectangle();
			spriteBatch.Draw(TextureAssets.MagicPixel.Value, bounds, new Color(12, 17, 34, 255));
			TryGetCell(out int hoverColumn, out int hoverRow);
			SkinEditorColor current = currentColor();

			for (int row = 0; row < Rows; row++)
			{
				for (int column = 0; column < Columns; column++)
				{
					Rectangle cell = CellRectangle(bounds, column, row);
					SkinEditorColor color = GetColor(column, row);
					spriteBatch.Draw(TextureAssets.MagicPixel.Value,
						new Rectangle(cell.X + 1, cell.Y + 1, Math.Max(1, cell.Width - 2), Math.Max(1, cell.Height - 2)),
						new Color(color.R, color.G, color.B, 255));

					bool isCurrent = color == (current with { A = 255 });
					bool isHovered = IsMouseHovering && column == hoverColumn && row == hoverRow;
					if (isCurrent || isHovered)
						DrawOutline(spriteBatch, cell, isCurrent ? new Color(255, 210, 70) : Color.White);
				}
			}
		}

		private bool TryGetCell(out int column, out int row)
		{
			Rectangle bounds = GetDimensions().ToRectangle();
			int localX = Main.mouseX - bounds.X;
			int localY = Main.mouseY - bounds.Y;
			if (localX < 0 || localY < 0 || localX >= bounds.Width || localY >= bounds.Height)
			{
				column = row = -1;
				return false;
			}
			column = Math.Min(Columns - 1, localX * Columns / Math.Max(1, bounds.Width));
			row = Math.Min(Rows - 1, localY * Rows / Math.Max(1, bounds.Height));
			return true;
		}

		private static Rectangle CellRectangle(Rectangle bounds, int column, int row)
		{
			int left = bounds.X + column * bounds.Width / Columns;
			int right = bounds.X + (column + 1) * bounds.Width / Columns;
			int top = bounds.Y + row * bounds.Height / Rows;
			int bottom = bounds.Y + (row + 1) * bounds.Height / Rows;
			return new Rectangle(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));
		}

		private static SkinEditorColor GetColor(int column, int row)
		{
			if (column == HueColumns)
			{
				byte gray = (byte)Math.Round(255d * (Rows - 1 - row) / (Rows - 1));
				return new SkinEditorColor(gray, gray, gray, 255);
			}

			float hue = column * 360f / HueColumns;
			float saturation = row switch { 0 => 0.35f, 1 => 0.65f, _ => 1f };
			float value = row switch { 0 or 1 or 2 => 1f, 3 => 0.75f, 4 => 0.5f, _ => 0.25f };
			float chroma = value * saturation;
			float hueSection = hue / 60f;
			float secondary = chroma * (1f - Math.Abs(hueSection % 2f - 1f));
			(float red, float green, float blue) = hueSection switch
			{
				< 1f => (chroma, secondary, 0f),
				< 2f => (secondary, chroma, 0f),
				< 3f => (0f, chroma, secondary),
				< 4f => (0f, secondary, chroma),
				< 5f => (secondary, 0f, chroma),
				_ => (chroma, 0f, secondary)
			};
			float match = value - chroma;
			return new SkinEditorColor(
				(byte)Math.Round((red + match) * 255f),
				(byte)Math.Round((green + match) * 255f),
				(byte)Math.Round((blue + match) * 255f), 255);
		}

		private static void DrawOutline(SpriteBatch spriteBatch, Rectangle rectangle, Color color)
		{
			Texture2D pixel = TextureAssets.MagicPixel.Value;
			spriteBatch.Draw(pixel, new Rectangle(rectangle.X, rectangle.Y, rectangle.Width, 2), color);
			spriteBatch.Draw(pixel, new Rectangle(rectangle.X, rectangle.Bottom - 2, rectangle.Width, 2), color);
			spriteBatch.Draw(pixel, new Rectangle(rectangle.X, rectangle.Y, 2, rectangle.Height), color);
			spriteBatch.Draw(pixel, new Rectangle(rectangle.Right - 2, rectangle.Y, 2, rectangle.Height), color);
		}
	}

	internal sealed class SkinEditorFreeColorPicker : UIElement
	{
		private const int SaturationSteps = 32;
		private const int ValueSteps = 12;
		private const int HueSteps = 24;
		private const int AlphaSteps = 16;
		private readonly Func<SkinEditorColor> currentColor;
		private readonly Action<SkinEditorColor> selected;
		private float hue;

		public SkinEditorFreeColorPicker(Func<SkinEditorColor> currentColor, Action<SkinEditorColor> selected)
		{
			this.currentColor = currentColor;
			this.selected = selected;
			(hue, _, _) = ToHsv(currentColor());
		}

		public override void Update(GameTime gameTime)
		{
			base.Update(gameTime);
			bool left = Main.mouseLeft;
			if (IsMouseHovering)
			{
				Main.LocalPlayer.mouseInterface = true;
				if (left)
					SelectAtMouse();
			}
		}

		protected override void DrawSelf(SpriteBatch spriteBatch)
		{
			base.DrawSelf(spriteBatch);
			Rectangle bounds = GetDimensions().ToRectangle();
			GetRegions(bounds, out Rectangle spectrum, out Rectangle hueStrip, out Rectangle alphaStrip);
			(float currentHue, float currentSaturation, float currentValue) = ToHsv(currentColor());
			if (currentSaturation > 0.001f)
				hue = currentHue;
			spriteBatch.Draw(TextureAssets.MagicPixel.Value, bounds, new Color(12, 17, 34));

			for (int y = 0; y < ValueSteps; y++)
			{
				float value = 1f - (y + 0.5f) / ValueSteps;
				for (int x = 0; x < SaturationSteps; x++)
				{
					float saturation = (x + 0.5f) / SaturationSteps;
					Rectangle cell = StepRectangle(spectrum, x, y, SaturationSteps, ValueSteps);
					spriteBatch.Draw(TextureAssets.MagicPixel.Value, cell, ToColor(hue, saturation, value, 255));
				}
			}
			for (int y = 0; y < HueSteps; y++)
			{
				Rectangle cell = StepRectangle(hueStrip, 0, y, 1, HueSteps);
				spriteBatch.Draw(TextureAssets.MagicPixel.Value, cell, ToColor((y + 0.5f) / HueSteps, 1f, 1f, 255));
			}
			SkinEditorColor current = currentColor();
			for (int y = 0; y < AlphaSteps; y++)
			{
				Rectangle cell = StepRectangle(alphaStrip, 0, y, 1, AlphaSteps);
				Color checker = y % 2 == 0 ? new Color(205, 205, 205) : new Color(105, 105, 105);
				spriteBatch.Draw(TextureAssets.MagicPixel.Value, cell, checker);
				byte alpha = (byte)Math.Round(255f * (AlphaSteps - y - 0.5f) / AlphaSteps);
				spriteBatch.Draw(TextureAssets.MagicPixel.Value, cell, new Color(current.R, current.G, current.B, alpha));
			}

			DrawOutline(spriteBatch, spectrum, new Color(18, 24, 48));
			DrawOutline(spriteBatch, hueStrip, new Color(18, 24, 48));
			DrawOutline(spriteBatch, alphaStrip, new Color(18, 24, 48));
			int markerX = spectrum.X + (int)Math.Round(currentSaturation * Math.Max(1, spectrum.Width - 1));
			int markerY = spectrum.Y + (int)Math.Round((1f - currentValue) * Math.Max(1, spectrum.Height - 1));
			DrawOutline(spriteBatch, new Rectangle(markerX - 3, markerY - 3, 7, 7), Color.White);
			int hueY = hueStrip.Y + (int)Math.Round(hue * Math.Max(1, hueStrip.Height - 1));
			DrawOutline(spriteBatch, new Rectangle(hueStrip.X - 2, hueY - 2, hueStrip.Width + 4, 5), new Color(255, 210, 70));
			int alphaY = alphaStrip.Y + (int)Math.Round((1f - current.A / 255f) * Math.Max(1, alphaStrip.Height - 1));
			DrawOutline(spriteBatch, new Rectangle(alphaStrip.X - 2, alphaY - 2, alphaStrip.Width + 4, 5), Color.White);
			DrawAlphaLabel(spriteBatch, alphaStrip);
		}

		private void SelectAtMouse()
		{
			Rectangle bounds = GetDimensions().ToRectangle();
			GetRegions(bounds, out Rectangle spectrum, out Rectangle hueStrip, out Rectangle alphaStrip);
			SkinEditorColor current = currentColor();
			(_, float saturation, float value) = ToHsv(current);
			Point mouse = new(Main.mouseX, Main.mouseY);
			if (hueStrip.Contains(mouse))
			{
				hue = Math.Clamp((Main.mouseY - hueStrip.Y) / (float)Math.Max(1, hueStrip.Height - 1), 0f, 1f);
				if (saturation < 0.01f) saturation = 1f;
				if (value < 0.01f) value = 1f;
			}
			else if (spectrum.Contains(mouse))
			{
				saturation = Math.Clamp((Main.mouseX - spectrum.X) / (float)Math.Max(1, spectrum.Width - 1), 0f, 1f);
				value = 1f - Math.Clamp((Main.mouseY - spectrum.Y) / (float)Math.Max(1, spectrum.Height - 1), 0f, 1f);
			}
			else if (alphaStrip.Contains(mouse))
			{
				byte alpha = (byte)Math.Round(255f * (1f - Math.Clamp((Main.mouseY - alphaStrip.Y) /
					(float)Math.Max(1, alphaStrip.Height - 1), 0f, 1f)));
				selected(current with { A = alpha });
				return;
			}
			else
			{
				return;
			}
			selected(FromColor(ToColor(hue, saturation, value, current.A)));
		}

		private static void GetRegions(Rectangle bounds, out Rectangle spectrum, out Rectangle hueStrip, out Rectangle alphaStrip)
		{
			int stripWidth = Math.Max(14, bounds.Width / 15);
			spectrum = new Rectangle(bounds.X + 2, bounds.Y + 2, Math.Max(1, bounds.Width - stripWidth * 2 - 16), Math.Max(1, bounds.Height - 4));
			hueStrip = new Rectangle(spectrum.Right + 6, bounds.Y + 2, stripWidth, Math.Max(1, bounds.Height - 4));
			alphaStrip = new Rectangle(hueStrip.Right + 6, bounds.Y + 2, stripWidth, Math.Max(1, bounds.Height - 4));
		}

		private static Rectangle StepRectangle(Rectangle bounds, int x, int y, int columns, int rows)
		{
			int left = bounds.X + x * bounds.Width / columns;
			int right = bounds.X + (x + 1) * bounds.Width / columns;
			int top = bounds.Y + y * bounds.Height / rows;
			int bottom = bounds.Y + (y + 1) * bounds.Height / rows;
			return new Rectangle(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));
		}

		private static (float Hue, float Saturation, float Value) ToHsv(SkinEditorColor color)
		{
			float red = color.R / 255f;
			float green = color.G / 255f;
			float blue = color.B / 255f;
			float maximum = Math.Max(red, Math.Max(green, blue));
			float minimum = Math.Min(red, Math.Min(green, blue));
			float delta = maximum - minimum;
			float calculatedHue = 0f;
			if (delta > 0.0001f)
			{
				if (maximum == red) calculatedHue = ((green - blue) / delta) % 6f;
				else if (maximum == green) calculatedHue = (blue - red) / delta + 2f;
				else calculatedHue = (red - green) / delta + 4f;
				calculatedHue /= 6f;
				if (calculatedHue < 0f) calculatedHue += 1f;
			}
			return (calculatedHue, maximum <= 0f ? 0f : delta / maximum, maximum);
		}

		private static Color ToColor(float hue, float saturation, float value, byte alpha)
		{
			float section = (hue - MathF.Floor(hue)) * 6f;
			float chroma = value * saturation;
			float secondary = chroma * (1f - Math.Abs(section % 2f - 1f));
			(float red, float green, float blue) = section switch
			{
				< 1f => (chroma, secondary, 0f),
				< 2f => (secondary, chroma, 0f),
				< 3f => (0f, chroma, secondary),
				< 4f => (0f, secondary, chroma),
				< 5f => (secondary, 0f, chroma),
				_ => (chroma, 0f, secondary)
			};
			float match = value - chroma;
			return new Color((byte)Math.Round((red + match) * 255f), (byte)Math.Round((green + match) * 255f),
				(byte)Math.Round((blue + match) * 255f), alpha);
		}

		private static SkinEditorColor FromColor(Color color) => new(color.R, color.G, color.B, color.A);

		private static void DrawAlphaLabel(SpriteBatch spriteBatch, Rectangle strip)
		{
			Texture2D pixel = TextureAssets.MagicPixel.Value;
			int left = strip.Center.X - 4;
			int top = strip.Y + 4;
			Color color = Color.Black;
			spriteBatch.Draw(pixel, new Rectangle(left, top + 2, 2, 9), color);
			spriteBatch.Draw(pixel, new Rectangle(left + 6, top + 2, 2, 9), color);
			spriteBatch.Draw(pixel, new Rectangle(left + 2, top, 4, 2), color);
			spriteBatch.Draw(pixel, new Rectangle(left + 2, top + 5, 4, 2), color);
		}

		private static void DrawOutline(SpriteBatch spriteBatch, Rectangle rectangle, Color color)
		{
			Texture2D pixel = TextureAssets.MagicPixel.Value;
			spriteBatch.Draw(pixel, new Rectangle(rectangle.X, rectangle.Y, rectangle.Width, 2), color);
			spriteBatch.Draw(pixel, new Rectangle(rectangle.X, rectangle.Bottom - 2, rectangle.Width, 2), color);
			spriteBatch.Draw(pixel, new Rectangle(rectangle.X, rectangle.Y, 2, rectangle.Height), color);
			spriteBatch.Draw(pixel, new Rectangle(rectangle.Right - 2, rectangle.Y, 2, rectangle.Height), color);
		}
	}

	internal sealed class SkinEditorTextInput : UIPanel
	{
		private readonly UIText textElement;
		private readonly string hint;
		private readonly int maximumLength;
		private readonly bool digitsOnly;
		private string currentString = string.Empty;
		private KeyboardState previousKeys;
		private bool previousMouseLeft;
		private bool replaceOnNextInput;

		public SkinEditorTextInput(string hint, int maximumLength = 32, bool digitsOnly = false)
		{
			this.hint = hint;
			this.maximumLength = maximumLength;
			this.digitsOnly = digitsOnly;
			PaddingLeft = PaddingRight = 8f;
			PaddingTop = PaddingBottom = 5f;
			textElement = new UIText(hint, 0.66f)
			{
				VAlign = 0.5f,
				TextColor = Color.Silver
			};
			Append(textElement);
			OnLeftClick += (_, _) => Focus();
		}

		public bool Focused { get; private set; }
		public string CurrentString => currentString;
		public event Action? Submitted;
		public event Action? Cancelled;

		public void SetText(string value)
		{
			currentString = value.Length <= maximumLength ? value : value[..maximumLength];
			replaceOnNextInput = false;
			RefreshDisplayedText();
		}

		public override void Update(GameTime gameTime)
		{
			base.Update(gameTime);
			bool left = Main.mouseLeft;
			if (Focused && left && !previousMouseLeft && !IsMouseHovering)
			{
				Unfocus();
				Submitted?.Invoke();
			}
			previousMouseLeft = left;

			if (!Focused)
				return;

			Main.LocalPlayer.mouseInterface = true;
			PlayerInput.WritingText = true;
			Main.instance.HandleIME();
			string input = Main.GetInputText(currentString);
			if (input != currentString)
			{
				if (replaceOnNextInput)
				{
					input = input.Length > currentString.Length && input.StartsWith(currentString, StringComparison.Ordinal)
						? input[currentString.Length..]
						: string.Empty;
					replaceOnNextInput = false;
				}
				if (digitsOnly)
					input = new string(input.Where(char.IsDigit).ToArray());
				if (input.Length > maximumLength)
					input = input[..maximumLength];
				currentString = input;
				RefreshDisplayedText();
			}

			KeyboardState keys = Main.keyState;
			if (Pressed(keys, Keys.Enter))
			{
				Unfocus();
				Submitted?.Invoke();
			}
			else if (Pressed(keys, Keys.Escape))
			{
				Unfocus();
				Cancelled?.Invoke();
			}
			previousKeys = keys;
		}

		private void Focus()
		{
			Focused = true;
			replaceOnNextInput = true;
			previousKeys = Main.keyState;
			Main.clrInput();
			BorderColor = new Color(255, 210, 92, 255);
			RefreshDisplayedText();
		}

		private void Unfocus()
		{
			Focused = false;
			BorderColor = new Color(18, 24, 48, 255);
			RefreshDisplayedText();
		}

		private bool Pressed(KeyboardState current, Keys key)
			=> current.IsKeyDown(key) && !previousKeys.IsKeyDown(key);

		private void RefreshDisplayedText()
		{
			bool empty = string.IsNullOrEmpty(currentString);
			textElement.SetText(empty ? hint : currentString + (Focused ? "|" : string.Empty));
			textElement.TextColor = empty ? Color.Silver : Focused && replaceOnNextInput ? new Color(255, 230, 128) : Color.White;
		}
	}

	internal sealed class SkinEditorCanvas : UIElement
	{
		private readonly SkinEditorDocument document;
		private readonly SkinEditorSettings settings;
		private readonly Func<SkinEditorPart> part;
		private readonly Func<SkinEditorPose> pose;
		private readonly Func<SkinReferenceImage?> reference;
		private readonly Func<SkinReferenceFrameSettings> referenceFrame;
		private readonly Action changed;
		private readonly Action<SkinEditorColor> colorPicked;
		private readonly Action selectionChanged;
		private bool previousLeft;
		private bool drawing;
		private bool selecting;
		private bool draggingSelection;
		private int selectionStartX;
		private int selectionStartY;
		private int selectionEndX;
		private int selectionEndY;
		private int selectionDragOffsetX;
		private int selectionDragOffsetY;
		private FloatingSelection? floatingSelection;
		private int lastPixelX = -1;
		private int lastPixelY = -1;
		private bool shapeDragging;
		private int shapeStartX, shapeStartY, shapeEndX, shapeEndY;
		private bool panning;
		private Vector2 panMouse;
		private bool suppressDrawingUntilRelease;
		private bool gripMode, draggingGrip, gripKeyboardFocus;
		private Vector2 gripDragMouse;
		private SkinGripOffset gripDragStart;
		private SkinEditorPose? gripDragPose;
		public bool CanCalibrateGrip => SkinWeaponGrip.ShowsByDefault(document.Layout, pose());
		public bool HasGripKeyboardFocus => GripMode && gripKeyboardFocus;
		public bool GripMode
		{
			get => gripMode && CanCalibrateGrip;
			set { gripMode = value; draggingGrip = gripKeyboardFocus = false; }
		}
		public void RestoreGripDefault() => GripMode = CanCalibrateGrip;
		public void NudgeGrip(int visualDx, int dy)
		{
			if (!GripMode) return;
			int frame = SkinWeaponGrip.PreviewFrame(pose());
			SkinGripOffset grip = document.GetGrip(frame);
			document.SetGrip(frame, grip.X + (settings.MirrorPreview ? -visualDx : visualDx), grip.Y + dy);
		}
		public Func<bool>? InputBlocked { get; set; }
		public bool HasShapePreview => shapeDragging;
		public void CancelShape() { shapeDragging = false; suppressDrawingUntilRelease = Main.mouseLeft; }
		public void EndActiveStroke()
		{
			if (drawing) FinishStroke();
			if (floatingSelection == null) selecting = false;
			draggingSelection = false;
			suppressDrawingUntilRelease = Main.mouseLeft;
		}
		public void FitToViewport()
		{
			var bounds = GetDimensions();
			settings.Zoom = Math.Clamp((int)Math.Min((bounds.Width - 16) / document.Layout.Width, (bounds.Height - 16) / document.Layout.Height), 1, 32);
			settings.CanvasPanX = settings.CanvasPanY = 0;
		}
		private byte[]? cachedComposite;
		private SkinEditorPose? cachedPose;
		private SkinEditorGender cachedGender;
		private bool cachedMirror;
		private bool cachedOnlySelectedPart;
		private SkinEditorPart cachedPart;
		private long cachedRevision = -1;
		private byte[]? cachedHighlightMask;
		private SkinEditorPose? cachedHighlightPose;
		private SkinEditorGender cachedHighlightGender;
		private bool cachedHighlightMirror;
		private SkinEditorPart cachedHighlightPart;
		private long cachedHighlightRevision = -1;

		public SkinEditorCanvas(SkinEditorDocument document, SkinEditorSettings settings, Func<SkinEditorPart> part, Func<SkinEditorPose> pose,
			Func<SkinReferenceImage?> reference, Func<SkinReferenceFrameSettings> referenceFrame,
			Action changed, Action<SkinEditorColor> colorPicked, Action selectionChanged)
		{
			this.document = document;
			this.settings = settings;
			this.part = part;
			this.pose = pose;
			this.reference = reference;
			this.referenceFrame = referenceFrame;
			this.changed = changed;
			this.colorPicked = colorPicked;
			this.selectionChanged = selectionChanged;
			OverflowHidden = true;
			RestoreGripDefault();
		}

		public bool HasFloatingSelection => floatingSelection != null;

		public void MoveFloatingSelection(int deltaX, int deltaY)
		{
			if (floatingSelection == null) return;
			floatingSelection.DestinationX = Math.Clamp(floatingSelection.DestinationX + deltaX,
				-floatingSelection.Width + 1, document.Layout.Width - 1);
			floatingSelection.DestinationY = Math.Clamp(floatingSelection.DestinationY + deltaY,
				-floatingSelection.Height + 1, document.Layout.Height - 1);
		}

		public bool CommitFloatingSelection()
		{
			if (floatingSelection == null) return false;
			FloatingSelection selection = floatingSelection;
			bool changedDocument = document.ApplyFloatingSelection(selection.Part, selection.SourcePose, pose(), selection.Gender,
				selection.SourceX, selection.SourceY, selection.Width, selection.Height, selection.Pixels,
				selection.DestinationX, selection.DestinationY, selection.SourceMirror, settings.MirrorPreview, selection.Move);
			floatingSelection = null;
			selecting = draggingSelection = false;
			if (changedDocument) changed();
			selectionChanged();
			return changedDocument;
		}

		public bool CancelFloatingSelection()
		{
			if (floatingSelection == null && !selecting) return false;
			floatingSelection = null;
			selecting = draggingSelection = false;
			selectionChanged();
			return true;
		}

		public override void Update(GameTime gameTime)
		{
			base.Update(gameTime);
			bool left = Main.mouseLeft;
			bool blocked = InputBlocked?.Invoke() == true;
			bool hovered = IsMouseHovering && !blocked;
			if (!Main.hasFocus)
			{
				if (drawing) FinishStroke();
				CancelShape(); panning = draggingSelection = draggingGrip = false;
				if (floatingSelection == null) selecting = false;
				previousLeft = left; return;
			}
			if (hovered)
			{
				Main.LocalPlayer.mouseInterface = true;
				PlayerInput.LockVanillaMouseScroll("CustomSkinEditor");
				int wheel = PlayerInput.ScrollWheelDeltaForUI;
				if (wheel != 0 && !shapeDragging && !drawing && !panning && !draggingGrip)
				{
					Rectangle bounds = GetViewportBounds();
					int next = Math.Clamp(settings.Zoom + Math.Sign(wheel), 1, 32);
					Vector2 mouse = SkinEditorInput.Mouse;
					(settings.CanvasPanX, settings.CanvasPanY) = SkinEditorViewport.ZoomAt(bounds.X, bounds.Y, bounds.Width, bounds.Height,
						settings.Zoom, next, settings.CanvasPanX, settings.CanvasPanY, mouse.X, mouse.Y);
					settings.Zoom = next;
				}
			}
			bool panHeld = Main.mouseMiddle || left && Main.keyState.IsKeyDown(Keys.Space);
			if (panHeld && (hovered || panning) && !blocked)
			{
				if (drawing) FinishStroke();
				CancelShape();
				draggingGrip = false;
				Vector2 mouse = SkinEditorInput.Mouse;
				if (panning)
				{
					settings.CanvasPanX += (mouse.X - panMouse.X) / settings.Zoom;
					settings.CanvasPanY += (mouse.Y - panMouse.Y) / settings.Zoom;
				}
				panning = true; panMouse = mouse; previousLeft = left; return;
			}
			panning = false;
			if (!left) suppressDrawingUntilRelease = false;
			if (suppressDrawingUntilRelease) { previousLeft = left; return; }
			if (shapeDragging && blocked) { CancelShape(); previousLeft = left; return; }
			if (shapeDragging)
			{
				UpdateShapeEnd();
				if (!left)
				{
					shapeDragging = false;
					if (document.ApplyShape(part(), pose(), settings.Gender, settings.Tool, shapeStartX, shapeStartY,
						shapeEndX, shapeEndY, settings.Color, settings.ShapeFilled)) changed();
				}
				previousLeft = left; return;
			}
			if (blocked)
			{
				if (drawing) FinishStroke();
				if (floatingSelection == null) selecting = false;
				draggingSelection = draggingGrip = false;
				previousLeft = left; return;
			}
			if (!CanCalibrateGrip) GripMode = false;
			if (GripMode && floatingSelection == null && !selecting && HandleGripInput(left, hovered))
			{
				previousLeft = left; return;
			}
			if (settings.Tool is SkinEditorTool.RectangleMove or SkinEditorTool.RectangleCopy)
			{
				HandleSelectionInput(left); previousLeft = left; return;
			}
			if (!hovered)
			{
				if (drawing) FinishStroke();
				previousLeft = left; return;
			}
			if (settings.Tool is SkinEditorTool.Line or SkinEditorTool.Rectangle or SkinEditorTool.Ellipse)
			{
				if (left && !previousLeft && TryMousePixel(out int x, out int y))
				{
					shapeStartX = shapeEndX = x; shapeStartY = shapeEndY = y; shapeDragging = true;
				}
			}
			else if (settings.Tool == SkinEditorTool.FloodFill)
			{
				if (left && !previousLeft && TryMousePixel(out int x, out int y) &&
					document.FloodFill(part(), pose(), settings.Gender, x, y, settings.Color)) changed();
			}
			else if (settings.Tool == SkinEditorTool.Eyedropper)
			{
				if (left && !previousLeft && TryMousePixel(out int x, out int y))
					colorPicked(document.ReadTargetPixel(part(), pose(), settings.Gender, x, y));
			}
			else if (left && TryMousePixel(out int x, out int y))
			{
				if (!drawing && !previousLeft)
				{
					document.BeginStroke(part(), pose(), settings.Gender); drawing = true; lastPixelX = lastPixelY = -1;
				}
				if (drawing)
				{
					DrawLine(lastPixelX, lastPixelY, x, y, settings.Tool == SkinEditorTool.Eraser ? SkinEditorColor.Transparent : settings.Color);
					lastPixelX = x; lastPixelY = y;
				}
			}
			else if (!left && drawing) FinishStroke();
			previousLeft = left;
		}

		private void UpdateShapeEnd()
		{
			Rectangle rectangle = GetCanvasRectangle();
			Vector2 mouse = SkinEditorInput.Mouse;
			int x = (int)MathF.Floor((mouse.X - rectangle.X) / settings.Zoom);
			int y = (int)MathF.Floor((mouse.Y - rectangle.Y) / settings.Zoom);
			if (settings.MirrorPreview) x = document.Layout.Width - 1 - x;
			x = Math.Clamp(x, -4 * document.Layout.Width, 5 * document.Layout.Width);
			y = Math.Clamp(y, -4 * document.Layout.Height, 5 * document.Layout.Height);
			if (Main.keyState.IsKeyDown(Keys.LeftShift) || Main.keyState.IsKeyDown(Keys.RightShift))
			{
				int dx = x - shapeStartX, dy = y - shapeStartY;
				if (settings.Tool == SkinEditorTool.Line)
				{
					double angle = Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4)) * (Math.PI / 4);
					double length = Math.Sqrt(dx * dx + dy * dy);
					x = shapeStartX + (int)Math.Round(Math.Cos(angle) * length);
					y = shapeStartY + (int)Math.Round(Math.Sin(angle) * length);
				}
				else
				{
					int side = Math.Max(Math.Abs(dx), Math.Abs(dy));
					x = shapeStartX + (dx < 0 ? -side : side);
					y = shapeStartY + (dy < 0 ? -side : side);
				}
			}
			shapeEndX = x; shapeEndY = y;
		}

		private void HandleSelectionInput(bool left)
		{
			if (!Main.hasFocus)
			{
				draggingSelection = false;
				return;
			}
			if (floatingSelection != null)
			{
				if (!IsMouseHovering)
				{
					if (!left) draggingSelection = false;
					return;
				}
				if (left && !previousLeft && TryMouseVisualPixel(out int pressedX, out int pressedY) &&
					pressedX >= floatingSelection.DestinationX && pressedX < floatingSelection.DestinationX + floatingSelection.Width &&
					pressedY >= floatingSelection.DestinationY && pressedY < floatingSelection.DestinationY + floatingSelection.Height)
				{
					draggingSelection = true;
					selectionDragOffsetX = pressedX - floatingSelection.DestinationX;
					selectionDragOffsetY = pressedY - floatingSelection.DestinationY;
				}
				if (left && draggingSelection && TryMouseVisualPixel(out int dragX, out int dragY))
				{
					floatingSelection.DestinationX = Math.Clamp(dragX - selectionDragOffsetX,
						-floatingSelection.Width + 1, document.Layout.Width - 1);
					floatingSelection.DestinationY = Math.Clamp(dragY - selectionDragOffsetY,
						-floatingSelection.Height + 1, document.Layout.Height - 1);
				}
				if (!left) draggingSelection = false;
				return;
			}

			if (left && !previousLeft && IsMouseHovering && TryMouseVisualPixel(out int startX, out int startY))
			{
				selecting = true;
				selectionStartX = selectionEndX = startX;
				selectionStartY = selectionEndY = startY;
			}
			else if (left && selecting && TryMouseVisualPixel(out int endX, out int endY))
			{
				selectionEndX = endX;
				selectionEndY = endY;
			}
			else if (!left && selecting)
			{
				CaptureFloatingSelection();
				selecting = false;
			}
		}

		private void CaptureFloatingSelection()
		{
			int left = Math.Min(selectionStartX, selectionEndX);
			int top = Math.Min(selectionStartY, selectionEndY);
			int right = Math.Max(selectionStartX, selectionEndX);
			int bottom = Math.Max(selectionStartY, selectionEndY);
			int width = right - left + 1;
			int height = bottom - top + 1;
			SkinEditorColor[] pixels = new SkinEditorColor[width * height];
			bool hasVisiblePixel = false;
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					int visualX = left + x;
					int sourceX = settings.MirrorPreview ? document.Layout.Width - 1 - visualX : visualX;
					SkinEditorColor color = document.ReadTargetPixel(part(), pose(), settings.Gender, sourceX, top + y);
					pixels[y * width + x] = color;
					hasVisiblePixel |= color.A > 0;
				}
			}
			if (!hasVisiblePixel)
			{
				selectionChanged();
				return;
			}
			floatingSelection = new FloatingSelection
			{
				Part = part(),
				SourcePose = pose(),
				Gender = settings.Gender,
				SourceMirror = settings.MirrorPreview,
				Move = settings.Tool == SkinEditorTool.RectangleMove,
				SourceX = left,
				SourceY = top,
				Width = width,
				Height = height,
				DestinationX = left,
				DestinationY = top,
				Pixels = pixels
			};
			selectionChanged();
		}

		protected override void DrawSelf(SpriteBatch spriteBatch)
		{
			base.DrawSelf(spriteBatch);
			CalculatedStyle dimensions = GetDimensions();
			Rectangle bounds = dimensions.ToRectangle();
			spriteBatch.Draw(TextureAssets.MagicPixel.Value, bounds, new Color(14, 19, 36, 245));
			Rectangle canvas = GetCanvasRectangle();
			int zoom = Math.Max(1, canvas.Width / document.Layout.Width);
			SkinEditorPose currentPose = pose();
			if (cachedComposite == null || !ReferenceEquals(cachedPose, currentPose) || cachedGender != settings.Gender ||
				cachedMirror != settings.MirrorPreview || cachedOnlySelectedPart != settings.OnlySelectedPart ||
				(settings.OnlySelectedPart && cachedPart != part()) || cachedRevision != document.ContentRevision)
			{
				cachedComposite = settings.OnlySelectedPart
					? document.ComposeSelectedPart(part(), currentPose, settings.Gender, settings.MirrorPreview)
					: document.Compose(currentPose, settings.Gender, settings.MirrorPreview);
				cachedPose = currentPose;
				cachedGender = settings.Gender;
				cachedMirror = settings.MirrorPreview;
				cachedOnlySelectedPart = settings.OnlySelectedPart;
				cachedPart = part();
				cachedRevision = document.ContentRevision;
			}
			if (settings.ShowBackground)
			{
				const int step = SkinCanvasProfile.GridStep;
				int size = step * zoom;
				for (int y = 0; y < document.Layout.Height; y += step)
				for (int x = 0; x < document.Layout.Width; x += step)
				{
					Color checker = SkinCanvasProfile.IsLightChecker(x, y) ? new Color(75, 79, 96) : new Color(55, 59, 76);
					spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(canvas.X + x * zoom, canvas.Y + y * zoom, size, size), checker);
				}
			}
			byte[] composite = cachedComposite;
			for (int y = 0; y < document.Layout.Height; y++)
			{
				for (int x = 0; x < document.Layout.Width; x++)
				{
					Rectangle pixel = new(canvas.X + x * zoom, canvas.Y + y * zoom, zoom, zoom);
					int offset = (y * document.Layout.Width + x) * 4;
					if (composite[offset + 3] != 0)
						spriteBatch.Draw(TextureAssets.MagicPixel.Value, pixel,
							new Color(composite[offset], composite[offset + 1], composite[offset + 2], composite[offset + 3]));
				}
			}
			SkinReferenceImage? currentReference = reference();
			if (currentReference != null && settings.ReferenceVisible)
			{
				SkinReferenceFrameSettings frame = referenceFrame();
				for (int y = 0; y < document.Layout.Height; y++)
				{
					for (int x = 0; x < document.Layout.Width; x++)
					{
						if (!currentReference.TryReadCanvasPixel(x, y, frame.OffsetX, frame.OffsetY, frame.Mirror, out SkinEditorColor source) || source.A == 0)
							continue;
						byte alpha = (byte)((source.A * settings.ReferenceOpacity + 127) / 255);
						if (alpha == 0) continue;
						Rectangle pixel = new(canvas.X + x * zoom, canvas.Y + y * zoom, zoom, zoom);
						spriteBatch.Draw(TextureAssets.MagicPixel.Value, pixel, new Color(source.R, source.G, source.B, alpha));
					}
				}
			}
			if (settings.ShowGrid && zoom >= 4)
			{
				Color grid = new(0, 0, 0, 80);
				for (int x = 0; x <= document.Layout.Width; x += SkinCanvasProfile.GridStep)
					spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(canvas.X + x * zoom, canvas.Y, 1, canvas.Height), grid);
				for (int y = 0; y <= document.Layout.Height; y += SkinCanvasProfile.GridStep)
					spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(canvas.X, canvas.Y + y * zoom, canvas.Width, 1), grid);
			}
			DrawSelectedPartHighlight(spriteBatch, canvas, zoom, currentPose);
			DrawSelectionLayer(spriteBatch, canvas, zoom);
			if (shapeDragging)
			{
				foreach (var point in SkinEditorDrawing.GetShapePixels(settings.Tool, shapeStartX, shapeStartY, shapeEndX, shapeEndY, settings.ShapeFilled, document.Layout))
				{
					int visualX = settings.MirrorPreview ? document.Layout.Width - 1 - point.X : point.X;
					Color ghost = new(settings.Color.R, settings.Color.G, settings.Color.B, (byte)Math.Max(80, (int)settings.Color.A));
					spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(canvas.X + visualX * zoom, canvas.Y + point.Y * zoom, zoom, zoom), ghost);
				}
			}
			if (settings.ShowGroundLine)
				DrawGroundLine(spriteBatch, canvas, bounds, zoom);
			if (GripMode)
				DrawGrip(spriteBatch, canvas, bounds, zoom, currentPose);
		}

		private Vector2 GripPosition(Rectangle canvas, int zoom, SkinEditorPose currentPose)
		{
			int slot = SkinEditorDocument.GetAtlasSlot(SkinEditorPart.FrontArm, currentPose, settings.Gender);
			var hand = SkinEditorPreviewMotion.GetHandAnchor(slot);
			var grip = document.GetGrip(SkinWeaponGrip.PreviewFrame(currentPose));
			float x = hand.X + document.Layout.PadX + grip.X;
			float y = hand.Y + document.Layout.PadY + grip.Y;
			if (settings.MirrorPreview) x = document.Layout.Width - x;
			return new Vector2(canvas.X + x * zoom, canvas.Y + y * zoom);
		}

		private bool HandleGripInput(bool left, bool hovered)
		{
			SkinEditorPose current = pose();
			Vector2 mouse = SkinEditorInput.Mouse;
			if (!left || !ReferenceEquals(current, gripDragPose)) draggingGrip = false;
			if (left && !previousLeft && hovered &&
				Vector2.DistanceSquared(mouse, GripHandle(GripPosition(GetCanvasRectangle(), settings.Zoom, current), GetViewportBounds())) <= 121f)
			{
				draggingGrip = true;
				gripKeyboardFocus = true;
				gripDragPose = current;
				gripDragMouse = mouse;
				gripDragStart = document.GetGrip(SkinWeaponGrip.PreviewFrame(current));
			}
			else if (left && !previousLeft && hovered)
				gripKeyboardFocus = false;
			if (!draggingGrip) return false;
			Vector2 delta = (mouse - gripDragMouse) / settings.Zoom;
			if (settings.MirrorPreview) delta.X = -delta.X;
			document.SetGrip(SkinWeaponGrip.PreviewFrame(current), gripDragStart.X + (int)MathF.Round(delta.X), gripDragStart.Y + (int)MathF.Round(delta.Y));
			return true;
		}

		private void DrawGrip(SpriteBatch batch, Rectangle canvas, Rectangle bounds, int zoom, SkinEditorPose current)
		{
			int itemType = SkinPlayer.GetEditorPreviewWeaponType(current);
			Main.instance.LoadItem(itemType);
			Texture2D weapon = TextureAssets.Item[itemType].Value;
			int direction = settings.MirrorPreview ? -1 : 1;
			Vector2 position = GripPosition(canvas, zoom, current);
			Vector2 origin = SkinPlayer.GetPreviewWeaponOrigin(weapon, itemType, direction);
			batch.Draw(weapon, position, null, Color.White * 0.48f, SkinEditorPreviewMotion.GetCanvasGripRotation(current, direction),
				origin, zoom, direction < 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
			Texture2D dot = TextureAssets.MagicPixel.Value;
			// Large offsets can place the weapon outside the viewport. Keep a
			// draggable handle on the edge, without clamping the saved offset.
			Vector2 handle = GripHandle(position, bounds);
			int x = (int)handle.X, y = (int)handle.Y;
			batch.Draw(dot, new Rectangle(x - 9, y - 1, 19, 3), Color.Black);
			batch.Draw(dot, new Rectangle(x - 1, y - 9, 3, 19), Color.Black);
			batch.Draw(dot, new Rectangle(x - 8, y, 17, 1), Color.Cyan);
			batch.Draw(dot, new Rectangle(x, y - 8, 1, 17), Color.Cyan);
			SkinGripOffset offset = document.GetGrip(SkinWeaponGrip.PreviewFrame(current));
			string label = Language.GetTextValue("Mods.customskin.UI.GripOffset", offset.X, offset.Y);
			const float scale = 0.65f;
			float width = FontAssets.MouseText.Value.MeasureString(label).X * scale;
			if (width + 12 < bounds.Width)
				Utils.DrawBorderString(batch, label, new Vector2(bounds.X + 6, bounds.Y + 6), Color.Cyan, scale);
		}

		private static Vector2 GripHandle(Vector2 position, Rectangle bounds)
		{
			int x = Math.Min(10, bounds.Width / 2), y = Math.Min(10, bounds.Height / 2);
			return new Vector2(Math.Clamp(position.X, bounds.Left + x, bounds.Right - x),
				Math.Clamp(position.Y, bounds.Top + y, bounds.Bottom - y));
		}

		private void DrawGroundLine(SpriteBatch spriteBatch, Rectangle canvas, Rectangle bounds, int zoom)
		{
			int y = canvas.Y + document.Layout.GroundY * zoom;
			int left = Math.Max(canvas.Left, bounds.Left), right = Math.Min(canvas.Right, bounds.Right);
			if (y < bounds.Top || y >= bounds.Bottom || left >= right)
				return;
			Color color = new(255, 201, 112, 210);
			for (int x = canvas.Left; x < right; x += 12)
			{
				int start = Math.Max(x, left), end = Math.Min(x + 7, right);
				if (end > start)
					spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(start, y, end - start, 1), color);
			}
			string label = Language.GetTextValue("Mods.customskin.UI.CanvasGroundLabel");
			const float scale = 0.62f;
			float width = FontAssets.MouseText.Value.MeasureString(label).X * scale;
			if (right - left >= width + 12 && y + 20 < bounds.Bottom)
				Utils.DrawBorderString(spriteBatch, label, new Vector2(right - width - 5, y + 2), color, scale);
		}

		private void DrawSelectedPartHighlight(SpriteBatch spriteBatch, Rectangle canvas, int zoom, SkinEditorPose currentPose)
		{
			if (settings.OnlySelectedPart || !settings.HighlightSelectedPart)
				return;

			SkinEditorPart currentPart = part();
			if (cachedHighlightMask == null || !ReferenceEquals(cachedHighlightPose, currentPose) ||
				cachedHighlightGender != settings.Gender || cachedHighlightMirror != settings.MirrorPreview ||
				cachedHighlightPart != currentPart || cachedHighlightRevision != document.ContentRevision)
			{
				cachedHighlightMask = document.ComposeSelectedPart(currentPart, currentPose, settings.Gender, settings.MirrorPreview);
				cachedHighlightPose = currentPose;
				cachedHighlightGender = settings.Gender;
				cachedHighlightMirror = settings.MirrorPreview;
				cachedHighlightPart = currentPart;
				cachedHighlightRevision = document.ContentRevision;
			}

			byte[] mask = cachedHighlightMask;
			Texture2D pixel = TextureAssets.MagicPixel.Value;
			Color highlight = new(56, 230, 226, 245);
			int thickness = Math.Clamp(zoom / 4, 1, 2);
			for (int y = 0; y < document.Layout.Height; y++)
			{
				for (int x = 0; x < document.Layout.Width; x++)
				{
					if (!IsOpaque(mask, x, y))
						continue;
					int screenX = canvas.X + x * zoom;
					int screenY = canvas.Y + y * zoom;
					if (!IsOpaque(mask, x - 1, y))
						spriteBatch.Draw(pixel, new Rectangle(screenX, screenY, thickness, zoom), highlight);
					if (!IsOpaque(mask, x + 1, y))
						spriteBatch.Draw(pixel, new Rectangle(screenX + zoom - thickness, screenY, thickness, zoom), highlight);
					if (!IsOpaque(mask, x, y - 1))
						spriteBatch.Draw(pixel, new Rectangle(screenX, screenY, zoom, thickness), highlight);
					if (!IsOpaque(mask, x, y + 1))
						spriteBatch.Draw(pixel, new Rectangle(screenX, screenY + zoom - thickness, zoom, thickness), highlight);
				}
			}
		}

		private bool IsOpaque(byte[] pixels, int x, int y)
		{
			if ((uint)x >= document.Layout.Width || (uint)y >= document.Layout.Height)
				return false;
			return pixels[(y * document.Layout.Width + x) * 4 + 3] != 0;
		}

		private Rectangle GetViewportBounds()
		{
			Rectangle bounds = GetDimensions().ToRectangle();
			bounds.Width &= ~1; bounds.Height &= ~1;
			return bounds;
		}
		private Rectangle GetCanvasRectangle()
		{
			Rectangle bounds = GetViewportBounds();
			var origin = SkinEditorViewport.GetOrigin(bounds.X, bounds.Y, bounds.Width, bounds.Height,
				settings.Zoom, settings.CanvasPanX, settings.CanvasPanY, document.Layout);
			return new Rectangle((int)origin.X, (int)origin.Y, document.Layout.Width * settings.Zoom, document.Layout.Height * settings.Zoom);
		}
		private bool TryMousePixel(out int x, out int y) => TryMousePixel(settings.MirrorPreview, out x, out y);
		private bool TryMouseVisualPixel(out int x, out int y) => TryMousePixel(false, out x, out y);
		private bool TryMousePixel(bool mirror, out int x, out int y)
		{
			Rectangle bounds = GetViewportBounds(), drawnCanvas = GetCanvasRectangle();
			Vector2 mouse = SkinEditorInput.Mouse;
			x = (int)MathF.Floor((mouse.X - drawnCanvas.X) / settings.Zoom);
			y = (int)MathF.Floor((mouse.Y - drawnCanvas.Y) / settings.Zoom);
			if (!bounds.Contains(mouse.ToPoint()) || (uint)x >= document.Layout.Width || (uint)y >= document.Layout.Height)
				return false;
			if (mirror) x = document.Layout.Width - 1 - x;
			return true;
		}

		private void DrawSelectionLayer(SpriteBatch spriteBatch, Rectangle canvas, int zoom)
		{
			if (floatingSelection != null)
			{
				for (int y = 0; y < floatingSelection.Height; y++)
				{
					for (int x = 0; x < floatingSelection.Width; x++)
					{
						int destinationX = floatingSelection.DestinationX + x;
						int destinationY = floatingSelection.DestinationY + y;
						if ((uint)destinationX >= document.Layout.Width || (uint)destinationY >= document.Layout.Height)
							continue;
						SkinEditorColor color = floatingSelection.Pixels[y * floatingSelection.Width + x];
						if (color.A == 0) continue;
						Rectangle pixel = new(canvas.X + destinationX * zoom, canvas.Y + destinationY * zoom, zoom, zoom);
						spriteBatch.Draw(TextureAssets.MagicPixel.Value, pixel, new Color(color.R, color.G, color.B, color.A));
					}
				}
				DrawSelectionOutline(spriteBatch, canvas, zoom, floatingSelection.DestinationX, floatingSelection.DestinationY,
					floatingSelection.Width, floatingSelection.Height, new Color(255, 214, 64));
			}
			else if (selecting)
			{
				int left = Math.Min(selectionStartX, selectionEndX);
				int top = Math.Min(selectionStartY, selectionEndY);
				int width = Math.Abs(selectionEndX - selectionStartX) + 1;
				int height = Math.Abs(selectionEndY - selectionStartY) + 1;
				DrawSelectionOutline(spriteBatch, canvas, zoom, left, top, width, height, Color.White);
			}
		}

		private static void DrawSelectionOutline(SpriteBatch spriteBatch, Rectangle canvas, int zoom,
			int x, int y, int width, int height, Color color)
		{
			Rectangle requested = new(canvas.X + x * zoom, canvas.Y + y * zoom, width * zoom, height * zoom);
			Rectangle rectangle = Rectangle.Intersect(canvas, requested);
			if (rectangle.Width <= 0 || rectangle.Height <= 0) return;
			Texture2D pixel = TextureAssets.MagicPixel.Value;
			spriteBatch.Draw(pixel, new Rectangle(rectangle.X, rectangle.Y, rectangle.Width, 2), color);
			spriteBatch.Draw(pixel, new Rectangle(rectangle.X, rectangle.Bottom - 2, rectangle.Width, 2), color);
			spriteBatch.Draw(pixel, new Rectangle(rectangle.X, rectangle.Y, 2, rectangle.Height), color);
			spriteBatch.Draw(pixel, new Rectangle(rectangle.Right - 2, rectangle.Y, 2, rectangle.Height), color);
		}

		private void DrawLine(int fromX, int fromY, int toX, int toY, SkinEditorColor color)
		{
			if (fromX < 0 || fromY < 0)
			{
				document.ApplyPixel(toX, toY, color);
				return;
			}
			int dx = Math.Abs(toX - fromX), sx = fromX < toX ? 1 : -1;
			int dy = -Math.Abs(toY - fromY), sy = fromY < toY ? 1 : -1;
			int error = dx + dy;
			while (true)
			{
				document.ApplyPixel(fromX, fromY, color);
				if (fromX == toX && fromY == toY) break;
				int twice = error * 2;
				if (twice >= dy) { error += dy; fromX += sx; }
				if (twice <= dx) { error += dx; fromY += sy; }
			}
		}

		private void FinishStroke()
		{
			drawing = false;
			lastPixelX = lastPixelY = -1;
			if (document.CommitStroke()) changed();
		}

		private sealed class FloatingSelection
		{
			public required SkinEditorPart Part { get; init; }
			public required SkinEditorPose SourcePose { get; init; }
			public required SkinEditorGender Gender { get; init; }
			public required bool SourceMirror { get; init; }
			public required bool Move { get; init; }
			public required int SourceX { get; init; }
			public required int SourceY { get; init; }
			public required int Width { get; init; }
			public required int Height { get; init; }
			public required SkinEditorColor[] Pixels { get; init; }
			public int DestinationX { get; set; }
			public int DestinationY { get; set; }
		}
	}
}
