using System.Collections.Generic;

namespace customskin.Common.Skins
{
	public sealed class SkinEditorSettings
	{
		// Missing JSON property identifies legacy projects. New projects are stamped explicitly.
		public const int CurrentLayoutRevision = 1;
		public const float MinimumPreviewScale = 1f;
		public const float MaximumPreviewScale = 32f;
		public const float DefaultPreviewScale = 2f;
		public const float PreviewScaleStep = 0.5f;
		public int LayoutRevision { get; set; }

		public static SkinEditorSettings CreateDefault()
			=> new() { LayoutRevision = CurrentLayoutRevision };

		public static float ClampPreviewScale(float value)
			=> float.IsFinite(value) ? System.Math.Clamp(value, MinimumPreviewScale, MaximumPreviewScale) : DefaultPreviewScale;

		public void AdjustPreviewScale(int direction)
		{
			if (direction == 0) return;
			PreviewScale = ClampPreviewScale(ClampPreviewScale(PreviewScale) + System.Math.Sign(direction) * PreviewScaleStep);
		}

		/// <summary>Reset old workspace layouts once, without changing artwork or drawing preferences.</summary>
		public void UpgradeLayout()
		{
			if (LayoutRevision >= CurrentLayoutRevision) return;
			FramePanelWidth = 180;
			PreviewX = PreviewY = 1;
			PreviewWidth = 140; PreviewHeight = 144; PreviewScale = DefaultPreviewScale;
			PreviewMinimized = false;
			PartWindowX = PartWindowY = 0;
			PartWindowWidth = 168; PartWindowHeight = 222;
			PartWindowMinimized = false;
			LayoutRevision = CurrentLayoutRevision;
		}

		public int PoseIndex { get; set; }
		public SkinEditorPart Part { get; set; } = SkinEditorPart.Head;
		public SkinEditorGender Gender { get; set; } = SkinEditorGender.Male;
		public SkinEditorTool Tool { get; set; } = SkinEditorTool.Pencil;
		public int Zoom { get; set; } = 8;
		public float CanvasPanX { get; set; }
		public float CanvasPanY { get; set; }
		public bool ShapeFilled { get; set; }
		public float ColorPanelWidth { get; set; } = 220f;
		public float FramePanelWidth { get; set; } = 180f;
		public float PreviewX { get; set; } = 1f;
		public float PreviewY { get; set; } = 1f;
		public float PreviewWidth { get; set; } = 140f;
		public float PreviewHeight { get; set; } = 144f;
		public float PreviewScale { get; set; } = DefaultPreviewScale;
		public bool PreviewMinimized { get; set; }
		public float PartWindowX { get; set; }
		public float PartWindowY { get; set; }
		public float PartWindowWidth { get; set; } = 168f;
		public float PartWindowHeight { get; set; } = 222f;
		public bool PartWindowMinimized { get; set; }
		public bool ReferenceExpanded { get; set; }
		public bool ShowGrid { get; set; } = true;
		public bool ShowGroundLine { get; set; } = true;
		public bool ShowBackground { get; set; } = true;
		public bool MirrorPreview { get; set; }
		public bool OnlySelectedPart { get; set; } = true;
		public bool HighlightSelectedPart { get; set; } = true;
		public byte ColorR { get; set; } = 255;
		public byte ColorG { get; set; } = 255;
		public byte ColorB { get; set; } = 255;
		public byte ColorA { get; set; } = 255;
		public bool ReferenceVisible { get; set; } = true;
		public byte ReferenceOpacity { get; set; } = 128;
		public List<SkinReferenceFrameSettings> ReferenceFrames { get; set; } = new();

		public SkinEditorColor Color
		{
			get => new(ColorR, ColorG, ColorB, ColorA);
			set { ColorR = value.R; ColorG = value.G; ColorB = value.B; ColorA = value.A; }
		}

		public SkinReferenceFrameSettings GetReferenceFrame(int poseIndex)
		{
			while (ReferenceFrames.Count <= poseIndex)
				ReferenceFrames.Add(new SkinReferenceFrameSettings());
			return ReferenceFrames[poseIndex];
		}
	}

	public sealed class SkinReferenceFrameSettings
	{
		public int OffsetX { get; set; }
		public int OffsetY { get; set; }
		public bool Mirror { get; set; }
		public bool Visible { get; set; } = true;
	}

}
