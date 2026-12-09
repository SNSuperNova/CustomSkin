using customskin.Common.Skins;
using customskin.Common.Networking;
using customskin.Config;
using customskin.Content.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace customskin.Common.Players
{
	public sealed class SkinPlayer : ModPlayer
	{
		private const int SelectionDataVersion = 1;
		private const int EditorPreviewWeaponType = ItemID.GoldBroadsword;
		private const int StellarTuneItemType = 4715; // Stellar Tune (星星吉他)
		private readonly HashSet<string> loggedBodyDrawEntries = new(StringComparer.Ordinal);
		private readonly HashSet<(string Hash, int Item, LiveWeaponGripTrack Track, int Frame)> loggedLiveGripFrames = new();
		private SkinEditorPose? currentEditorPreviewPose;
		internal static bool ShowsEditorPreviewWeapon(string state)
			=> string.Equals(state, "weapon-arm", StringComparison.Ordinal) ||
				string.Equals(state, "body-action", StringComparison.Ordinal);

		internal bool IsManagerPreview { get; set; }
		internal bool IsCreatorPreview { get; set; }
		internal bool IsEditorActionPreview { get; set; }
		// Selector thumbnails are deliberately independent of every selected skin.
		internal bool IsVanillaAnimationPreview { get; set; }
		internal string VanillaPreviewState { get; set; } = "idle";
		internal int VanillaPreviewWeaponType { get; set; } = EditorPreviewWeaponType;
		private bool IsVanillaSwingThumbnail => IsVanillaAnimationPreview && VanillaPreviewState == "body-action";
		internal string? ManagerPreviewSkinHash { get; set; }
		// These references belong only to isolated browser clones. The UI owns the
		// textures and must release them when the project thumbnail leaves view.
		internal SkinTextureSystem.TextureSet? BrowserPreviewTextures { get; set; }
		internal string? ManagerPreviewState { get; set; }
		internal string? EditorPreviewKey { get; set; }
		internal string EditorPreviewState { get; set; } = "idle";
		internal WeaponArmExample EditorWeaponArmExample { get; set; }
		internal bool EditorPreviewDownwardStaff { get; set; }
		internal bool EditorPreviewAimUp { get; set; }
		internal ulong EditorPreviewStartedAt { get; set; }
		private float WeaponArmAim => SkinEditorPreviewMotion.WeaponArmAim(EditorPreviewAimUp);
		private WeaponPreviewTick currentWeaponTick;
		private int EditorPreviewItemType => GetEditorPreviewWeaponType(EditorPreviewState, EditorWeaponArmExample, EditorPreviewDownwardStaff);
		internal Func<int, SkinGripOffset>? EditorGrip { get; set; }
		internal bool CoreAccessoryVisible { get; set; }
		internal bool HasCharacterSelectionRecord { get; private set; }
		internal string? SelectedSkinHash { get; private set; }

		public override void SaveData(TagCompound tag)
		{
			tag["selectionVersion"] = SelectionDataVersion;
			if (SelectedSkinHash != null)
				tag["selectedSkinHash"] = SelectedSkinHash;
		}

		public override void LoadData(TagCompound tag)
		{
			HasCharacterSelectionRecord = tag.GetInt("selectionVersion") >= SelectionDataVersion;
			string hash = tag.GetString("selectedSkinHash");
			SelectedSkinHash = SkinNetworkResource.IsValidHash(hash) ? hash : null;
		}

		public override void OnEnterWorld()
		{
			if (!Main.dedServ && Player.whoAmI == Main.myPlayer && ReferenceEquals(Player, Main.LocalPlayer))
				ModContent.GetInstance<SkinRepositorySystem>().ApplyCharacterSelection(this);
		}

		internal void SetSelectedSkinHash(string? hash)
		{
			if (hash != null && !SkinNetworkResource.IsValidHash(hash))
				throw new SkinPackageException("selection.hash", "Character skin selection hash is invalid.");
			SelectedSkinHash = hash;
			HasCharacterSelectionRecord = true;
		}

		public override void ResetEffects()
		{
			CoreAccessoryVisible = false;
		}

		public override void FrameEffects()
		{
			if (ShouldApplySkin())
				ApplyTemplateSlots();
		}

		public override void DrawEffects(PlayerDrawSet drawInfo, ref float r, ref float g, ref float b, ref float a, ref bool fullBright)
		{
			if (IsVanillaAnimationPreview) fullBright = true;
		}

		public override void ModifyDrawInfo(ref PlayerDrawSet drawInfo)
		{
			if (IsVanillaAnimationPreview)
			{
				ApplyPreviewAnimationFrame(ref drawInfo);
				return;
			}
			if (ShouldApplySkin())
			{
				ApplyTemplateSlots();
				if (IsManagerPreview)
					ApplyPreviewAnimationFrame(ref drawInfo);
				else
					ApplyLiveWeaponGrip(ref drawInfo);
			}
		}

		private void ApplyPreviewAnimationFrame(ref PlayerDrawSet drawInfo)
		{
			// Terraria runs at 60 updates per second. Six ticks per displayed pose
			// gives the preview the same 10 FPS cadence used by the normal player
			// animation at its representative movement speed, while still leaving
			// every atlas pose visible long enough to inspect.
			const int ticksPerPose = 6;
			IReadOnlyList<SkinEditorPose> poses = IsVanillaAnimationPreview
				? SkinEditorAnimationGroups.Get(VanillaPreviewState)
				: IsEditorActionPreview
				? GetEditorPreviewPoses()
				: ManagerPreviewState != null
				? SkinEditorAnimationGroups.Get(ManagerPreviewState)
				: SkinEditorDocument.Poses;
			if (poses.Count == 0)
				poses = SkinEditorDocument.Poses;
			bool nativeWeaponPreview = IsVanillaSwingThumbnail || (IsEditorActionPreview && ShowsEditorPreviewWeapon(EditorPreviewState));
			bool nativeGuitarPreview = IsEditorActionPreview && EditorPreviewState == "weapon-arm" &&
				EditorWeaponArmExample == WeaponArmExample.StellarTune;
			bool bodyActionPreview = IsVanillaSwingThumbnail || (IsEditorActionPreview && EditorPreviewState == "body-action");
			WeaponPreviewTick weaponTick = default;
			int frameIndex = (int)((Main.GameUpdateCount / ticksPerPose) % (ulong)poses.Count);
			if (nativeWeaponPreview)
			{
				Item weapon = GetPreviewWeapon();
				ulong now = Main.GameUpdateCount;
				ulong elapsed = IsVanillaSwingThumbnail ? now : now >= EditorPreviewStartedAt ? now - EditorPreviewStartedAt : 0;
				weaponTick = nativeGuitarPreview
					? SkinEditorAnimationGroups.GetGuitarPreviewTick(elapsed, weapon.useAnimation, weapon.useTime)
					: SkinEditorAnimationGroups.GetWeaponPreviewTick(elapsed, weapon.useAnimation, weapon.useTime, poses.Count);
				frameIndex = bodyActionPreview
					? SkinEditorPreviewMotion.GetBodyActionPreviewFrame(EditorPreviewDownwardStaff, weaponTick.AnimationRemaining, weapon.useAnimation)
					: weaponTick.FrameIndex;
			}
			SkinEditorPose pose = poses[frameIndex];
			if (IsEditorActionPreview || IsVanillaAnimationPreview)
				currentEditorPreviewPose = pose;
			Player previewPlayer = drawInfo.drawPlayer;

			previewPlayer.bodyFrame.Y = pose.BodyFrame * previewPlayer.bodyFrame.Height;
			previewPlayer.legFrame.Y = pose.LegFrame * previewPlayer.legFrame.Height;

			// PlayerDrawSet.CreateCompositeData runs before ModifyDrawInfo and has
			// already cached the torso, shoulders, and arm source rectangles. Updating
			// Player.bodyFrame alone therefore cannot animate composite armor in a
			// UICharacter preview. Drive those cached rectangles from the same frozen
			// authoring contract so every visible pose actually reaches the renderer.
			SkinEditorGender gender = previewPlayer.Male ? SkinEditorGender.Male : SkinEditorGender.Female;
			drawInfo.compTorsoFrame = CompositeBodyFrame(SkinEditorDocument.GetAtlasSlot(SkinEditorPart.Torso, pose, gender));
			drawInfo.compFrontShoulderFrame = CompositeBodyFrame(SkinEditorDocument.GetAtlasSlot(SkinEditorPart.FrontShoulder, pose, gender));
			drawInfo.compBackShoulderFrame = CompositeBodyFrame(SkinEditorDocument.GetAtlasSlot(SkinEditorPart.BackShoulder, pose, gender));
			drawInfo.compFrontArmFrame = CompositeBodyFrame(SkinEditorDocument.GetAtlasSlot(SkinEditorPart.FrontArm, pose, gender));
			drawInfo.compBackArmFrame = CompositeBodyFrame(SkinEditorDocument.GetAtlasSlot(SkinEditorPart.BackArm, pose, gender));
			drawInfo.compShoulderOverFrontArm = SkinEditorDocument.IsShoulderOverFrontArm(pose);

			// Clear any composite-arm state left on UICharacter's cloned player,
			// then explicitly exercise all four weapon arm atlas poses as the full
			// 29-pose authoring contract is traversed.
			previewPlayer.SetCompositeArmFront(false, Player.CompositeArmStretchAmount.None, 0f);
			previewPlayer.SetCompositeArmBack(false, Player.CompositeArmStretchAmount.None, 0f);
			if (pose.State == "weapon-arm" && !nativeGuitarPreview)
			{
				Player.CompositeArmStretchAmount stretch = pose.ExplicitFrontArm switch
				{
					7 => Player.CompositeArmStretchAmount.Full,
					16 => Player.CompositeArmStretchAmount.ThreeQuarters,
					25 => Player.CompositeArmStretchAmount.Quarter,
					_ => Player.CompositeArmStretchAmount.None
				};
				// Composite sprites are drawn downward before rotation. Turn the
				// arms up and forward, using the same aim as the held weapon.
				float rotation = WeaponArmAim - MathHelper.PiOver2;
				previewPlayer.SetCompositeArmFront(true, stretch, rotation);
				previewPlayer.SetCompositeArmBack(true, stretch, rotation);
				drawInfo.compositeFrontArmRotation = rotation;
				drawInfo.compositeBackArmRotation = rotation;
			}

			if (nativeWeaponPreview)
				ApplyNativeWeaponPreview(ref drawInfo, pose, weaponTick, nativeGuitarPreview);
			else if (IsEditorActionPreview)
				previewPlayer.itemAnimation = previewPlayer.itemTime = 0;
		}

		private Item? previewWeapon;
		private Item? guitarPoseItem;

		private Item GetPreviewWeapon()
		{
			int itemType = IsVanillaSwingThumbnail ? VanillaPreviewWeaponType : EditorPreviewItemType;
			if (previewWeapon?.type != itemType)
			{
				previewWeapon = new Item();
				previewWeapon.SetDefaults(itemType);
				Main.instance.LoadItem(itemType);
			}
			return previewWeapon;
		}

		private void ApplyNativeWeaponPreview(ref PlayerDrawSet drawInfo, SkinEditorPose pose, WeaponPreviewTick tick, bool nativeGuitarPreview)
		{
			Player player = drawInfo.drawPlayer;
			Item weapon = GetPreviewWeapon();
			player.itemAnimationMax = Math.Max(1, weapon.useAnimation);
			player.itemTimeMax = Math.Max(1, weapon.useTime);
			player.itemAnimation = tick.AnimationRemaining;
			player.itemTime = tick.ItemTimeRemaining;
			player.itemRotation = EditorPreviewDownwardStaff ? SkinEditorPreviewMotion.DownwardStaffAim
				: pose.State == "weapon-arm" ? WeaponArmAim : 0f;
			player.itemLocation = player.Center;
			Main.GetItemDrawFrame(weapon.type, out _, out Rectangle itemFrame);
			// Run only the native use-style pose calculation on the UI clone.
			// Never drive the actual item update, firing, or combat from a draw call.
			// The gun uses the seeded aim; the guitar has a body-relative location
			// and its own rotation. Neither should be snapped to an authored hand.
			int gripFrame = SkinWeaponGrip.PreviewFrame(pose);
			if (nativeGuitarPreview)
			{
				player.isPettingAnimal = false;
				player.pulley = false;
				if (tick.AnimationRemaining == 0)
					ApplyVanillaHoldStyle(player, 0f, weapon, itemFrame);
				else
					// Use the shared guitar pose without Stellar Tune's item-ID-specific world dust.
					ApplyVanillaUseStyle(player, 0f, guitarPoseItem ??= new Item { useStyle = ItemUseStyleID.Guitar }, itemFrame);
				// ModifyDrawInfo is after the game's first composite-data pass. Rebuild
				// it now so each hand uses its own native sprite, pivot and rotation.
				RebuildVanillaCompositeData(ref drawInfo);
				Rectangle front = drawInfo.compFrontArmFrame;
				int slot = front.Y / SkinEditorDocument.CellHeight * 9 + front.X / SkinEditorDocument.CellWidth;
				int armFrame = SkinWeaponGrip.WeaponArmFrame(slot);
				if (armFrame != 0)
					gripFrame = SkinWeaponGrip.FrameCount + armFrame;
			}
			else
				ApplyVanillaUseStyle(player, 0f, weapon, itemFrame);
			currentWeaponTick = tick;
			drawInfo.heldItem = weapon; // UICharacter suppresses the clone's normal held-item slot.
			if (pose.State == "body-action" && weapon.useStyle == ItemUseStyleID.Swing)
			{
				drawInfo.ItemLocation = drawInfo.Position - player.position + GetSmoothedSwingLocation(player, weapon, itemFrame);
				return;
			}
			drawInfo.ItemLocation = drawInfo.Position + (player.itemLocation - player.position);
			if (EditorGrip != null)
			{
				SkinGripOffset authored = SkinWeaponGrip.ForDirection(EditorGrip(gripFrame), player.direction);
				drawInfo.ItemLocation += new Vector2(authored.X, authored.Y * player.gravDir);
			}
		}

		private Vector2 GetSmoothedSwingLocation(Player player, Item weapon, Rectangle itemFrame)
		{
			int remaining = player.itemAnimation, duration = player.itemAnimationMax;
			float rotation = player.itemRotation;
			var (from, to, blend) = SkinEditorPreviewMotion.GetBroadswordPreviewBlend(remaining, duration);
			int nativeFrame = SkinEditorPreviewMotion.GetBroadswordPreviewFrame(remaining, duration);
			Vector2 nativeLocation = player.itemLocation;
			Vector2 position = blend <= 0f ? Sample(from) : blend >= 1f ? Sample(to)
				: Vector2.Lerp(Sample(from), Sample(to), blend);
			// Only the position is blended. Restore the exact native blade angle and
			// timer for the actual held-item draw, including at frame boundaries.
			player.itemAnimation = remaining;
			player.itemRotation = rotation;
			player.itemLocation = position;
			return position;

			Vector2 Sample(int phase)
			{
				Vector2 location = nativeLocation;
				if (phase != nativeFrame)
				{
					player.itemAnimation = phase == 0 ? duration : phase == 1 ? Math.Max(1, duration / 2) : 1;
					player.itemRotation = 0f;
					player.itemLocation = player.Center;
					ApplyVanillaUseStyle(player, 0f, weapon, itemFrame);
					location = player.itemLocation;
				}
				if (EditorGrip != null)
				{
					SkinGripOffset grip = SkinWeaponGrip.ForDirection(EditorGrip(phase + 1), player.direction);
					location += new Vector2(grip.X, grip.Y * player.gravDir);
				}
				return location;
			}
		}

		// Use Terraria's own pose calculation without invoking other mods' gameplay
		// hooks on the detached preview player. This exact signature is in 1.4.4 tML.
		[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "ItemCheck_ApplyUseStyle_Inner")]
		private static extern void ApplyVanillaUseStyle(Player player, float mountOffset, Item item, Rectangle itemFrame);

		[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "ItemCheck_ApplyHoldStyle_Inner")]
		private static extern void ApplyVanillaHoldStyle(Player player, float mountOffset, Item item, Rectangle itemFrame);

		[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CreateCompositeData")]
		private static extern void RebuildVanillaCompositeData(ref PlayerDrawSet drawInfo);

		private IReadOnlyList<SkinEditorPose> GetEditorPreviewPoses()
			=> EditorPreviewState == "weapon-arm"
				? SkinEditorAnimationGroups.GetWeaponArmPreview(EditorWeaponArmExample)
				: SkinEditorAnimationGroups.Get(EditorPreviewState);

		private static Rectangle CompositeBodyFrame(int slot)
			=> new((slot % 9) * SkinEditorDocument.CellWidth, (slot / 9) * SkinEditorDocument.CellHeight,
				SkinEditorDocument.CellWidth, SkinEditorDocument.CellHeight);

		public override void TransformDrawData(ref PlayerDrawSet drawInfo)
		{
			if (IsVanillaAnimationPreview)
			{
				if (IsVanillaSwingThumbnail)
				{
					// The native held-item layer already drew the interpolated sword.
					// Keep it bright in the menu without drawing a second sword.
					Texture2D sword = TextureAssets.Item[VanillaPreviewWeaponType].Value;
					for (int index = 0; index < drawInfo.DrawDataCache.Count; index++)
					{
						DrawData data = drawInfo.DrawDataCache[index];
						if (!ReferenceEquals(data.texture, sword)) continue;
						data.color = Color.White;
						data.shader = 0;
						drawInfo.DrawDataCache[index] = data;
					}
				}
				else
					EnsureVanillaPreviewWeapon(ref drawInfo);
				return;
			}
			if (!ShouldApplySkin())
				return;

			SkinTextureSystem.TextureSet? runtime = GetRuntimeTextures();
			if (runtime == null)
				return;

			Texture2D templateHead = TextureAssets.ArmorHead[SkinTemplateSystem.HeadSlot].Value;
			Texture2D templateBody = TextureAssets.ArmorBodyComposite[SkinTemplateSystem.BodySlot].Value;
			Texture2D templateLegs = TextureAssets.ArmorLeg[SkinTemplateSystem.LegsSlot].Value;

			for (int index = 0; index < drawInfo.DrawDataCache.Count; index++)
			{
				DrawData data = drawInfo.DrawDataCache[index];
				string? bodyTextureOrigin = null;
				if (ReferenceEquals(data.texture, templateHead))
					data.texture = runtime.Head;
				else if (ReferenceEquals(data.texture, templateBody))
				{
					data.texture = runtime.Body;
					bodyTextureOrigin = "composite-template-replaced";
				}
				else if (ReferenceEquals(data.texture, templateLegs))
					data.texture = runtime.Legs;
				else if (ReferenceEquals(data.texture, runtime.Body))
					bodyTextureOrigin = "runtime-before-transform";
				else
					continue;

				if (runtime.Layout.IsExpanded &&
					(data.sourceRect is not Rectangle nativeFrame ||
					!ExpandSkinFrame(ref data, nativeFrame, runtime.Layout, ReferenceEquals(data.texture, runtime.Body))))
				{
					drawInfo.DrawDataCache.RemoveAt(index--);
					continue;
				}

				// UICharacter clones the world player and can carry black lighting/dye
				// multipliers into its off-screen preview. The manager preview is an
				// unlit skin inspection surface, so only its replacement layers use
				// neutral color and no armor dye shader.
				if (IsManagerPreview)
				{
					data.color = Color.White;
					data.shader = 0;
				}

				drawInfo.DrawDataCache[index] = data;

				if (bodyTextureOrigin != null)
				{
					string source = data.sourceRect?.ToString() ?? "none";
					string diagnosticKey = $"{DrawContextName}:{runtime.Hash}:{bodyTextureOrigin}:{source}:{data.color}:{data.shader}";
					if (loggedBodyDrawEntries.Add(diagnosticKey))
					{
						ModContent.GetInstance<CustomSkinMod>().Logger.Info(
							$"Final body draw context={DrawContextName}:{runtime.Hash}, origin={bodyTextureOrigin}, " +
							$"source={source}, color={data.color}, shader={data.shader}, playerBody={Player.body}");
					}
				}
			}

			// UICharacter can rebuild part of its cloned player's vanilla draw cache
			// when the window loses focus. Equipment hide flags are not consistently
			// honored in that inactive preview pass, leaving skin, hair, clothing, or
			// accessories visible through transparent CustomSkin pixels. Manager and
			// creator previews are skin inspection surfaces, so retain only the three
			// runtime atlas textures after all template references have been replaced.
			if (IsManagerPreview)
			{
				int previewItem = EditorPreviewItemType;
				DrawData? heldWeapon = null;
				for (int index = drawInfo.DrawDataCache.Count - 1; index >= 0; index--)
				{
					Texture2D texture = drawInfo.DrawDataCache[index].texture;
					bool keepEditorWeapon = IsEditorActionPreview && TextureAssets.Item[previewItem].IsLoaded &&
						ReferenceEquals(texture, TextureAssets.Item[previewItem].Value);
					if (keepEditorWeapon)
					{
						DrawData unlit = drawInfo.DrawDataCache[index];
						unlit.color = Color.White;
						unlit.shader = 0;
						drawInfo.DrawDataCache[index] = unlit;
						heldWeapon = unlit;
					}
					if (!ReferenceEquals(texture, runtime.Head) &&
						!ReferenceEquals(texture, runtime.Body) &&
						!ReferenceEquals(texture, runtime.Legs) &&
						!keepEditorWeapon)
					{
						drawInfo.DrawDataCache.RemoveAt(index);
					}
				}
				if (heldWeapon is DrawData weapon && currentWeaponTick.AnimationRemaining > 0 &&
					(EditorPreviewDownwardStaff || (EditorPreviewState == "weapon-arm" && EditorWeaponArmExample == WeaponArmExample.StellarTune)))
					DrawPreviewShot(ref drawInfo, weapon, EditorPreviewDownwardStaff ? SkinEditorPreviewMotion.DownwardStaffAim : WeaponArmAim);
			}
			else
			{
				// Do not hide PlayerDrawLayers.Skin as a whole: composite armor arms
				// also pass through that layer and have already been replaced with
				// runtime.Body above. Remove only draw data that still references the
				// active vanilla skin variant. This suppresses inactive-window body/leg
				// leakage without deleting CustomSkin hands, held items, or accessories.
				for (int index = drawInfo.DrawDataCache.Count - 1; index >= 0; index--)
				{
					if (IsVanillaPlayerTexture(drawInfo.DrawDataCache[index].texture, Player.skinVariant))
						drawInfo.DrawDataCache.RemoveAt(index);
				}
			}
		}

		private void DrawPreviewShot(ref PlayerDrawSet drawInfo, DrawData weapon, float aim)
		{
			Item item = GetPreviewWeapon();
			if (item.shoot <= ProjectileID.None || item.shoot >= ProjectileLoader.ProjectileCount) return;
			Main.instance.LoadProjectile(item.shoot);
			Texture2D texture = TextureAssets.Projectile[item.shoot].Value;
			Rectangle frame = texture.Frame(1, Math.Max(1, Main.projFrames[item.shoot]));
			int cadence = Math.Max(1, item.useAnimation);
			int ticks = cadence - currentWeaponTick.AnimationRemaining;
			// Render the vanilla projectile sprite as a short UI-only shot. Its
			// lifetime and spacing are deliberately bounded by the preview pane.
			float phase = Math.Clamp(ticks / (float)cadence, 0f, 1f);
			Vector2 scale = weapon.scale;
			Vector2 ahead = new(MathF.Cos(aim), MathF.Sin(aim));
			Rectangle weaponFrame = weapon.sourceRect ?? weapon.texture.Bounds;
			Vector2 position = EditorPreviewDownwardStaff
				? TransformDrawPoint(weapon, new Vector2(weaponFrame.Width - 2, 2)) + ahead * phase * 49f * scale
				: weapon.position + ahead * (16f + phase * 49f) * scale;
			drawInfo.DrawDataCache.Add(new DrawData(texture, position, frame, Color.White * (1f - 0.7f * phase),
				phase * MathHelper.TwoPi, frame.Size() * 0.5f, scale * 0.78f, SpriteEffects.None, 0));
		}

		// Preserve the native frame's location, including mirrored and rotated arms.
		// Only skin DrawData is changed; unrelated layers retain vanilla alignment.
		private static bool ExpandSkinFrame(ref DrawData data, Rectangle nativeFrame, SkinCanvasProfile layout, bool body)
		{
			if (!layout.TryExpandFrame(nativeFrame.X, nativeFrame.Y, nativeFrame.Width, nativeFrame.Height, body, out SkinExpandedFrame frame))
				return false;
			data.sourceRect = new Rectangle(frame.X, frame.Y, frame.Width, frame.Height);
			var offset = frame.OriginOffset((data.effect & SpriteEffects.FlipHorizontally) != 0, (data.effect & SpriteEffects.FlipVertically) != 0);
			data.origin += new Vector2(offset.X, offset.Y);
			return true;
		}

		internal static int GetEditorPreviewWeaponType(SkinEditorPose pose)
			=> GetEditorPreviewWeaponType(pose.State, SkinEditorAnimationGroups.ExampleFor(pose), SkinEditorPreviewMotion.IsDownwardStaffPose(pose));

		internal static int GetEditorPreviewWeaponType(string state, WeaponArmExample example = WeaponArmExample.Megashark, bool downwardStaff = false)
			=> state != "weapon-arm" ? (downwardStaff ? ItemID.AmethystStaff : EditorPreviewWeaponType) : example switch
			{
				WeaponArmExample.StellarTune => StellarTuneItemType,
				_ => ItemID.Megashark
			};

		internal static Vector2 GetPreviewWeaponOrigin(Texture2D texture, int itemType, int direction)
		{
			float x = itemType switch
			{
				ItemID.Megashark => texture.Width * 0.3f,
				StellarTuneItemType => texture.Width * 0.36f,
				_ => 2f
			};
			float y = itemType is ItemID.Megashark or StellarTuneItemType ? texture.Height * 0.72f : texture.Height - 2f;
			return new Vector2(direction >= 0 ? x : texture.Width - x, y);
		}

		private void EnsureVanillaPreviewWeapon(ref PlayerDrawSet drawInfo)
		{
			SkinEditorPose? pose = currentEditorPreviewPose;
			if (pose == null || !ShowsEditorPreviewWeapon(VanillaPreviewState))
				return;
			// UICharacter intentionally blanks HeldItem while drawing. Use the native
			// arm draw entry so the demonstration still follows the actual hand.
			Texture2D weapon = TextureAssets.Item[VanillaPreviewWeaponType].Value;
			SkinEditorGender gender = drawInfo.drawPlayer.Male ? SkinEditorGender.Male : SkinEditorGender.Female;
			int slot = SkinEditorDocument.GetAtlasSlot(SkinEditorPart.FrontArm, pose, gender);
			Rectangle frame = CompositeBodyFrame(slot);
			for (int index = drawInfo.DrawDataCache.Count - 1; index >= 0; index--)
			{
				DrawData arm = drawInfo.DrawDataCache[index];
				if (arm.sourceRect != frame || !IsVanillaPlayerTexture(arm.texture, Player.skinVariant))
					continue;
				Vector2 origin = GetPreviewWeaponOrigin(weapon, VanillaPreviewWeaponType, 1);
				var anchor = SkinEditorPreviewMotion.GetHandAnchor(slot);
				Vector2 position = TransformDrawPoint(arm, new Vector2(anchor.X, anchor.Y));
				float rotation = SkinEditorPreviewMotion.GetWeaponRotation(pose, 1);
				drawInfo.DrawDataCache.Add(new DrawData(weapon, position, null, Color.White, rotation, origin, arm.scale,
					SpriteEffects.None, 0));
				break;
			}
		}

		private void ApplyLiveWeaponGrip(ref PlayerDrawSet drawInfo)
		{
			if (Player.itemAnimation <= 0 || drawInfo.shadow != 0f)
				return;
			SkinTextureSystem.TextureSet? textures = GetRuntimeTextures();
			if (textures?.GripOffsets == null && textures?.WeaponArmGripOffsets == null) return;
			Item item = drawInfo.heldItem;
			// No held-item sprite exists for projectile-only weapons. Their projectiles
			// own their rendering; don't move projectile positions or aim as a fallback.
			if (item == null || item.IsAir || item.damage <= 0 || item.noUseGraphic)
				return;
			Rectangle arm = drawInfo.compFrontArmFrame;
			int slot = arm.Width == SkinCanvasProfile.NativeWidth && arm.Height == SkinCanvasProfile.NativeHeight
				? arm.Y / SkinCanvasProfile.NativeHeight * 9 + arm.X / SkinCanvasProfile.NativeWidth : -1;
			if (slot == -1 && Player.compositeFrontArm.enabled)
				slot = Player.compositeFrontArm.stretch switch
				{
					Player.CompositeArmStretchAmount.Full => 7,
					Player.CompositeArmStretchAmount.ThreeQuarters => 16,
					Player.CompositeArmStretchAmount.Quarter => 25,
					_ => 34
				};
			int body = Player.bodyFrame.Height > 0 ? Player.bodyFrame.Y / Player.bodyFrame.Height : 0;
			LiveWeaponGripTrack track = GetLiveWeaponGripTrack(item);
			int frame = SkinWeaponGrip.ResolveLiveFrame(track, slot, body, Player.itemAnimation, Player.itemAnimationMax);
			SkinGripOffset authored = SkinWeaponGrip.ResolveLiveOffset(track, frame, textures?.GripOffsets, textures?.WeaponArmGripOffsets);
			SkinGripOffset grip = SkinWeaponGrip.ForDirection(authored, Player.direction);
			if (textures != null && ReferenceEquals(Player, Main.LocalPlayer) && loggedLiveGripFrames.Count < 96 &&
				loggedLiveGripFrames.Add((textures.Hash, item.type, track, frame)))
			{
				ModContent.GetInstance<CustomSkinMod>().Logger.Info(
					$"Live grip: skin={textures.Hash[..8]}, item={item.type}, track={track}, frame={frame}, arm={slot}, body={body}, offset=({grip.X},{grip.Y * Player.gravDir}).");
			}
			if (grip == default) return;
			// Modify the draw-set copy before the vanilla held-item layer builds
			// its sprite. Player.itemLocation, swing angle, and hitboxes are untouched.
			Vector2 offset = new(grip.X, grip.Y * Player.gravDir);
			drawInfo.ItemLocation += offset;
		}

		private static LiveWeaponGripTrack GetLiveWeaponGripTrack(Item item)
			=> item.type switch
			{
				StellarTuneItemType => LiveWeaponGripTrack.AllArms,
				_ when item.useStyle == ItemUseStyleID.Swing => LiveWeaponGripTrack.Swing,
				_ => LiveWeaponGripTrack.Hold
			};

		private static Vector2 TransformDrawPoint(DrawData data, Vector2 sourcePoint)
		{
			Rectangle source = data.sourceRect ?? new Rectangle(0, 0, data.texture.Width, data.texture.Height);
			Vector2 point = sourcePoint;
			if ((data.effect & SpriteEffects.FlipHorizontally) != 0)
				point.X = source.Width - point.X;
			if ((data.effect & SpriteEffects.FlipVertically) != 0)
				point.Y = source.Height - point.Y;

			Vector2 offset = (point - data.origin) * data.scale;
			float cosine = MathF.Cos(data.rotation);
			float sine = MathF.Sin(data.rotation);
			return data.position + new Vector2(
				offset.X * cosine - offset.Y * sine,
				offset.X * sine + offset.Y * cosine);
		}

		private static bool IsVanillaPlayerTexture(Texture2D texture, int skinVariant)
		{
			if (skinVariant < 0 || skinVariant >= TextureAssets.Players.GetLength(0))
				return false;
			for (int index = 0; index < TextureAssets.Players.GetLength(1); index++)
			{
				var asset = TextureAssets.Players[skinVariant, index];
				if (asset.IsLoaded && ReferenceEquals(texture, asset.Value))
					return true;
			}
			return false;
		}

		private bool ShouldApplySkin()
		{
			if (IsVanillaAnimationPreview)
				return false;
			if (Main.netMode == NetmodeID.Server ||
				!SkinTemplateSystem.IsReady ||
				(!Player.active && !IsCharacterSelectionPreview()))
			{
				return false;
			}

			if (IsManagerPreview)
			{
				if (BrowserPreviewTextures != null)
					return !BrowserPreviewTextures.IsDisposed;
				if (IsEditorActionPreview)
					return EditorPreviewKey != null && ModContent.GetInstance<SkinTextureSystem>().GetEditorPreview(EditorPreviewKey) != null;
				if (ManagerPreviewSkinHash != null)
				{
					if (IsCreatorPreview)
						return ModContent.GetInstance<SkinTextureSystem>().GetCreatorPreview(ManagerPreviewSkinHash) != null;
					return ModContent.GetInstance<SkinRepositorySystem>().TryGetSkin(ManagerPreviewSkinHash, out _);
				}
				return ModContent.GetInstance<SkinTextureSystem>().Active != null &&
					ModContent.GetInstance<SkinRepositorySystem>().SelectedSkin != null;
			}
			if (IsCharacterSelectionPreview())
				return GetRuntimeTextures() != null;

			int playerIndex = Player.whoAmI;
			bool isActualPlayer = playerIndex >= 0 &&
				playerIndex < Main.maxPlayers &&
				ReferenceEquals(Player, Main.player[playerIndex]);
			if (!isActualPlayer || ModContent.GetInstance<SkinTextureSystem>().GetForPlayer(playerIndex) == null)
				return false;
			if (playerIndex != Main.myPlayer)
				return ModContent.GetInstance<CustomSkinClientConfig>().IsRemotePlayerAllowed(Player.name);

			return ModContent.GetInstance<CustomSkinClientConfig>().EnableMode switch
			{
				SkinEnableMode.Always => true,
				SkinEnableMode.AccessoryOnly => CoreAccessoryVisible,
				_ => false
			};
		}

		private SkinTextureSystem.TextureSet? GetRuntimeTextures()
		{
			if (IsVanillaAnimationPreview)
				return null;
			SkinTextureSystem textures = ModContent.GetInstance<SkinTextureSystem>();
			if (IsManagerPreview)
			{
				if (BrowserPreviewTextures != null)
					return BrowserPreviewTextures.IsDisposed ? null : BrowserPreviewTextures;
				if (IsEditorActionPreview)
					return EditorPreviewKey == null ? null : textures.GetEditorPreview(EditorPreviewKey);
				if (ManagerPreviewSkinHash == null)
					return textures.Active;
				return IsCreatorPreview
					? textures.GetCreatorPreview(ManagerPreviewSkinHash)
					: textures.RequestCharacterPreview(ManagerPreviewSkinHash);
			}
			if (IsCharacterSelectionPreview())
			{
				string? hash = ModContent.GetInstance<SkinRepositorySystem>().ResolveCharacterSkinHash(SelectedSkinHash);
				return hash == null ? null : textures.RequestCharacterPreview(hash);
			}
			return textures.GetForPlayer(Player.whoAmI);
		}

		internal SkinTextureSystem.TextureSet? GetRuntimeTexturesForDraw()
			=> GetRuntimeTextures();

		internal string DrawContextName => IsCreatorPreview
			? "creator-preview"
			: IsEditorActionPreview
				? "editor-action-preview"
			: IsManagerPreview
				? "manager-preview"
				: IsCharacterSelectionPreview()
					? "character-preview"
					: Player.whoAmI == Main.myPlayer ? "local-player" : $"remote-player-{Player.whoAmI}";

		private bool IsCharacterSelectionPreview()
			=> Main.gameMenu && SelectedSkinHash != null;

		public override void SyncPlayer(int toWho, int fromWho, bool newPlayer)
			=> ModContent.GetInstance<SkinNetworkSystem>().SendPlayerAssignment(Player.whoAmI, toWho);

		public override void PlayerDisconnect()
			=> ModContent.GetInstance<SkinNetworkSystem>().HandlePlayerDisconnect(Player.whoAmI);

		private void ApplyTemplateSlots()
		{
			Player.head = SkinTemplateSystem.HeadSlot;
			Player.body = SkinTemplateSystem.BodySlot;
			Player.legs = SkinTemplateSystem.LegsSlot;
		}
	}
}
