using customskin.Common.Skins;
using customskin.Common.Networking;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

if (args is ["--validate-package", string packagePath])
{
	ValidatedSkinPackage package = SkinPackageImporter.ValidateAndRead(packagePath);
	Console.WriteLine($"VALID {package.Manifest.Id} {package.Manifest.Name}");
	return;
}

string root = Environment.GetEnvironmentVariable("CUSTOMSKIN_TEST_ROOT")
	?? throw new InvalidOperationException("CUSTOMSKIN_TEST_ROOT is required.");
string tempRoot = Path.Combine(Path.GetTempPath(), $"customskin-validation-{Guid.NewGuid():N}");
Directory.CreateDirectory(tempRoot);

try
{
	byte[] icon = File.ReadAllBytes(Path.Combine(root, "Assets", "TestSkin", "Stage1ExampleIcon.png"));
	byte[] indexedIcon = WithIndexedColorType(icon);
	byte[] head = File.ReadAllBytes(Path.Combine(root, "Assets", "TestSkin", "Stage0TestSkin_Head.png"));
	byte[] body = File.ReadAllBytes(Path.Combine(root, "Assets", "TestSkin", "Stage0TestSkin_Body.png"));
	byte[] legs = File.ReadAllBytes(Path.Combine(root, "Assets", "TestSkin", "Stage0TestSkin_Legs.png"));
	byte[] manifest = Encoding.UTF8.GetBytes(ValidManifest());

	if (args is ["--emit-import-fixtures", string fixtureDirectory])
	{
		string output = Path.GetFullPath(fixtureDirectory);
		Directory.CreateDirectory(output);
		string missingBody = CreatePackage("INVALID_missing_body.cskin",
			StandardEntries(manifest, icon, head, body, legs).Where(entry => entry.Name != "textures/body.png"));
		string wrongHead = CreatePackage("INVALID_wrong_head_size.cskin",
			StandardEntries(manifest, icon, icon, body, legs));
		string badManifest = CreatePackage("INVALID_unknown_manifest_field.cskin",
			StandardEntries(Encoding.UTF8.GetBytes(ValidManifest().Replace("\"hide\":", "\"unexpected\":true,\"hide\":")), icon, head, body, legs));
		foreach (string source in new[] { missingBody, wrongHead, badManifest })
		{
			string destination = Path.Combine(output, Path.GetFileName(source));
			File.Copy(source, destination, overwrite: true);
			Console.WriteLine($"FIXTURE {destination}");
		}
		return;
	}

	List<(string Name, Action Test)> tests = new()
	{
		("bundled example package", () => ExpectValid(Path.Combine(root, "Assets", "TestSkin", "BundledExample.cskin"), "customskin.bundled_example")),
		("valid package", () => ExpectValid(CreatePackage("valid.cskin", StandardEntries(manifest, icon, head, body, legs)))),
		("wrong extension", () => ExpectError("package.extension", CreatePackage("wrong.zip", StandardEntries(manifest, icon, head, body, legs)))),
		("compressed size limit", () => ExpectError("package.size", WriteBytes("large.cskin", RandomBytes(SkinPackageImporter.MaxCompressedPackageBytes + 1)))),
		("missing file", () => ExpectError("package.missingFile", CreatePackage("missing.cskin", StandardEntries(manifest, icon, head, body, legs).Where(entry => entry.Name != "textures/body.png")), "textures/body.png")),
		("extra file", () => ExpectError("package.extra", CreatePackage("extra.cskin", StandardEntries(manifest, icon, head, body, legs).Append(("script.dll", new byte[] { 1 }))), "script.dll")),
		("path traversal", () => ExpectError("package.path", CreatePackage("traversal.cskin", StandardEntries(manifest, icon, head, body, legs).Prepend(("../manifest.json", manifest))))),
		("backslash path", () => ExpectError("package.path", CreatePackage("backslash.cskin", StandardEntries(manifest, icon, head, body, legs).Prepend(("textures\\head.png", head))))),
		("duplicate file", () => ExpectError("package.duplicate", CreatePackage("duplicate.cskin", StandardEntries(manifest, icon, head, body, legs).Append(("manifest.json", manifest))))),
		("symbolic link", () => ExpectError("package.symlink", CreatePackage("symlink.cskin", StandardEntries(manifest, icon, head, body, legs), symlinkEntry: "icon.png"))),
		("entry expansion limit", () => ExpectError("package.entrySize", CreatePackage("expansion.cskin", StandardEntries(manifest, icon, head, body, legs).Append(("LICENSE.txt", new byte[SkinPackageImporter.MaxLicenseBytes + 1]))))),
		("wrong image dimensions", () => ExpectError("png.dimensions", CreatePackage("dimensions.cskin", StandardEntries(manifest, icon, icon, body, legs)), "textures/head.png", "40x1120")),
		("indexed PNG rejected", () => ExpectError("png.format", CreatePackage("indexed.cskin", StandardEntries(manifest, indexedIcon, head, body, legs)))),
		("PNG CRC rejected", () => ExpectError("png.crc", CreatePackage("crc.cskin", StandardEntries(manifest, CorruptIdat(icon), head, body, legs)))),
		("APNG rejected", () => ExpectError("png.animated", CreatePackage("apng.cskin", StandardEntries(manifest, AddActl(icon), head, body, legs)))),
		("unknown manifest property", () => ExpectManifestError("manifest.property", ValidManifest().Replace("\"hide\":", "\"extra\":1,\"hide\":"), "manifest.extra")),
		("duplicate manifest property", () => ExpectManifestError("manifest.duplicate", ValidManifest().Replace("\"schemaVersion\":1", "\"schemaVersion\":1,\"schemaVersion\":1"))),
		("optional manifest license", TestOptionalLicense),
		("wrong license type", () => ExpectManifestError("manifest.type", ValidManifest().Replace("\"license\":\"CC0-1.0\"", "\"license\":1"))),
		("missing manifest property", () => ExpectManifestError("manifest.missing", ValidManifest().Replace("\"author\":\"Author\",", string.Empty), "manifest.author")),
		("manifest comments rejected", () => ExpectManifestError("manifest.json", ValidManifest().Replace("{", "{/*comment*/", StringComparison.Ordinal))),
		("manifest trailing comma rejected", () => ExpectManifestError("manifest.json", ValidManifest().Replace("}}", "},}"))),
		("wrong schema", () => ExpectManifestError("manifest.schema", ValidManifest().Replace("\"schemaVersion\":1", "\"schemaVersion\":2"))),
		("wrong profile", () => ExpectManifestError("manifest.profile", ValidManifest().Replace("terraria-humanoid-v1", "other"))),
		("invalid id", () => ExpectManifestError("manifest.id", ValidManifest().Replace("author.test_skin", "../test"))),
		("invalid version", () => ExpectManifestError("manifest.version", ValidManifest().Replace("1.0.0", "01.0"))),
		("control character", () => ExpectManifestError("manifest.json", ValidManifest().Replace("Test Skin", "Test\u0001Skin"))),
		("content hash stable", () => TestHashStable(manifest, icon, head, body, legs)),
		("content hash detects mutation", () => TestHashMutation(manifest, icon, head, body, legs)),
		("network resource round trip", TestNetworkResourceRoundTrip),
		("network resource detects mutation", TestNetworkResourceMutation),
		("network resource rejects truncated payload", TestNetworkResourceTruncated),
		("chunk transfer out of order", TestChunkTransferOutOfOrder),
		("chunk transfer rejects conflict", TestChunkTransferConflict),
		("chunk transfer rejects wrong length", TestChunkTransferWrongLength),
		("chunk transfer rejects incomplete payload", TestChunkTransferIncomplete),
		("remote skins disabled", TestRemoteSkinsDisabled),
		("blocked player name normalization", TestBlockedPlayerNameNormalization),
		("unblocked player name allowed", TestUnblockedPlayerNameAllowed),
		("server uploads disabled", TestServerUploadsDisabled),
		("server banned hash normalization", TestServerBannedHashNormalization),
		("server upload size limit", TestServerUploadSizeLimit),
		("server cache resource limit", TestServerCacheResourceLimit),
		("server cache byte limit", TestServerCacheByteLimit),
		("server upload cooldown boundary", TestServerUploadCooldownBoundary),
		("startup assignment refresh schedule", TestStartupAssignmentRefreshSchedule),
		("import error hint routing", TestImportErrorHintRouting),
		("import error display sanitization", TestImportErrorDisplaySanitization),
		("Chinese/English localization key and placeholder parity", TestLocalizationParity),
		("editor workspace localization and tool coverage in all nine languages", TestEditorWorkspaceLocalization),
		("browser localization and production key coverage in all nine languages", TestSkinBrowserLocalization),
		("UI icon manifest and browser runtime assets are complete", TestSkinBrowserIconAssets),
		("known localization leaves accept safe normalized values and reject syntax hazards", TestKnownLocalizationLeaf),
		("known browser multiline leaves preserve content and reject unterminated values", TestKnownBrowserMultilineLeaves),
		("localization unquoted value syntax guard", TestLocalizationUnquotedValueSyntax),
		("composite body atlas registration contract", TestCompositeBodyAtlasRegistration),
		("creator project deterministic export", TestCreatorProjectDeterministicExport),
		("creator project rejects wrong PNG", TestCreatorProjectRejectsWrongPng),
		("editor stroke undo redo", TestEditorStrokeUndoRedo),
		("editor flood fill connectivity and target isolation", TestEditorFloodFillConnectivity),
		("editor flood fill transparent RGB and alpha", TestEditorFloodFillTransparency),
		("editor shape line and rectangle clipping", TestEditorShapeLineRectangle),
		("editor ellipse symmetry and degenerate bounds", TestEditorEllipseGeometry),
		("editor shape undo redo and gender synchronization", TestEditorShapeUndoGender),
		("editor unchanged drawing preserves undo redo", TestEditorDrawingUnchanged),
		("editor shape reversal and bounds matrix", TestEditorShapeBoundsMatrix),
		("editor viewport zoom anchor invariant", TestEditorViewportZoomAnchor),
		("editor viewport pan mirror and source mapping", TestEditorViewportPanMirror),
		("editor viewport clipping and negative floor", TestEditorViewportClipping),
		("editor workspace responsive layout and minimum canvas", TestEditorWorkspaceLayout),
		("editor workspace invalid sizing fallback", TestEditorWorkspaceInvalidSizing),
		("browser preview cache LRU capacity and lifecycle", TestSkinPreviewCachePolicy),
		("browser preview cache randomized reference ordering", TestSkinPreviewCacheRandomized),
		("browser preview cache rejects invalid capacity and null keys", TestSkinPreviewCacheInvalid),
		("browser responsive preview and list bounds", TestSkinBrowserLayout),
		("browser all row actions visible and disjoint", TestSkinBrowserRowLayout),
		("editor legacy numeric tool and part settings remain compatible", TestEditorLegacyNumericSettings),
		("editor legacy saved layout resets to compact corners", TestEditorLegacyLayoutMigration),
		("editor current layout round trip preserves custom resizing", TestEditorCurrentLayoutPersistence),
		("editor action preview zoom extended range and persistence", TestEditorPreviewZoomRange),
		("editor layout migration preserves authoring preferences", TestEditorLayoutMigrationPreservesPreferences),
		("editor part selector complete anatomical layout and single shoe", TestEditorPartLayout),
		("editor part selector mirrored part binding", TestEditorPartLayoutMirror),
		("editor part selector screen-space icons labels and caching", TestEditorPartLayoutPresentation),
		("editor selected part copy", TestEditorSelectedPartCopy),
		("editor animation sequence import", TestEditorAnimationSequenceImport),
		("editor animation sequence shared-slot guard", TestEditorAnimationSequenceSharedSlotGuard),
		("editor gender-specific cells synchronize", TestEditorGenderSynchronization),
		("editor pose composition and mirror", TestEditorPoseCompositionAndMirror),
		("editor selected part composition", TestEditorSelectedPartComposition),
		("editor reference crop mirror and undo", TestEditorReferenceCropMirrorAndUndo),
		("editor reference overlay isolation", TestEditorReferenceOverlayIsolation),
		("editor floating selection cross-frame copy", TestEditorFloatingSelectionCopy),
		("editor floating selection move crop and undo", TestEditorFloatingSelectionMove),
		("editor shared slot reporting", TestEditorSharedSlotReporting),
		("editor undo history bounded", TestEditorUndoHistoryBounded),
		("editor body-action weapon sweep", TestEditorBodyActionWeaponSweep),
		("editor PNG encoding", TestEditorPngEncoding)
	};

	int passed = 0;
	foreach ((string name, Action test) in tests)
	{
		try
		{
			test();
			Console.WriteLine($"PASS {name}");
			passed++;
		}
		catch (Exception exception)
		{
			Console.Error.WriteLine($"FAIL {name}: {exception.Message}");
		}
	}

	Console.WriteLine($"{passed}/{tests.Count} validation tests passed.");
	if (passed != tests.Count)
		Environment.ExitCode = 1;
}
finally
{
	Directory.Delete(tempRoot, recursive: true);
}

void ExpectValid(string path, string expectedId = "author.test_skin")
{
	ValidatedSkinPackage package = SkinPackageImporter.ValidateAndRead(path);
	if (package.Manifest.Id != expectedId)
		throw new InvalidOperationException("Valid package returned unexpected manifest data.");
}

void ExpectError(string expectedCode, string path, params string[] expectedMessageFragments)
{
	try
	{
		SkinPackageImporter.ValidateAndRead(path);
		throw new InvalidOperationException($"Expected {expectedCode}, but validation succeeded.");
	}
	catch (SkinPackageException exception)
	{
		if (exception.ErrorCode != expectedCode)
			throw new InvalidOperationException($"Expected {expectedCode}, got {exception.ErrorCode}.");
		foreach (string fragment in expectedMessageFragments)
		{
			if (!exception.Message.Contains(fragment, StringComparison.Ordinal))
				throw new InvalidOperationException($"{expectedCode} did not identify expected detail: {fragment}.");
		}
	}
}

void ExpectManifestError(string expectedCode, string json, params string[] expectedMessageFragments)
{
	try
	{
		SkinManifestValidator.ParseAndNormalize(Encoding.UTF8.GetBytes(json));
		throw new InvalidOperationException($"Expected {expectedCode}, but manifest validation succeeded.");
	}
	catch (SkinPackageException exception)
	{
		if (exception.ErrorCode != expectedCode)
			throw new InvalidOperationException($"Expected {expectedCode}, got {exception.ErrorCode}.");
		foreach (string fragment in expectedMessageFragments)
		{
			if (!exception.Message.Contains(fragment, StringComparison.Ordinal))
				throw new InvalidOperationException($"{expectedCode} did not identify expected detail: {fragment}.");
		}
	}
}

void TestOptionalLicense()
{
	string json = ValidManifest().Replace(",\"license\":\"CC0-1.0\"", string.Empty);
	SkinManifest parsed = SkinManifestValidator.ParseAndNormalize(Encoding.UTF8.GetBytes(json));
	if (parsed.License != null || Encoding.UTF8.GetString(SkinManifestValidator.SerializeCanonical(parsed)).Contains("license", StringComparison.Ordinal))
		throw new InvalidOperationException("An omitted license was not preserved as optional.");
}

SkinNetworkResource CreateNetworkResource()
{
	SkinManifest parsed = SkinManifestValidator.ParseAndNormalize(Encoding.UTF8.GetBytes(ValidManifest()));
	byte[] canonical = SkinManifestValidator.SerializeCanonical(parsed);
	byte[] iconRgba = new byte[SkinNetworkResource.IconBytes];
	byte[] headRgba = new byte[SkinNetworkResource.HeadBytes];
	byte[] bodyRgba = new byte[SkinNetworkResource.BodyBytes];
	byte[] legsRgba = new byte[SkinNetworkResource.LegsBytes];
	for (int i = 0; i < iconRgba.Length; i += 4) iconRgba[i + 3] = 255;
	for (int i = 0; i < headRgba.Length; i += 4) headRgba[i + 3] = 255;
	for (int i = 0; i < bodyRgba.Length; i += 4) bodyRgba[i + 3] = 255;
	for (int i = 0; i < legsRgba.Length; i += 4) legsRgba[i + 3] = 255;
	byte[] license = Encoding.UTF8.GetBytes("CC0\n");
	string hash = SkinContentHasher.ComputeHash(canonical, iconRgba, headRgba, bodyRgba, legsRgba, license);
	return new SkinNetworkResource { Hash = hash, Manifest = parsed, ManifestJson = canonical, IconRgba = iconRgba, HeadRgba = headRgba, BodyRgba = bodyRgba, LegsRgba = legsRgba, LicenseText = license };
}

void TestNetworkResourceRoundTrip()
{
	SkinNetworkResource source = CreateNetworkResource();
	byte[] payload = source.Serialize();
	SkinNetworkResource result = SkinNetworkResource.DeserializeAndValidate(payload, source.Hash);
	if (result.Hash != source.Hash || !payload.SequenceEqual(result.Serialize()))
		throw new InvalidOperationException("Network resource did not round-trip canonically.");
}

void TestNetworkResourceMutation()
{
	SkinNetworkResource source = CreateNetworkResource();
	byte[] payload = source.Serialize();
	payload[^1] ^= 1;
	try
	{
		SkinNetworkResource.DeserializeAndValidate(payload, source.Hash);
		throw new InvalidOperationException("Mutated network resource was accepted.");
	}
	catch (SkinPackageException) { }
}

void TestNetworkResourceTruncated()
{
	SkinNetworkResource source = CreateNetworkResource();
	byte[] payload = source.Serialize();
	try
	{
		SkinNetworkResource.DeserializeAndValidate(payload[..^1], source.Hash);
		throw new InvalidOperationException("Truncated network resource was accepted.");
	}
	catch (SkinPackageException exception) when (exception.ErrorCode == "network.length") { }
}

void TestChunkTransferOutOfOrder()
{
	byte[] source = RandomBytes(ChunkTransfer.ChunkSize * 2 + 7);
	ChunkTransfer transfer = new(source.Length, 3, source.Length);
	transfer.AddChunk(2, source[^(7)..]);
	transfer.AddChunk(0, source[..ChunkTransfer.ChunkSize]);
	transfer.AddChunk(0, source[..ChunkTransfer.ChunkSize]);
	transfer.AddChunk(1, source[ChunkTransfer.ChunkSize..(ChunkTransfer.ChunkSize * 2)]);
	if (!transfer.GetPayload().SequenceEqual(source))
		throw new InvalidOperationException("Out-of-order chunks were not reassembled.");
}

void TestChunkTransferConflict()
{
	byte[] source = RandomBytes(10);
	ChunkTransfer transfer = new(source.Length, 1, source.Length);
	transfer.AddChunk(0, source);
	byte[] changed = (byte[])source.Clone();
	changed[0] ^= 1;
	try
	{
		transfer.AddChunk(0, changed);
		throw new InvalidOperationException("Conflicting duplicate chunk was accepted.");
	}
	catch (InvalidDataException) { }
}

void TestChunkTransferWrongLength()
{
	ChunkTransfer transfer = new(10, 1, 10);
	try
	{
		transfer.AddChunk(0, new byte[9]);
		throw new InvalidOperationException("Wrong-length chunk was accepted.");
	}
	catch (InvalidDataException) { }
}

void TestChunkTransferIncomplete()
{
	ChunkTransfer transfer = new(ChunkTransfer.ChunkSize + 1, 2, ChunkTransfer.ChunkSize + 1);
	transfer.AddChunk(0, new byte[ChunkTransfer.ChunkSize]);
	try
	{
		transfer.GetPayload();
		throw new InvalidOperationException("Incomplete transfer produced a payload.");
	}
	catch (InvalidOperationException exception) when (exception.Message == "Transfer is incomplete.") { }
}

void TestRemoteSkinsDisabled()
{
	if (RemoteSkinPrivacyPolicy.IsPlayerAllowed(false, "Player", Array.Empty<string>()))
		throw new InvalidOperationException("Remote skins were allowed while globally disabled.");
}

void TestBlockedPlayerNameNormalization()
{
	if (RemoteSkinPrivacyPolicy.IsPlayerAllowed(true, " Alice ", new[] { "  aLiCe  " }))
		throw new InvalidOperationException("A blocked player name ignored trim/case normalization.");
}

void TestUnblockedPlayerNameAllowed()
{
	if (!RemoteSkinPrivacyPolicy.IsPlayerAllowed(true, "Bob", new[] { "Alice" }))
		throw new InvalidOperationException("An unblocked player name was denied.");
}

void TestServerUploadsDisabled()
{
	SkinNetworkPolicy policy = CreatePolicy(allowUploads: false);
	if (policy.CanBeginUpload(new string('a', 64), 100))
		throw new InvalidOperationException("An upload was allowed while server uploads were disabled.");
}

void TestServerBannedHashNormalization()
{
	string hash = new('b', 64);
	SkinNetworkPolicy policy = CreatePolicy(bannedHashes: new[] { $"  {hash.ToUpperInvariant()}  " });
	if (!policy.IsHashBanned(hash) || policy.CanBeginUpload(hash, 100))
		throw new InvalidOperationException("A normalized banned hash was not rejected.");
}

void TestServerUploadSizeLimit()
{
	SkinNetworkPolicy policy = CreatePolicy(maxUploadBytes: 1000);
	string hash = new('a', 64);
	if (!policy.CanBeginUpload(hash, 1000) || policy.CanBeginUpload(hash, 1001))
		throw new InvalidOperationException("Upload size boundary was not enforced.");
}

void TestServerCacheResourceLimit()
{
	SkinNetworkPolicy policy = CreatePolicy(maxCachedResources: 2);
	string hash = new('a', 64);
	if (!policy.CanCache(hash, 100, 1, 100, alreadyCached: false) ||
		policy.CanCache(hash, 100, 2, 200, alreadyCached: false))
		throw new InvalidOperationException("Cache resource-count boundary was not enforced.");
}

void TestServerCacheByteLimit()
{
	SkinNetworkPolicy policy = CreatePolicy(maxCachedBytes: 1000);
	string hash = new('a', 64);
	if (!policy.CanCache(hash, 400, 0, 600, alreadyCached: false) ||
		policy.CanCache(hash, 401, 0, 600, alreadyCached: false))
		throw new InvalidOperationException("Cache byte boundary was not enforced.");
}

void TestServerUploadCooldownBoundary()
{
	SkinNetworkPolicy policy = CreatePolicy(uploadCooldown: TimeSpan.FromSeconds(5));
	DateTime now = new(2026, 1, 1, 0, 0, 5, DateTimeKind.Utc);
	if (policy.IsUploadCooldownElapsed(now, now.AddTicks(-TimeSpan.FromSeconds(5).Ticks + 1)) ||
		!policy.IsUploadCooldownElapsed(now, now.AddSeconds(-5)))
		throw new InvalidOperationException("Upload cooldown boundary was not enforced.");
}

SkinNetworkPolicy CreatePolicy(
	bool allowUploads = true,
	int maxUploadBytes = 1000,
	int maxCachedResources = 2,
	long maxCachedBytes = 1000,
	TimeSpan? uploadCooldown = null,
	IEnumerable<string>? bannedHashes = null)
	=> new(allowUploads, maxUploadBytes, maxCachedResources, maxCachedBytes,
		uploadCooldown ?? TimeSpan.FromSeconds(5), bannedHashes);

void TestStartupAssignmentRefreshSchedule()
{
	if (StartupAssignmentRefreshSchedule.DurationTicks != 60 * 60 ||
		StartupAssignmentRefreshSchedule.IntervalTicks != 5 * 60 ||
		StartupAssignmentRefreshSchedule.RequestCount != 12)
		throw new InvalidOperationException("Startup assignment refresh timing changed unexpectedly.");

	for (int tick = 0; tick <= StartupAssignmentRefreshSchedule.DurationTicks + StartupAssignmentRefreshSchedule.IntervalTicks; tick++)
	{
		bool expected = tick > 0 && tick <= StartupAssignmentRefreshSchedule.DurationTicks && tick % StartupAssignmentRefreshSchedule.IntervalTicks == 0;
		if (StartupAssignmentRefreshSchedule.IsRefreshDue(tick) != expected)
			throw new InvalidOperationException($"Unexpected startup assignment refresh decision at tick {tick}.");
	}
}

void TestImportErrorHintRouting()
{
	(string? Code, string Suffix)[] cases =
	{
		("package.missingFile", "Package"),
		("manifest.id", "Manifest"),
		("png.dimensions", "Image"),
		("reference.decode", "Image"),
		("license.utf8", "License"),
		("project.missingFile", "Creator"),
		("repository.import", "Repository"),
		(null, "Unknown")
	};
	foreach ((string? code, string suffix) in cases)
	{
		string key = SkinImportErrorPresentation.GetHintKey(code);
		if (!key.EndsWith(suffix, StringComparison.Ordinal))
			throw new InvalidOperationException($"Unexpected import hint for {code ?? "null"}: {key}");
	}
}

void TestImportErrorDisplaySanitization()
{
	string cleaned = SkinImportErrorPresentation.SanitizeForDisplay("  textures/body.png\r\n\tbad\u0001detail  ");
	if (cleaned != "textures/body.png bad detail")
		throw new InvalidOperationException($"Import error controls were not sanitized: {cleaned}");
	string truncated = SkinImportErrorPresentation.SanitizeForDisplay(new string('x', 10), 5);
	if (truncated != "xxxx…")
		throw new InvalidOperationException($"Import error text was not bounded: {truncated}");
}

void TestLocalizationParity()
{
	string localization = Path.Combine(root, "Localization");
	string baselinePath = Path.Combine(localization, "en-US_Mods.customskin.hjson");
	string[] baseline = LocalizationShape(baselinePath);
	string chinesePath = Path.Combine(localization, "zh-Hans_Mods.customskin.hjson");
	string[] chinese = LocalizationShape(chinesePath);
	if (!baseline.SequenceEqual(chinese, StringComparer.Ordinal))
		throw new InvalidOperationException("Simplified Chinese localization key/placeholder shape differs from English.");
}

void TestEditorWorkspaceLocalization()
{
	string[] locales = { "en-US", "zh-Hans", "de-DE", "it-IT", "fr-FR", "es-ES", "ru-RU", "pt-BR", "pl-PL" };
	string[] expectedKeys =
	{
		"Outline", "Solid", "Actions", "Frames", "CommonColors", "FixedPalette", "FreeColor", "Reference",
		"PreviewTitle", "PartsTitle", "ResizePanels", "WindowHint", "MirrorCanvas", "OnlySelectedPart",
		"Checkerboard", "FitCanvas", "ShowReferenceAllFrames", "SelectionConfirm", "SelectionCancel",
		"SaveProject", "ReloadProject", "BackToCreator", "ImportSequence", "LeftShoulder", "RightShoulder",
		"LeftHand", "RightHand", "Body", "Shortcuts"
	};
	string[] tools = { "RectangleMove", "RectangleCopy", "FloodFill", "Line", "Rectangle", "Ellipse" };
	Dictionary<string, string>? baseline = null;
	foreach (string locale in locales)
	{
		string path = Path.Combine(root, "Localization", locale + "_Mods.customskin.hjson");
		string[] lines = File.ReadAllLines(path, Encoding.UTF8);
		Dictionary<string, string> values = new(StringComparer.Ordinal);
		foreach (string line in KnownBlock(lines, "EditorWorkspace", locale))
		{
			if (string.IsNullOrWhiteSpace(line)) continue;
			var entry = System.Text.RegularExpressions.Regex.Match(line,
				@"^\s*([A-Za-z][A-Za-z0-9]*):\s*(.*?)\s*$");
			if (!entry.Success)
				throw new InvalidOperationException($"{locale}: workspace values must be active single-line leaves: {line.Trim()}");
			string key = entry.Groups[1].Value;
			string value = ReadKnownLocalizationLeaf(entry.Groups[2].Value);
			if (string.IsNullOrWhiteSpace(value) || !values.TryAdd(key, value))
				throw new InvalidOperationException($"{locale}: empty or duplicate workspace key {key}.");
		}
		if (!values.Keys.OrderBy(key => key, StringComparer.Ordinal).SequenceEqual(expectedKeys.OrderBy(key => key, StringComparer.Ordinal)))
			throw new InvalidOperationException($"{locale}: expected all 29 workspace keys, without extras or commented fallbacks.");
		baseline ??= values;
		foreach (string key in expectedKeys)
		{
			string[] actual = Placeholders(values[key]);
			if (!actual.SequenceEqual(Placeholders(baseline[key]), StringComparer.Ordinal))
				throw new InvalidOperationException($"{locale}: workspace placeholder mismatch in {key}.");
		}
		string shortcuts = values["Shortcuts"];
		var colorTags = System.Text.RegularExpressions.Regex.Matches(shortcuts, @"\[c/[A-Fa-f0-9]{6}:[^\[\]\r\n]+\]");
		if (colorTags.Count != 7 || shortcuts.Count(character => character == '[') != 7 || shortcuts.Count(character => character == ']') != 7)
			throw new InvalidOperationException($"{locale}: shortcut hints require seven complete, balanced Terraria color tags.");
		string[] toolLines = KnownBlock(lines, "EditorTools", locale);
		foreach (string tool in tools)
		{
			if (toolLines.Count(line => System.Text.RegularExpressions.Regex.IsMatch(line, "^\\s*" + tool + ":\\s*\\S")) != 1)
				throw new InvalidOperationException($"{locale}: {tool} needs one active localized tool name.");
		}
	}

	static string[] Placeholders(string value) => System.Text.RegularExpressions.Regex.Matches(value, @"\{\d+\}")
		.Cast<System.Text.RegularExpressions.Match>().Select(match => match.Value).OrderBy(value => value, StringComparer.Ordinal).ToArray();

	// This only extracts the two known flat localization blocks. Full HJSON
	// parsing is checked separately with the loader's parser, not emulated here.
	static string[] KnownBlock(string[] lines, string name, string locale)
	{
		int[] starts = Enumerable.Range(0, lines.Length)
			.Where(index => System.Text.RegularExpressions.Regex.IsMatch(lines[index], "^\\t" + name + ":\\s*\\{\\s*$")).ToArray();
		if (starts.Length != 1)
			throw new InvalidOperationException($"{locale}: expected one active UI.{name} block.");
		int start = starts[0] + 1;
		int end = Array.FindIndex(lines, start, line => System.Text.RegularExpressions.Regex.IsMatch(line, @"^\t\}\s*$"));
		if (end < 0)
			throw new InvalidOperationException($"{locale}: UI.{name} is not closed.");
		return lines[start..end];
	}
}

void TestSkinBrowserLocalization()
{
	string[] locales = { "en-US", "zh-Hans", "de-DE", "it-IT", "fr-FR", "es-ES", "ru-RU", "pt-BR", "pl-PL" };
	string[] expectedKeys =
	{
		"Library", "Projects", "Close", "CloseDetails", "CharacterScope", "SkinCount", "ProjectCount", "ImportAndUse",
		"SkinTrash", "OriginalAppearance", "SelectedDisabled", "NeedsAccessory", "Using", "MySkins", "NoSkin",
		"SavedPerCharacter", "Author", "TrashPreviewHint", "LibraryEmpty", "Details", "MoveToTrash", "SkinDetailsBody",
		"MyProjects", "ProjectPreview", "NoProject", "ProjectDraft", "ProjectReady", "ProjectApplied", "ProjectNeedsRepair",
		"NewProject", "EditProject", "UseProject", "OpenProjectDirectory", "OpenProjectTrash", "EmptyProjects",
		"ProjectCreated", "ProjectTrashOpened"
	};
	Dictionary<string, string>? baseline = null;
	foreach (string locale in locales)
	{
		string[] lines = File.ReadAllLines(Path.Combine(root, "Localization", locale + "_Mods.customskin.hjson"), Encoding.UTF8);
		int[] starts = Enumerable.Range(0, lines.Length)
			.Where(index => System.Text.RegularExpressions.Regex.IsMatch(lines[index], @"^\tBrowser:\s*\{\s*$")).ToArray();
		if (starts.Length != 1)
			throw new InvalidOperationException($"{locale}: expected one active UI.Browser localization block.");
		int start = starts[0] + 1;
		int end = Array.FindIndex(lines, start, line => System.Text.RegularExpressions.Regex.IsMatch(line, @"^\t\}\s*$"));
		if (end < 0)
			throw new InvalidOperationException($"{locale}: UI.Browser is not closed.");
		Dictionary<string, string> values = ReadKnownBrowserLeaves(lines[start..end], locale);
		if (!values.Keys.OrderBy(key => key, StringComparer.Ordinal).SequenceEqual(expectedKeys.OrderBy(key => key, StringComparer.Ordinal)))
			throw new InvalidOperationException($"{locale}: expected all 37 browser keys, without missing or extra entries.");
		baseline ??= values;
		foreach (string key in expectedKeys)
		{
			string[] actual = System.Text.RegularExpressions.Regex.Matches(values[key], @"\{\d+\}")
				.Cast<System.Text.RegularExpressions.Match>().Select(match => match.Value).OrderBy(value => value, StringComparer.Ordinal).ToArray();
			string[] expected = System.Text.RegularExpressions.Regex.Matches(baseline[key], @"\{\d+\}")
				.Cast<System.Text.RegularExpressions.Match>().Select(match => match.Value).OrderBy(value => value, StringComparer.Ordinal).ToArray();
			if (!actual.SequenceEqual(expected, StringComparer.Ordinal))
				throw new InvalidOperationException($"{locale}: browser placeholder mismatch in {key}.");
			int count = actual.Length == 0 ? 0 : actual.Max(value => int.Parse(value[1..^1], System.Globalization.CultureInfo.InvariantCulture)) + 1;
			_ = string.Format(System.Globalization.CultureInfo.InvariantCulture, values[key], new object[count]);
		}
	}
	foreach (string sourceFile in new[] { "SkinBrowserUI.cs", "SkinManagerUI.cs", "SkinCreatorUI.cs" })
	{
		string source = File.ReadAllText(Path.Combine(root, "Common", "UI", sourceFile), Encoding.UTF8);
		foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(source, "\\bText\\(\\s*\"([A-Za-z][A-Za-z0-9]*)\""))
		{
			if (!expectedKeys.Contains(match.Groups[1].Value, StringComparer.Ordinal))
				throw new InvalidOperationException($"{sourceFile}: production browser key {match.Groups[1].Value} is not covered by every locale.");
		}
	}
}

Dictionary<string, string> ReadKnownBrowserLeaves(IReadOnlyList<string> lines, string locale)
{
	// Only the known flat UI.Browser block is read here. tML may normalize its
	// quoted newline strings into triple-quoted text; the actual HJSON parser
	// remains responsible for validating the complete production files.
	Dictionary<string, string> values = new(StringComparer.Ordinal);
	for (int index = 0; index < lines.Count; index++)
	{
		string line = lines[index];
		if (string.IsNullOrWhiteSpace(line)) continue;
		var entry = System.Text.RegularExpressions.Regex.Match(line,
			@"^\s*([A-Za-z][A-Za-z0-9]*):\s*(.*?)\s*$");
		if (!entry.Success)
			throw new FormatException($"{locale}: expected an active browser string leaf: {line.Trim()}");
		string key = entry.Groups[1].Value;
		string source = entry.Groups[2].Value;
		if (source.Length == 0)
		{
			do { index++; } while (index < lines.Count && string.IsNullOrWhiteSpace(lines[index]));
			if (index >= lines.Count || lines[index].Trim() != "'''")
				throw new FormatException($"{locale}: browser leaf {key} has no value or multiline opener.");
			source = "'''";
		}
		string value;
		if (source == "'''")
		{
			List<string> content = new();
			bool closed = false;
			string indentation = string.Empty;
			while (++index < lines.Count)
			{
				if (lines[index].Trim() == "'''")
				{
					closed = true;
					indentation = lines[index][..(lines[index].Length - lines[index].TrimStart().Length)];
					break;
				}
				content.Add(lines[index]);
			}
			if (!closed)
				throw new FormatException($"{locale}: browser multiline leaf {key} is not closed.");
			value = string.Join("\n", content.Select(part => part.StartsWith(indentation, StringComparison.Ordinal)
				? part[indentation.Length..] : part));
		}
		else value = ReadKnownLocalizationLeaf(source);
		if (string.IsNullOrWhiteSpace(value) || !values.TryAdd(key, value))
			throw new FormatException($"{locale}: empty or duplicate browser key {key}.");
	}
	return values;
}

void TestKnownBrowserMultilineLeaves()
{
	Dictionary<string, string> normalized = ReadKnownBrowserLeaves(new[]
	{
		"\t\tLibrary: Skin Library",
		"\t\tSkinDetailsBody:", "\t\t\t'''", "\t\t\tSkin: {0}", "\t\t\tAuthor: {1}",
		"\t\t\t", "\t\t\t  Extra indent", "\t\t\t'''", "\t\tClose: \"Close\""
	}, "fixture");
	if (normalized.Count != 3 || normalized["Library"] != "Skin Library" || normalized["Close"] != "Close" ||
		normalized["SkinDetailsBody"] != "Skin: {0}\nAuthor: {1}\n\n  Extra indent")
		throw new InvalidOperationException("Normalized browser multiline text lost placeholders, line breaks, or intentional indentation.");
	Dictionary<string, string> inlineOpening = ReadKnownBrowserLeaves(new[] { "Body: '''", "  文本 {0}", "  '''" }, "fixture");
	if (inlineOpening["Body"] != "文本 {0}")
		throw new InvalidOperationException("An inline browser multiline opener changed the visible value.");
	foreach (string[] invalid in new[]
	{
		new[] { "Body:", "  '''", "  Missing closing {0}" },
		new[] { "Body: '''", "Missing closing {0}" },
		new[] { "Body:", "  Not a triple-quoted opener" }
	})
	{
		bool rejected = false;
		try { _ = ReadKnownBrowserLeaves(invalid, "fixture"); }
		catch (FormatException) { rejected = true; }
		if (!rejected) throw new InvalidOperationException("An unterminated or missing browser multiline value was accepted.");
	}
}

void TestSkinBrowserIconAssets()
{
	string directory = Path.GetFullPath(Path.Combine(root, "Assets", "UI", "Icons")) + Path.DirectorySeparatorChar;
	using JsonDocument manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "ThirdPartyNotices", "Icons", "manifest.json")));
	HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
	HashSet<string> files = new(StringComparer.OrdinalIgnoreCase);
	foreach (JsonElement entry in manifest.RootElement.GetProperty("icons").EnumerateArray())
	{
		string name = entry.GetProperty("name").GetString() ?? string.Empty;
		string file = entry.GetProperty("file").GetString() ?? string.Empty;
		int size = entry.GetProperty("size").GetInt32();
		if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"^[a-z][a-z0-9-]*$") || !names.Add(name))
			throw new InvalidOperationException($"Icon manifest contains an invalid or duplicate name: {name}");
		string path = Path.GetFullPath(Path.Combine(root, file.Replace('/', Path.DirectorySeparatorChar)));
		if (!path.StartsWith(directory, StringComparison.OrdinalIgnoreCase) ||
			!string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase) || !files.Add(path) || !File.Exists(path))
			throw new InvalidOperationException($"Icon manifest file is missing, duplicated or outside the runtime icon directory: {file}");
		if (size <= 0)
			throw new InvalidOperationException($"Icon manifest has an invalid size for {name}.");
		PngInspector.ValidateRgba(File.ReadAllBytes(path), size, size, file);
	}
	foreach (string required in new[] { "library", "projects", "import", "folder-plus", "trash", "info", "restore", "folder", "edit", "use", "export", "exit" })
	{
		if (!names.Contains(required))
			throw new InvalidOperationException($"A browser action references an icon absent from the packaged manifest: {required}");
	}
}

string ReadKnownLocalizationLeaf(string source)
{
	// This is deliberately not a general HJSON parser. The two known flat blocks
	// contain single-line labels, and tML may remove optional quotes when saving.
	// Full file syntax remains checked with the installed production HJSON parser.
	string value = source.Trim();
	if (value.Length == 0)
		throw new FormatException("A known localization leaf is empty.");
	if (value.StartsWith('"'))
	{
		string? decoded = JsonSerializer.Deserialize<string>(value);
		return !string.IsNullOrWhiteSpace(decoded) ? decoded : throw new FormatException("A quoted localization leaf is empty.");
	}
	if (value[0] is '[' or '{' or ']' or '}' || value.Contains('"') || value.Contains('\r') || value.Contains('\n'))
		throw new FormatException("A localization value with leading structure syntax or ASCII quotes must be JSON-quoted.");
	return value;
}

void TestKnownLocalizationLeaf()
{
	foreach ((string source, string expected) in new[]
	{
		("Outline", "Outline"),
		("描边", "描边"),
		("  Wybór koloru  ", "Wybór koloru"),
		("Plain {0} text", "Plain {0} text"),
		("\"{0} skins\"", "{0} skins"),
		("\"[c/70DCD8:滚轮] 缩放\"", "[c/70DCD8:滚轮] 缩放"),
		("\"Skin: {0}\\nAuthor: {1}\"", "Skin: {0}\nAuthor: {1}")
	})
	{
		if (ReadKnownLocalizationLeaf(source) != expected)
			throw new InvalidOperationException("A safe normalized localization leaf changed its visible content.");
	}
	foreach (string unsafeValue in new[]
	{
		"", "   ", "\"\"", "{0} skins", "[c/70DCD8:Wheel] Zoom", "[]", "{}",
		"Plain \"quoted\" value", "\"unterminated", "\"valid\" trailing", "\"bad\\qescape\"", "plain\nmultiline"
	})
	{
		bool rejected = false;
		try { _ = ReadKnownLocalizationLeaf(unsafeValue); }
		catch (Exception exception) when (exception is FormatException or JsonException) { rejected = true; }
		if (!rejected)
			throw new InvalidOperationException($"An unsafe known localization leaf was accepted: {unsafeValue}");
	}
}

void TestLocalizationUnquotedValueSyntax()
{
	string localization = Path.Combine(root, "Localization");
	foreach (string path in Directory.EnumerateFiles(localization, "*.hjson", SearchOption.TopDirectoryOnly))
	{
		int lineNumber = 0;
		bool inTripleQuotedValue = false;
		foreach (string line in File.ReadLines(path, Encoding.UTF8))
		{
			lineNumber++;
			if (System.Text.RegularExpressions.Regex.Matches(line, "'''").Count % 2 == 1)
			{
				inTripleQuotedValue = !inTripleQuotedValue;
				continue;
			}
			if (inTripleQuotedValue)
				continue;
			int separator = line.IndexOf(':');
			if (separator < 0)
				continue;
			string value = line[(separator + 1)..].TrimStart();
			if (value.Length == 0 || value.StartsWith('"') || value.StartsWith("'''", StringComparison.Ordinal))
				continue;
			if (System.Text.RegularExpressions.Regex.IsMatch(value, "^\\{\\d+\\}"))
				throw new InvalidOperationException($"Unquoted HJSON value starts with a placeholder that can be parsed as an object: {Path.GetFileName(path)}:{lineNumber}");
			if (value.Contains('"'))
				throw new InvalidOperationException($"Unquoted HJSON value contains an unsafe ASCII quote: {Path.GetFileName(path)}:{lineNumber}");
		}
	}
}

void TestCompositeBodyAtlasRegistration()
{
	string templateSource = File.ReadAllText(Path.Combine(root, "Content", "Rendering", "SkinTemplateSystem.cs"), Encoding.UTF8);
	if (!templateSource.Contains("equipTexture: new SkinTemplateBodyEquipTexture()", StringComparison.Ordinal) ||
		!templateSource.Contains("drawData.texture = runtime.Body;", StringComparison.Ordinal))
		throw new InvalidOperationException("The 360x224 body atlas is not registered for Terraria composite framing.");

	string playerSource = File.ReadAllText(Path.Combine(root, "Common", "Players", "SkinPlayer.cs"), Encoding.UTF8);
	if (!playerSource.Contains("TextureAssets.ArmorBodyComposite[SkinTemplateSystem.BodySlot]", StringComparison.Ordinal))
		throw new InvalidOperationException("Runtime drawing no longer replaces the registered composite body texture.");
}

void TestEditorBodyActionWeaponSweep()
{
	SkinEditorPose[] poses = SkinEditorDocument.Poses
		.Where(pose => string.Equals(pose.State, "body-action", StringComparison.Ordinal))
		.ToArray();
	if (poses.Length != 4)
		throw new InvalidOperationException("Expected four body-action poses for the preview weapon sweep.");

	float[] rotations = poses.Select(pose => SkinEditorPreviewMotion.GetWeaponRotation(pose, 1)).ToArray();
	if (MathF.Abs(rotations[0] + MathF.PI / 2f) > 0.0001f ||
		MathF.Abs(rotations[^1] - MathF.PI / 2f) > 0.0001f)
		throw new InvalidOperationException("Body-action preview weapon does not cover the expected 180-degree arc.");
	for (int index = 1; index < rotations.Length; index++)
	{
		if (rotations[index] <= rotations[index - 1])
			throw new InvalidOperationException("Body-action preview weapon rotation is not monotonic.");
	}
	if (MathF.Abs(SkinEditorPreviewMotion.GetWeaponRotation(poses[0], -1) + rotations[0]) > 0.0001f)
		throw new InvalidOperationException("Body-action preview weapon rotation is not mirrored for left-facing poses.");
}

string[] LocalizationShape(string path)
{
	List<string> shape = new();
	bool inTriple = false;
	int current = -1;
	foreach (string line in File.ReadLines(path, Encoding.UTF8))
	{
		if (!inTriple)
		{
			System.Text.RegularExpressions.Match key = System.Text.RegularExpressions.Regex.Match(line, "^(\\s*)([A-Za-z][A-Za-z0-9]*):");
			if (key.Success)
			{
				current = shape.Count;
				shape.Add($"{key.Groups[1].Value.Length}:{key.Groups[2].Value}:");
			}
		}

		if (current >= 0)
		{
			foreach (System.Text.RegularExpressions.Match placeholder in System.Text.RegularExpressions.Regex.Matches(line, "\\{\\d+\\}"))
				shape[current] += placeholder.Value;
		}

		if (System.Text.RegularExpressions.Regex.Matches(line, "'''").Count % 2 == 1)
			inTriple = !inTriple;
	}
	return shape.Select(entry =>
	{
		string key = System.Text.RegularExpressions.Regex.Replace(entry, "\\{\\d+\\}", string.Empty);
		string placeholders = string.Concat(System.Text.RegularExpressions.Regex.Matches(entry, "\\{\\d+\\}")
			.Cast<System.Text.RegularExpressions.Match>().Select(match => match.Value).OrderBy(value => value, StringComparer.Ordinal));
		return key + placeholders;
	}).ToArray();
}

void TestCreatorProjectDeterministicExport()
{
	string project = CreateCreatorProject("creator-valid");
	string references = Path.Combine(project, "references");
	Directory.CreateDirectory(references);
	File.Copy(Path.Combine(root, "Assets", "TestSkin", "Stage1ExampleIcon.png"), Path.Combine(references, "reference.png"));
	string editorState = Path.Combine(project, "editor-state.json");
	File.WriteAllText(editorState, """{"layoutRevision":0,"previewWidth":637,"partWindowX":0.37,"note":"private creator state"}""");
	string first = SkinProjectPackage.Export(project, Path.Combine(tempRoot, "creator-first.cskin"));
	File.WriteAllText(editorState, """{"layoutRevision":999,"previewWidth":140,"partWindowX":0,"note":"different private editor state"}""");
	string second = SkinProjectPackage.Export(project, Path.Combine(tempRoot, "creator-second.cskin"));
	if (!File.ReadAllBytes(first).SequenceEqual(File.ReadAllBytes(second)))
		throw new InvalidOperationException("Equivalent creator project exports changed when only private editor layout state changed.");
	ValidatedSkinPackage package = SkinPackageImporter.ValidateAndRead(first);
	if (package.Manifest.Id != "author.test_skin")
		throw new InvalidOperationException("Creator export manifest changed unexpectedly.");
	using FileStream stream = File.OpenRead(first);
	using ZipArchive archive = new(stream, ZipArchiveMode.Read);
	if (archive.Entries.Any(entry => entry.FullName.StartsWith("references/", StringComparison.Ordinal)))
		throw new InvalidOperationException("Creator export leaked the private reference PNG into the sharing package.");
	if (archive.Entries.Any(entry => entry.FullName.Equals("editor-state.json", StringComparison.OrdinalIgnoreCase)))
		throw new InvalidOperationException("Creator export leaked editor settings or layout revision into the sharing package.");
}

void TestCreatorProjectRejectsWrongPng()
{
	string project = CreateCreatorProject("creator-wrong-png");
	File.Copy(Path.Combine(root, "Assets", "TestSkin", "Stage1ExampleIcon.png"), Path.Combine(project, "textures", "head.png"), overwrite: true);
	try
	{
		SkinProjectPackage.Export(project, Path.Combine(tempRoot, "creator-invalid.cskin"));
		throw new InvalidOperationException("Creator project with wrong head dimensions was accepted.");
	}
	catch (SkinPackageException exception) when (exception.ErrorCode == "png.dimensions")
	{
	}
}

void TestEditorStrokeUndoRedo()
{
	SkinEditorDocument editor = CreateEmptyEditor();
	SkinEditorPose idle = SkinEditorDocument.Poses[0];
	SkinEditorColor red = new(220, 30, 40, 255);
	editor.BeginStroke(SkinEditorPart.Head, idle, SkinEditorGender.Male);
	if (!editor.ApplyPixel(2, 3, red) || !editor.CommitStroke())
		throw new InvalidOperationException("Editor did not record a changed pixel stroke.");
	if (!editor.IsDirty || editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 2, 3) != red)
		throw new InvalidOperationException("Editor stroke did not update the selected cell.");
	if (!editor.Undo() || editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 2, 3).A != 0)
		throw new InvalidOperationException("Editor undo did not restore the original pixel.");
	if (!editor.Redo() || editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 2, 3) != red)
		throw new InvalidOperationException("Editor redo did not restore the stroke.");
	editor.MarkSaved();
	if (editor.IsDirty)
		throw new InvalidOperationException("Editor remained dirty after marking the current revision saved.");
}

void TestEditorSelectedPartCopy()
{
	SkinEditorDocument editor = CreateEmptyEditor();
	SkinEditorPose source = SkinEditorDocument.Poses.Single(pose => pose.Name == "Body Action 1");
	SkinEditorPose target = SkinEditorDocument.Poses.Single(pose => pose.Name == "Body Action 2");
	SkinEditorColor sourceColor = new(220, 30, 40, 255);
	SkinEditorColor targetColor = new(20, 80, 230, 255);

	editor.BeginStroke(SkinEditorPart.Head, source, SkinEditorGender.Male);
	editor.ApplyPixel(4, 5, sourceColor);
	editor.CommitStroke();
	editor.BeginStroke(SkinEditorPart.Head, target, SkinEditorGender.Male);
	editor.ApplyPixel(4, 5, targetColor);
	editor.CommitStroke();

	if (!editor.CopyPartToPose(SkinEditorPart.Head, source, target, SkinEditorGender.Male) ||
		editor.ReadTargetPixel(SkinEditorPart.Head, target, SkinEditorGender.Male, 4, 5) != sourceColor)
		throw new InvalidOperationException("Selected part was not copied to the target pose.");
	if (editor.ReadTargetPixel(SkinEditorPart.Legs, target, SkinEditorGender.Male, 4, 5).A != 0)
		throw new InvalidOperationException("Copying the selected part changed another atlas part.");
	if (!editor.Undo() || editor.ReadTargetPixel(SkinEditorPart.Head, target, SkinEditorGender.Male, 4, 5) != targetColor)
		throw new InvalidOperationException("Selected-part copy was not undoable as one stroke.");
}

void TestEditorAnimationSequenceImport()
{
	SkinEditorDocument editor = CreateEmptyEditor();
	SkinEditorPose[] poses = SkinEditorDocument.Poses.Where(pose => pose.State == "jump-air").ToArray();
	SkinEditorColor first = new(220, 30, 40, 255);
	SkinEditorColor second = new(20, 180, 90, 255);
	byte[] pixels = new byte[poses.Length * SkinEditorDocument.CellWidth * SkinEditorDocument.CellHeight * 4];
	int sequenceWidth = poses.Length * SkinEditorDocument.CellWidth;
	WriteReferencePixel(pixels, sequenceWidth, 2, 3, first);
	WriteReferencePixel(pixels, sequenceWidth, SkinEditorDocument.CellWidth + 4, 5, second);
	SkinReferenceImage sequence = new(sequenceWidth, SkinEditorDocument.CellHeight, pixels);

	SkinEditorSequenceImportResult result = editor.ImportAnimationSequence(SkinEditorPart.Head, poses, SkinEditorGender.Male, sequence);
	if (result.Status != SkinEditorSequenceImportStatus.Imported || result.FrameCount != 2 || result.UniqueSlotCount != 2)
		throw new InvalidOperationException("Animation sequence import returned unexpected metadata.");
	if (editor.ReadTargetPixel(SkinEditorPart.Head, poses[0], SkinEditorGender.Male, 2, 3) != first ||
		editor.ReadTargetPixel(SkinEditorPart.Head, poses[1], SkinEditorGender.Male, 4, 5) != second)
		throw new InvalidOperationException("Animation sequence frames were not split into their target poses.");
	if (editor.ReadTargetPixel(SkinEditorPart.Legs, poses[0], SkinEditorGender.Male, 2, 3).A != 0)
		throw new InvalidOperationException("Animation sequence import modified a non-selected part.");
	if (editor.UndoStrokeCount != 1 || !editor.Undo() ||
		editor.ReadTargetPixel(SkinEditorPart.Head, poses[0], SkinEditorGender.Male, 2, 3).A != 0 ||
		editor.ReadTargetPixel(SkinEditorPart.Head, poses[1], SkinEditorGender.Male, 4, 5).A != 0)
		throw new InvalidOperationException("Animation sequence import was not undoable as one operation.");

	try
	{
		editor.ImportAnimationSequence(SkinEditorPart.Head, poses, SkinEditorGender.Male,
			new SkinReferenceImage(SkinEditorDocument.CellWidth, SkinEditorDocument.CellHeight,
				new byte[SkinEditorDocument.CellWidth * SkinEditorDocument.CellHeight * 4]));
		throw new InvalidOperationException("Animation sequence with wrong dimensions was accepted.");
	}
	catch (ArgumentException)
	{
	}
}

void TestEditorAnimationSequenceSharedSlotGuard()
{
	SkinEditorDocument editor = CreateEmptyEditor();
	SkinEditorPose[] poses = SkinEditorDocument.Poses.Where(pose => pose.State == "body-action").ToArray();
	int sequenceWidth = poses.Length * SkinEditorDocument.CellWidth;
	byte[] conflictingPixels = new byte[sequenceWidth * SkinEditorDocument.CellHeight * 4];
	WriteReferencePixel(conflictingPixels, sequenceWidth, 1, 1, new SkinEditorColor(220, 30, 40, 255));
	WriteReferencePixel(conflictingPixels, sequenceWidth, SkinEditorDocument.CellWidth + 1, 1, new SkinEditorColor(20, 180, 90, 255));
	SkinEditorSequenceImportResult conflict = editor.ImportAnimationSequence(SkinEditorPart.Torso, poses, SkinEditorGender.Male,
		new SkinReferenceImage(sequenceWidth, SkinEditorDocument.CellHeight, conflictingPixels));
	if (conflict.Status != SkinEditorSequenceImportStatus.SharedSlotConflict || conflict.FirstFrameIndex != 0 ||
		conflict.ConflictingFrameIndex != 1 || editor.IsDirty)
		throw new InvalidOperationException("Shared native atlas slots did not reject conflicting sequence frames safely.");

	byte[] identicalPixels = new byte[sequenceWidth * SkinEditorDocument.CellHeight * 4];
	SkinEditorColor shared = new(90, 120, 230, 255);
	for (int frame = 0; frame < poses.Length; frame++)
		WriteReferencePixel(identicalPixels, sequenceWidth, frame * SkinEditorDocument.CellWidth + 3, 4, shared);
	SkinEditorSequenceImportResult imported = editor.ImportAnimationSequence(SkinEditorPart.Torso, poses, SkinEditorGender.Male,
		new SkinReferenceImage(sequenceWidth, SkinEditorDocument.CellHeight, identicalPixels));
	if (imported.Status != SkinEditorSequenceImportStatus.Imported || imported.UniqueSlotCount != 1 ||
		editor.ReadTargetPixel(SkinEditorPart.Torso, poses[0], SkinEditorGender.Female, 3, 4) != shared)
		throw new InvalidOperationException("Identical shared-slot sequence frames were not imported or gender-synchronized correctly.");
}

void TestEditorGenderSynchronization()
{
	SkinEditorDocument editor = CreateEmptyEditor();
	SkinEditorPose idle = SkinEditorDocument.Poses[0];
	SkinEditorColor edit = new(40, 220, 100, 255);

	editor.BeginStroke(SkinEditorPart.Torso, idle, SkinEditorGender.Male);
	editor.ApplyPixel(3, 3, edit);
	editor.CommitStroke();

	if (editor.ReadTargetPixel(SkinEditorPart.Torso, idle, SkinEditorGender.Male, 3, 3) != edit ||
		editor.ReadTargetPixel(SkinEditorPart.Torso, idle, SkinEditorGender.Female, 3, 3) != edit)
		throw new InvalidOperationException("Gender-specific torso cells did not synchronize from the selected canonical cell.");

	if (!editor.Undo() ||
		editor.ReadTargetPixel(SkinEditorPart.Torso, idle, SkinEditorGender.Male, 3, 3).A != 0 ||
		editor.ReadTargetPixel(SkinEditorPart.Torso, idle, SkinEditorGender.Female, 3, 3).A != 0)
		throw new InvalidOperationException("Synchronized gender-cell edits were not undone as one stroke.");
}

void TestEditorPoseCompositionAndMirror()
{
	SkinEditorDocument editor = CreateEmptyEditor();
	SkinEditorPose idle = SkinEditorDocument.Poses[0];
	SkinEditorColor blue = new(20, 80, 230, 255);
	editor.BeginStroke(SkinEditorPart.Legs, idle, SkinEditorGender.Male);
	editor.ApplyPixel(1, 10, blue);
	editor.CommitStroke();
	byte[] normal = editor.Compose(idle, SkinEditorGender.Male, mirror: false);
	byte[] mirror = editor.Compose(idle, SkinEditorGender.Male, mirror: true);
	if (ReadEditorPixel(normal, 1, 10) != blue)
		throw new InvalidOperationException("Editor composition omitted the selected runtime cell.");
	if (ReadEditorPixel(mirror, SkinEditorDocument.CellWidth - 2, 10) != blue)
		throw new InvalidOperationException("Editor mirror preview did not flip the composite pixel.");
}

void TestEditorSelectedPartComposition()
{
	SkinEditorDocument editor = CreateEmptyEditor();
	SkinEditorPose idle = SkinEditorDocument.Poses[0];
	SkinEditorColor headColor = new(230, 40, 50, 255);
	SkinEditorColor legsColor = new(20, 90, 220, 255);
	editor.BeginStroke(SkinEditorPart.Head, idle, SkinEditorGender.Male);
	editor.ApplyPixel(2, 3, headColor);
	editor.CommitStroke();
	editor.BeginStroke(SkinEditorPart.Legs, idle, SkinEditorGender.Male);
	editor.ApplyPixel(4, 5, legsColor);
	editor.CommitStroke();

	byte[] headOnly = editor.ComposeSelectedPart(SkinEditorPart.Head, idle, SkinEditorGender.Male, mirror: false);
	if (ReadEditorPixel(headOnly, 2, 3) != headColor || ReadEditorPixel(headOnly, 4, 5).A != 0)
		throw new InvalidOperationException("Selected-part composition included another component or omitted the selected component.");
	byte[] mirroredLegs = editor.ComposeSelectedPart(SkinEditorPart.Legs, idle, SkinEditorGender.Male, mirror: true);
	if (ReadEditorPixel(mirroredLegs, SkinEditorDocument.CellWidth - 5, 5) != legsColor || ReadEditorPixel(mirroredLegs, 2, 3).A != 0)
		throw new InvalidOperationException("Selected-part composition did not preserve mirror behavior or isolation.");
}

void TestEditorReferenceCropMirrorAndUndo()
{
	SkinEditorDocument editor = CreateEmptyEditor();
	SkinEditorPose idle = SkinEditorDocument.Poses[0];
	byte[] source = new byte[4 * 3 * 4];
	WriteReferencePixel(source, 4, 1, 1, new SkinEditorColor(220, 30, 40, 255));
	WriteReferencePixel(source, 4, 3, 2, new SkinEditorColor(20, 180, 90, 200));
	SkinReferenceImage reference = new(4, 3, source);

	if (!editor.ApplyReference(SkinEditorPart.Head, idle, SkinEditorGender.Male, reference,
		offsetX: 5, offsetY: 7, referenceMirror: false, previewMirror: false, replace: false))
		throw new InvalidOperationException("Reference overlay did not create an undoable stroke.");
	if (editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 6, 8) != new SkinEditorColor(220, 30, 40, 255) ||
		editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 8, 9) != new SkinEditorColor(20, 180, 90, 200))
		throw new InvalidOperationException("Reference offset/crop mapping was incorrect.");
	if (editor.UndoStrokeCount != 1 || !editor.Undo() || editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 6, 8).A != 0)
		throw new InvalidOperationException("Reference overlay was not reverted as one undo operation.");

	if (!editor.ApplyReference(SkinEditorPart.Head, idle, SkinEditorGender.Male, reference,
		offsetX: 5, offsetY: 7, referenceMirror: true, previewMirror: true, replace: false))
		throw new InvalidOperationException("Mirrored reference overlay did not change pixels.");
	// Source x=3 mirrors to visual x=5, then preview mirroring writes target x=34.
	if (editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 34, 9) != new SkinEditorColor(20, 180, 90, 200))
		throw new InvalidOperationException("Reference-image mirror and preview mirror were not applied in the correct coordinate spaces.");
}

void TestEditorReferenceOverlayIsolation()
{
	SkinEditorDocument editor = CreateEmptyEditor();
	SkinEditorPose idle = SkinEditorDocument.Poses[0];
	SkinEditorColor original = new(40, 80, 220, 255);
	editor.BeginStroke(SkinEditorPart.Head, idle, SkinEditorGender.Male);
	editor.ApplyPixel(1, 1, original);
	editor.ApplyPixel(2, 2, original);
	editor.CommitStroke();
	editor.MarkSaved();

	byte[] source = new byte[2 * 2 * 4];
	SkinEditorColor replacement = new(230, 160, 20, 255);
	WriteReferencePixel(source, 2, 0, 0, replacement);
	SkinReferenceImage reference = new(2, 2, source);
	if (!editor.ApplyReference(SkinEditorPart.Head, idle, SkinEditorGender.Male, reference,
		offsetX: 1, offsetY: 1, referenceMirror: false, previewMirror: false, replace: false))
		throw new InvalidOperationException("Reference overlay did not change the selected target.");
	if (editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 1, 1) != replacement ||
		editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 2, 2) != original)
		throw new InvalidOperationException("Overlay did not preserve pixels beneath transparent reference areas.");
	if (editor.ReadTargetPixel(SkinEditorPart.Legs, idle, SkinEditorGender.Male, 1, 1).A != 0)
		throw new InvalidOperationException("Reference overlay escaped the selected component.");

	if (!editor.ApplyReference(SkinEditorPart.Head, idle, SkinEditorGender.Male, reference,
		offsetX: 1, offsetY: 1, referenceMirror: false, previewMirror: false, replace: true))
		throw new InvalidOperationException("Reference replacement did not change the selected target.");
	if (editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 1, 1) != replacement ||
		editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 2, 2).A != 0)
		throw new InvalidOperationException("Replacement did not clear transparent areas in the selected component.");
	if (editor.ApplyReference(SkinEditorPart.Head, idle, SkinEditorGender.Male, reference,
		offsetX: 200, offsetY: 200, referenceMirror: false, previewMirror: false, replace: true) ||
		editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 1, 1) != replacement)
		throw new InvalidOperationException("An empty cropped reference area cleared the selected component.");
}

void TestEditorFloatingSelectionCopy()
{
	SkinEditorDocument editor = CreateEmptyEditor();
	SkinEditorPose source = SkinEditorDocument.Poses.Single(pose => pose.Name == "Body Action 1");
	SkinEditorPose target = SkinEditorDocument.Poses.Single(pose => pose.Name == "Body Action 2");
	SkinEditorColor red = new(230, 40, 50, 255);
	SkinEditorColor green = new(30, 210, 90, 255);
	SkinEditorColor preserved = new(20, 80, 230, 255);
	editor.BeginStroke(SkinEditorPart.Head, target, SkinEditorGender.Male);
	editor.ApplyPixel(39, 8, preserved);
	editor.CommitStroke();
	editor.MarkSaved();

	SkinEditorColor[] selection = { red, SkinEditorColor.Transparent, green };
	if (!editor.ApplyFloatingSelection(SkinEditorPart.Head, source, target, SkinEditorGender.Male,
		sourceX: 2, sourceY: 4, width: 3, height: 1, pixels: selection,
		destinationX: 38, destinationY: 8, sourceMirror: false, targetMirror: false, move: false))
		throw new InvalidOperationException("Cross-frame floating copy did not create a stroke.");
	if (editor.ReadTargetPixel(SkinEditorPart.Head, target, SkinEditorGender.Male, 38, 8) != red ||
		editor.ReadTargetPixel(SkinEditorPart.Head, target, SkinEditorGender.Male, 39, 8) != preserved)
		throw new InvalidOperationException("Floating copy did not preserve transparent targets or crop the right edge.");
	if (editor.ReadTargetPixel(SkinEditorPart.Head, source, SkinEditorGender.Male, 2, 4).A != 0)
		throw new InvalidOperationException("Floating copy modified its source frame.");
	if (!editor.Undo() || editor.ReadTargetPixel(SkinEditorPart.Head, target, SkinEditorGender.Male, 38, 8).A != 0 ||
		editor.ReadTargetPixel(SkinEditorPart.Head, target, SkinEditorGender.Male, 39, 8) != preserved)
		throw new InvalidOperationException("Floating copy was not undone as one stroke.");
}

void TestEditorFloatingSelectionMove()
{
	SkinEditorDocument editor = CreateEmptyEditor();
	SkinEditorPose idle = SkinEditorDocument.Poses[0];
	SkinEditorColor red = new(230, 40, 50, 255);
	SkinEditorColor green = new(30, 210, 90, 255);
	editor.BeginStroke(SkinEditorPart.Head, idle, SkinEditorGender.Male);
	editor.ApplyPixel(1, 3, red);
	editor.ApplyPixel(3, 3, green);
	editor.CommitStroke();
	editor.MarkSaved();

	SkinEditorColor[] selection = { red, SkinEditorColor.Transparent, green };
	if (!editor.ApplyFloatingSelection(SkinEditorPart.Head, idle, idle, SkinEditorGender.Male,
		sourceX: 1, sourceY: 3, width: 3, height: 1, pixels: selection,
		destinationX: 39, destinationY: 5, sourceMirror: false, targetMirror: false, move: true))
		throw new InvalidOperationException("Floating move did not create a stroke.");
	if (editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 1, 3).A != 0 ||
		editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 3, 3).A != 0 ||
		editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 39, 5) != red)
		throw new InvalidOperationException("Floating move did not clear opaque source pixels or crop its destination.");
	if (!editor.Undo() || editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 1, 3) != red ||
		editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 3, 3) != green ||
		editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 39, 5).A != 0)
		throw new InvalidOperationException("Floating move was not undone as one stroke.");
}

void TestEditorSharedSlotReporting()
{
	SkinEditorDocument editor = CreateEmptyEditor();
	SkinEditorPose action = SkinEditorDocument.Poses.Single(pose => pose.Name == "Body Action 2");
	string legsSummary = editor.GetAffectedPoseSummary(SkinEditorPart.Legs, action, SkinEditorGender.Male);
	if (!legsSummary.Contains("Idle", StringComparison.Ordinal) || !legsSummary.Contains("Body Action 4", StringComparison.Ordinal))
		throw new InvalidOperationException("Editor did not report poses sharing legs slot 00.");
	SkinEditorPose move = SkinEditorDocument.Poses.Single(pose => pose.Name == "Ground Move 05");
	string armSummary = editor.GetAffectedPoseSummary(SkinEditorPart.FrontArm, move, SkinEditorGender.Male);
	if (!armSummary.Contains("Ground Move 06", StringComparison.Ordinal) || !armSummary.Contains("Jump/Air 2", StringComparison.Ordinal))
		throw new InvalidOperationException("Editor did not report poses sharing a composite arm cell.");
}

void TestEditorUndoHistoryBounded()
{
	SkinEditorDocument editor = CreateEmptyEditor();
	SkinEditorPose idle = SkinEditorDocument.Poses[0];
	for (int stroke = 0; stroke < SkinEditorDocument.MaxUndoStrokes + 20; stroke++)
	{
		editor.BeginStroke(SkinEditorPart.Head, idle, SkinEditorGender.Male);
		editor.ApplyPixel(0, 0, new SkinEditorColor((byte)(stroke + 1), 0, 0, 255));
		editor.CommitStroke();
	}
	if (editor.UndoStrokeCount > SkinEditorDocument.MaxUndoStrokes || editor.UndoBytes > SkinEditorDocument.MaxUndoBytes)
		throw new InvalidOperationException("Editor undo history exceeded its configured limits.");
}

void TestEditorPngEncoding()
{
	byte[] rgba = new byte[4 * 3 * 4];
	for (int index = 0; index < rgba.Length; index++)
		rgba[index] = (byte)(index * 17);
	byte[] first = RgbaPngEncoder.Encode(rgba, 4, 3);
	byte[] second = RgbaPngEncoder.Encode(rgba, 4, 3);
	PngInspector.ValidateRgba(first, 4, 3, "editor.png");
	if (!first.SequenceEqual(second))
		throw new InvalidOperationException("Editor PNG encoding was not deterministic.");
	if (!DecodeEditorPngPayload(first, 4, 3).SequenceEqual(rgba))
		throw new InvalidOperationException("Editor PNG encoding did not preserve RGBA pixels.");
}

void TestEditorFloodFillConnectivity()
{
	SkinEditorDocument editor = CreateEmptyEditor();
	SkinEditorPose idle = SkinEditorDocument.Poses[0];
	SkinEditorColor border = new(12, 30, 80, 255), paint = new(90, 210, 160, 180);
	editor.BeginStroke(SkinEditorPart.Head, idle, SkinEditorGender.Male);
	for (int y = 0; y < SkinEditorDocument.CellHeight; y++) editor.ApplyPixel(10, y, border);
	editor.CommitStroke();
	int before = editor.UndoStrokeCount;
	if (!editor.FloodFill(SkinEditorPart.Head, idle, SkinEditorGender.Male, 0, 0, paint) || editor.UndoStrokeCount != before + 1)
		throw new InvalidOperationException("A complete flood fill must commit as exactly one stroke.");
	if (editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 9, 55) != paint ||
		editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 10, 55) != border ||
		editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 11, 55).A != 0 ||
		editor.ReadTargetPixel(SkinEditorPart.Legs, idle, SkinEditorGender.Male, 0, 0).A != 0 ||
		editor.ReadTargetPixel(SkinEditorPart.Head, SkinEditorDocument.Poses[1], SkinEditorGender.Male, 0, 0).A != 0)
		throw new InvalidOperationException("Flood fill crossed a boundary, part or animation cell.");
	if (!editor.Undo() || editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 0, 0).A != 0)
		throw new InvalidOperationException("Flood fill did not undo atomically.");

	SkinEditorDocument diagonal = CreateEmptyEditor();
	diagonal.BeginStroke(SkinEditorPart.Head, idle, SkinEditorGender.Male);
	diagonal.ApplyPixel(1, 0, border); diagonal.ApplyPixel(0, 1, border);
	diagonal.CommitStroke();
	diagonal.FloodFill(SkinEditorPart.Head, idle, SkinEditorGender.Male, 0, 0, paint);
	if (diagonal.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 1, 1).A != 0)
		throw new InvalidOperationException("Flood fill incorrectly connected diagonal-only neighbors.");
}

void TestEditorFloodFillTransparency()
{
	SkinEditorDocument editor = CreateEmptyEditor();
	SkinEditorPose idle = SkinEditorDocument.Poses[0];
	SkinEditorColor transparentRgb = new(240, 120, 60, 0), paint = new(100, 40, 210, 128);
	editor.BeginStroke(SkinEditorPart.Head, idle, SkinEditorGender.Male);
	editor.ApplyPixel(2, 2, transparentRgb);
	editor.ApplyPixel(3, 2, new SkinEditorColor(1, 2, 3, 0));
	editor.ApplyPixel(4, 2, new SkinEditorColor(0, 0, 0, 1));
	editor.CommitStroke();
	editor.FloodFill(SkinEditorPart.Head, idle, SkinEditorGender.Male, 0, 0, paint);
	if (editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 2, 2) != paint ||
		editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 3, 2) != paint ||
		editor.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 4, 2).A != 1)
		throw new InvalidOperationException("Transparent hidden RGB must be ignored, but nonzero alpha must match exactly.");

	SkinEditorDocument exact = CreateEmptyEditor();
	exact.BeginStroke(SkinEditorPart.Head, idle, SkinEditorGender.Male);
	exact.ApplyPixel(0, 0, new SkinEditorColor(10, 20, 30, 100));
	exact.ApplyPixel(1, 0, new SkinEditorColor(10, 20, 30, 101));
	exact.ApplyPixel(0, 1, new SkinEditorColor(10, 20, 31, 100));
	exact.CommitStroke();
	exact.FloodFill(SkinEditorPart.Head, idle, SkinEditorGender.Male, 0, 0, paint);
	if (exact.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 1, 0).A != 101 ||
		exact.ReadTargetPixel(SkinEditorPart.Head, idle, SkinEditorGender.Male, 0, 1).B != 31)
		throw new InvalidOperationException("Flood fill merged nonidentical visible RGBA colors.");
}

void TestEditorShapeLineRectangle()
{
	var diagonal = SkinEditorDrawing.GetShapePixels(SkinEditorTool.Line, -2, -2, 4, 4, false).ToHashSet();
	if (!diagonal.SetEquals(Enumerable.Range(0, 5).Select(value => (value, value))))
		throw new InvalidOperationException("Clipped line omitted its endpoint or changed its slope.");
	var outline = SkinEditorDrawing.GetShapePixels(SkinEditorTool.Rectangle, 3, 4, 1, 2, false).ToHashSet();
	var filled = SkinEditorDrawing.GetShapePixels(SkinEditorTool.Rectangle, 3, 4, 1, 2, true).ToHashSet();
	if (outline.Count != 8 || outline.Contains((2, 3)) || filled.Count != 9 || !filled.Contains((2, 3)))
		throw new InvalidOperationException("Rectangle outline, solid or reversed bounds were incorrect.");
	var clipped = SkinEditorDrawing.GetShapePixels(SkinEditorTool.Rectangle, -2, -2, 1, 1, false).ToHashSet();
	if (!clipped.SetEquals(new[] { (0, 1), (1, 0), (1, 1) }))
		throw new InvalidOperationException("Rectangle was clamped into a false border instead of cropped.");
}

void TestEditorEllipseGeometry()
{
	foreach ((int width, int height) in new[] { (3, 3), (4, 5), (7, 4), (12, 15) })
	{
		var outline = SkinEditorDrawing.GetShapePixels(SkinEditorTool.Ellipse, 5, 7, 5 + width - 1, 7 + height - 1, false).ToHashSet();
		var filled = SkinEditorDrawing.GetShapePixels(SkinEditorTool.Ellipse, 5, 7, 5 + width - 1, 7 + height - 1, true).ToHashSet();
		if (outline.Count == 0 || !outline.All(pixel => filled.Contains(pixel)) ||
			!outline.All(pixel => outline.Contains((10 + width - 1 - pixel.X, pixel.Y)) && outline.Contains((pixel.X, 14 + height - 1 - pixel.Y))))
			throw new InvalidOperationException("Ellipse was asymmetric or its fill differed from the outline silhouette.");
	}
	if (SkinEditorDrawing.GetShapePixels(SkinEditorTool.Ellipse, 9, 10, 9, 10, false).Count != 1 ||
		SkinEditorDrawing.GetShapePixels(SkinEditorTool.Ellipse, 9, 10, 9, 14, true).Count != 5 ||
		SkinEditorDrawing.GetShapePixels(SkinEditorTool.Ellipse, 9, 10, 13, 10, false).Count != 5)
		throw new InvalidOperationException("Degenerate ellipse did not reduce to a pixel or line.");
}

void TestEditorShapeUndoGender()
{
	SkinEditorDocument editor = CreateEmptyEditor();
	SkinEditorPose idle = SkinEditorDocument.Poses[0];
	SkinEditorColor paint = new(24, 210, 190, 160);
	if (!editor.ApplyShape(SkinEditorPart.Torso, idle, SkinEditorGender.Male, SkinEditorTool.Rectangle, 2, 3, 7, 9, paint, true) ||
		editor.UndoStrokeCount != 1 || !editor.IsDirty)
		throw new InvalidOperationException("Solid shape was not one dirty undo operation.");
	foreach (SkinEditorGender gender in Enum.GetValues<SkinEditorGender>())
		if (editor.ReadTargetPixel(SkinEditorPart.Torso, idle, gender, 4, 5) != paint)
			throw new InvalidOperationException("Shape did not synchronize the corresponding gender cell.");
	if (!editor.Undo() || editor.IsDirty || editor.ReadTargetPixel(SkinEditorPart.Torso, idle, SkinEditorGender.Female, 4, 5).A != 0 ||
		!editor.Redo() || editor.ReadTargetPixel(SkinEditorPart.Torso, idle, SkinEditorGender.Female, 4, 5) != paint)
		throw new InvalidOperationException("Shape undo/redo did not atomically preserve both gender cells and dirty state.");
	if (editor.ReadTargetPixel(SkinEditorPart.FrontArm, idle, SkinEditorGender.Male, 4, 5).A != 0)
		throw new InvalidOperationException("Shape escaped the selected body part.");
}

void TestEditorDrawingUnchanged()
{
	SkinEditorDocument editor = CreateEmptyEditor();
	SkinEditorPose idle = SkinEditorDocument.Poses[0];
	SkinEditorColor paint = new(12, 210, 80, 255);
	editor.ApplyShape(SkinEditorPart.Head, idle, SkinEditorGender.Male, SkinEditorTool.Line, 0, 0, 2, 2, paint, false);
	editor.Undo();
	long revision = editor.ContentRevision;
	if (editor.FloodFill(SkinEditorPart.Head, idle, SkinEditorGender.Male, 0, 0, new SkinEditorColor(44, 55, 66, 0)) ||
		editor.ApplyShape(SkinEditorPart.Head, idle, SkinEditorGender.Male, SkinEditorTool.Rectangle, -5, -5, -1, -1, paint, false) ||
		editor.ApplyShape(SkinEditorPart.Head, idle, SkinEditorGender.Male, SkinEditorTool.Line, 0, 0, 2, 2, SkinEditorColor.Transparent, false) ||
		editor.UndoStrokeCount != 0 || !editor.CanRedo || editor.ContentRevision != revision)
		throw new InvalidOperationException("Unchanged fill/shape created history, invalidated redo or changed content revision.");
	if (!editor.Redo()) throw new InvalidOperationException("Unchanged operations lost redo.");
	int strokes = editor.UndoStrokeCount;
	if (editor.ApplyShape(SkinEditorPart.Head, idle, SkinEditorGender.Male, SkinEditorTool.Line, 0, 0, 2, 2, paint, false) || editor.UndoStrokeCount != strokes)
		throw new InvalidOperationException("Reapplying an identical shape created another undo operation.");
}

void TestEditorShapeBoundsMatrix()
{
	foreach (SkinEditorTool tool in new[] { SkinEditorTool.Line, SkinEditorTool.Rectangle, SkinEditorTool.Ellipse })
		foreach (bool filled in new[] { false, true })
			foreach ((int x0, int y0, int x1, int y1) in new[] { (-5, -3, 45, 60), (0, 0, 39, 55), (20, 8, 21, 36), (0, 55, 39, 0), (-2, 30, 8, 40) })
			{
				var pixels = SkinEditorDrawing.GetShapePixels(tool, x0, y0, x1, y1, filled);
				var reversed = SkinEditorDrawing.GetShapePixels(tool, x1, y1, x0, y0, filled);
				if (pixels.Count != pixels.Distinct().Count() || pixels.Any(pixel => pixel.X < 0 || pixel.X >= 40 || pixel.Y < 0 || pixel.Y >= 56) ||
					!pixels.ToHashSet().SetEquals(reversed))
					throw new InvalidOperationException("Shape geometry was duplicated, out of bounds or dependent on drag direction.");
			}
}

void TestEditorViewportZoomAnchor()
{
	foreach (int oldZoom in new[] { 1, 2, 8, 16, 32 })
		foreach (int newZoom in new[] { 1, 2, 8, 16, 32 })
		{
			const float viewportX = 120.5f, viewportY = 86.25f, width = 740.5f, height = 540.25f;
			const float mouseX = 580.75f, mouseY = 310.625f, panX = 3.125f, panY = -6.5f;
			var before = SkinEditorViewport.GetOrigin(viewportX, viewportY, width, height, oldZoom, panX, panY);
			var newPan = SkinEditorViewport.ZoomAt(viewportX, viewportY, width, height, oldZoom, newZoom, panX, panY, mouseX, mouseY);
			var after = SkinEditorViewport.GetOrigin(viewportX, viewportY, width, height, newZoom, newPan.PanX, newPan.PanY);
			if (Math.Abs((mouseX - before.X) / oldZoom - (mouseX - after.X) / newZoom) > 0.0001f ||
				Math.Abs((mouseY - before.Y) / oldZoom - (mouseY - after.Y) / newZoom) > 0.0001f)
				throw new InvalidOperationException("Zoom moved the source coordinate beneath the cursor.");
		}
}

void TestEditorViewportPanMirror()
{
	const float viewportX = 100, viewportY = 60, width = 600, height = 500;
	const int zoom = 8;
	const float panX = 2.5f, panY = -3.25f;
	var origin = SkinEditorViewport.GetOrigin(viewportX, viewportY, width, height, zoom, panX, panY);
	float mouseX = origin.X + 7.5f * zoom, mouseY = origin.Y + 20.5f * zoom;
	if (!SkinEditorViewport.TryGetPixel(viewportX, viewportY, width, height, zoom, panX, panY, mouseX, mouseY, false, out int x, out int y) || x != 7 || y != 20 ||
		!SkinEditorViewport.TryGetPixel(viewportX, viewportY, width, height, zoom, panX, panY, mouseX, mouseY, true, out int mirrorX, out int mirrorY) || mirrorX != 32 || mirrorY != 20)
		throw new InvalidOperationException("Pan, zoom and mirror did not map the mouse to the same source pixel.");
	var centered = SkinEditorViewport.GetOrigin(0, 0, 400, 560, 10, 0, 0);
	if (centered != (0f, 0f)) throw new InvalidOperationException("Canvas was not centered within an exactly matching viewport.");
}

void TestEditorViewportClipping()
{
	var origin = SkinEditorViewport.GetOrigin(0, 0, 800, 800, 8, 0, 0);
	if (SkinEditorViewport.TryGetPixel(0, 0, 800, 800, 8, 0, 0, origin.X - 0.25f, origin.Y + 4, false, out _, out _) ||
		SkinEditorViewport.TryGetPixel(0, 0, 800, 800, 8, 0, 0, origin.X + 4, origin.Y - 0.25f, true, out _, out _) ||
		SkinEditorViewport.TryGetPixel(0, 0, 800, 800, 8, 0, 0, origin.X + 40 * 8, origin.Y + 4, false, out _, out _) ||
		SkinEditorViewport.TryGetPixel(0, 0, 800, 800, 8, 0, 0, origin.X + 4, origin.Y + 56 * 8, false, out _, out _))
		throw new InvalidOperationException("Canvas hit test rounded negative coordinates into a pixel or included the far edge.");
	// The oversized canvas covers this point, but the viewport clips it away.
	if (SkinEditorViewport.TryGetPixel(100, 100, 100, 100, 16, 0, 0, 99, 150, false, out _, out _) ||
		SkinEditorViewport.TryGetPixel(100, 100, 100, 100, 16, 0, 0, 200, 150, false, out _, out _) ||
		!SkinEditorViewport.TryGetPixel(100, 100, 100, 100, 16, 0, 0, 150, 150, false, out int x, out int y) || x != 20 || y != 28)
		throw new InvalidOperationException("Canvas hit test ignored viewport clipping.");
}

void TestSkinPreviewCachePolicy()
{
	SkinPreviewCachePolicy policy = new(24);
	for (int index = 0; index < 24; index++)
	{
		if (policy.Touch(index.ToString(System.Globalization.CultureInfo.InvariantCulture)) != null || policy.Count != index + 1)
			throw new InvalidOperationException("The preview cache evicted an entry before reaching its 24-texture limit.");
	}
	if (policy.Touch("0") != null || policy.Count != 24 || policy.Touch("24") != "1" || policy.Count != 24)
		throw new InvalidOperationException("The preview cache did not refresh an existing hit before LRU eviction.");
	if (policy.Touch("0") != null || policy.Count != 24)
		throw new InvalidOperationException("Repeated hits grew the preview cache or retired the most recent texture.");
	policy.Remove("5"); policy.Remove("5"); policy.Remove("not-present");
	if (policy.Count != 23 || policy.Touch("new") != null || policy.Count != 24)
		throw new InvalidOperationException("Removing a cached preview did not release exactly one cache slot.");
	policy.Clear();
	if (policy.Count != 0 || policy.Touch("after-clear") != null || policy.Count != 1)
		throw new InvalidOperationException("Clearing previews did not reset both the entries and their eviction order.");
	SkinPreviewCachePolicy single = new(1);
	if (single.Touch("a") != null || single.Touch("a") != null || single.Touch("b") != "a" || single.Count != 1)
		throw new InvalidOperationException("Single-slot preview cache violated hit or eviction behavior.");
}

void TestSkinPreviewCacheRandomized()
{
	const int capacity = 24;
	SkinPreviewCachePolicy policy = new(capacity);
	List<string> reference = new();
	Random random = new(24056);
	for (int index = 0; index < 1000; index++)
	{
		string key = "skin-" + random.Next(60).ToString(System.Globalization.CultureInfo.InvariantCulture);
		string? expectedRetired = null;
		if (!reference.Remove(key) && reference.Count == capacity)
		{
			expectedRetired = reference[0]; reference.RemoveAt(0);
		}
		reference.Add(key);
		string? actualRetired = policy.Touch(key);
		if (actualRetired != expectedRetired || policy.Count != reference.Count || policy.Count > capacity)
			throw new InvalidOperationException($"Preview cache differs from the reference LRU after touch {index}.");
		if (index % 19 == 0)
		{
			string removed = "skin-" + random.Next(60).ToString(System.Globalization.CultureInfo.InvariantCulture);
			policy.Remove(removed); reference.Remove(removed);
		}
		if (index % 163 == 0) { policy.Clear(); reference.Clear(); }
		if (policy.Count != reference.Count)
			throw new InvalidOperationException("Preview removal or clearing left stale eviction nodes.");
	}
}

void TestSkinPreviewCacheInvalid()
{
	foreach (int capacity in new[] { 0, -1, int.MinValue })
	{
		bool rejected = false;
		try { _ = new SkinPreviewCachePolicy(capacity); }
		catch (ArgumentOutOfRangeException) { rejected = true; }
		if (!rejected) throw new InvalidOperationException("The preview cache accepted an invalid capacity.");
	}
	bool nullRejected = false;
	try { _ = new SkinPreviewCachePolicy(24).Touch(null!); }
	catch (ArgumentNullException) { nullRejected = true; }
	if (!nullRejected) throw new InvalidOperationException("A null preview key was accepted.");
}

void TestSkinBrowserLayout()
{
	foreach (float width in new[] { 0f, 1f, 100f, 319f, 320f, 540f, 619f, 620f, 640f, 819f, 820f, 960f, 1240f, 1920f })
		foreach (float height in new[] { 0f, 1f, 50f, 120f, 200f, 480f, 720f, 1080f })
		{
			SkinBrowserLayoutResult layout = SkinBrowserLayout.Calculate(width, height);
			float[] values = { layout.HeaderHeight, layout.FooterHeight, layout.PreviewX, layout.PreviewY, layout.PreviewWidth,
				layout.PreviewHeight, layout.ListX, layout.ListY, layout.ListWidth, layout.ListHeight };
			if (values.Any(value => !float.IsFinite(value) || value < 0) ||
				layout.HeaderHeight > height || layout.FooterHeight > height ||
				layout.PreviewX + layout.PreviewWidth > width + 0.001f || layout.ListX + layout.ListWidth > width + 0.001f ||
				layout.PreviewY + layout.PreviewHeight > height + 0.001f || layout.ListY + layout.ListHeight > height + 0.001f)
				throw new InvalidOperationException($"Browser geometry escapes its {width}x{height} available bounds.");
			if (width == 0 || height == 0)
			{
				if (layout != default) throw new InvalidOperationException("Empty browser dimensions produced nonempty geometry.");
				continue;
			}
			if (layout.Stacked != (width < 620))
				throw new InvalidOperationException("Narrow browser windows did not switch to a stacked preview and list.");
			if (layout.PreviewHeight > 0 && layout.ListHeight > 0 &&
				(layout.Stacked ? layout.PreviewY + layout.PreviewHeight > layout.ListY + 0.001f
					: layout.PreviewX + layout.PreviewWidth > layout.ListX + 0.001f))
				throw new InvalidOperationException("Browser preview and list overlap.");
		}
	foreach (float invalid in new[] { -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
	{
		if (SkinBrowserLayout.Calculate(invalid, 720) != default || SkinBrowserLayout.Calculate(1240, invalid) != default)
			throw new InvalidOperationException("Invalid browser dimensions did not resolve to bounded empty geometry.");
	}
}

void TestSkinBrowserRowLayout()
{
	foreach (float width in new[] { 0f, 1f, 15f, 24f, 60f, 160f, 200f, 280f, 394f, 400f, 424f, 620f, 980f })
		foreach (int requestedActions in new[] { -1, 0, 1, 2, 5, 8, 9 })
			foreach (bool radio in new[] { false, true })
			{
				SkinBrowserRowLayoutResult row = SkinBrowserLayout.Row(width, requestedActions, radio);
				int actions = Math.Clamp(requestedActions, 0, 8);
				float[] values = { row.Height, row.RadioX, row.ThumbnailX, row.TextX, row.TextWidth, row.ActionsX,
					row.ActionsY, row.ActionSize, row.ActionGap };
				if (values.Any(value => !float.IsFinite(value) || value < 0) || row.TextX + row.TextWidth > width + 0.001f)
					throw new InvalidOperationException("Browser row labels have invalid or overflowing bounds.");
				float previousRight = -1;
				for (int index = 0; index < actions; index++)
				{
					float left = row.ActionsX + index * (row.ActionSize + row.ActionGap), right = left + row.ActionSize;
					if (left < previousRight - 0.001f || right > width + 0.001f || row.ActionsY + row.ActionSize > row.Height + 0.001f)
						throw new InvalidOperationException($"Browser action {index + 1}/{actions} overlaps or is hidden at {width}px.");
					previousRight = right;
				}
				if (actions > 0 && row.TextWidth > 0 && !row.Wrapped && row.TextX + row.TextWidth > row.ActionsX - 4 + 0.001f)
					throw new InvalidOperationException("Browser action icons overlap their row's title.");
				if (actions > 0 && row.Wrapped && row.ActionsY < 64)
					throw new InvalidOperationException("Wrapped action icons did not move beneath the row text.");
			}
	foreach (float width in new[] { 320f, 540f, 620f, 800f, 960f, 1240f, 1920f })
	{
		SkinBrowserLayoutResult page = SkinBrowserLayout.Calculate(width, 720);
		SkinBrowserRowLayoutResult row = SkinBrowserLayout.Row(page.ListWidth, 5, radio: false);
		if (row.ActionSize < 32 || row.ActionsX + 5 * row.ActionSize + 4 * row.ActionGap > page.ListWidth + 0.001f)
			throw new InvalidOperationException("A supported browser viewport hides or shrinks one of the five project actions.");
	}
}

void TestEditorWorkspaceLayout()
{
	foreach (float width in new[] { 0f, 1f, 80f, 200f, 299f, 300f, 420f, 640f, 960f, 1280f, 1920f, 3440f })
		foreach ((float color, float frame) in new[] { (220f, 252f), (140f, 180f), (2000f, 2000f), (800f, 10f) })
		{
			SkinEditorWorkspaceLayoutResult layout = SkinEditorWorkspaceLayout.Calculate(width, color, frame);
			float[] values = { layout.RailWidth, layout.ColorX, layout.ColorWidth, layout.CanvasX, layout.CanvasWidth,
				layout.FrameX, layout.FrameWidth, layout.LeftSplitterX, layout.RightSplitterX, layout.Gap };
			if (values.Any(value => !float.IsFinite(value) || value < -0.001f || value > width + 0.001f) ||
				layout.RailWidth > layout.ColorX + 0.001f || layout.ColorX + layout.ColorWidth > layout.LeftSplitterX + 0.001f ||
				layout.LeftSplitterX + layout.Gap > layout.CanvasX + 0.001f || layout.CanvasX + layout.CanvasWidth > layout.RightSplitterX + 0.001f ||
				layout.RightSplitterX + layout.Gap > layout.FrameX + 0.001f || layout.FrameX + layout.FrameWidth > width + 0.001f ||
				layout.CanvasWidth + 0.001f < Math.Min(180, width * 0.3f))
				throw new InvalidOperationException($"Workspace layout overlaps or escapes its {width}px available width.");
		}
	var broad = SkinEditorWorkspaceLayout.Calculate(1280, 220, 252);
	if (broad.RailWidth != 60 || broad.Gap != 8 || broad.ColorWidth != 220 || broad.FrameWidth != 252 || broad.CanvasWidth < 700)
		throw new InvalidOperationException("Normal-size workspace failed to preserve requested panels and broad canvas.");
	var compact = SkinEditorWorkspaceLayout.Calculate(1280, 220, 180);
	var previous = SkinEditorWorkspaceLayout.Calculate(1280, 220, 200);
	if (compact.FrameWidth != 180 || compact.ColorWidth != 220 ||
		compact.CanvasWidth != previous.CanvasWidth + 20 || compact.CanvasWidth != broad.CanvasWidth + 72 ||
		compact.CanvasX + compact.CanvasWidth > compact.FrameX || compact.FrameX + compact.FrameWidth > 1280)
		throw new InvalidOperationException("Compact frame panel failed to return its saved width to a non-overlapping canvas.");
	var narrow = SkinEditorWorkspaceLayout.Calculate(420, 220, 252);
	if (narrow.ColorWidth >= 140 || narrow.FrameWidth >= 180 || Math.Abs(narrow.ColorWidth / narrow.FrameWidth - 140f / 180f) > 0.0001f)
		throw new InvalidOperationException("Narrow workspace did not proportionally shrink both sidebar allocations.");
}

void TestEditorWorkspaceInvalidSizing()
{
	var expected = SkinEditorWorkspaceLayout.Calculate(1280, 220, 180);
	foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
	{
		if (SkinEditorWorkspaceLayout.Calculate(1280, invalid, invalid) != expected)
			throw new InvalidOperationException("Invalid saved panel sizes did not use finite defaults.");
		var invalidWindow = SkinEditorWorkspaceLayout.Calculate(invalid, 220, 252);
		if (invalidWindow != default)
			throw new InvalidOperationException("Invalid window width did not produce an empty bounded layout.");
	}
	if (SkinEditorWorkspaceLayout.Calculate(-50, -10, -20) != default)
		throw new InvalidOperationException("Negative workspace dimensions produced out-of-bounds panels.");
}

void TestEditorLegacyNumericSettings()
{
	JsonSerializerOptions options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
	(int Number, SkinEditorTool Tool)[] tools =
	{
		(0, SkinEditorTool.Pencil), (1, SkinEditorTool.Eraser), (2, SkinEditorTool.Eyedropper),
		(3, SkinEditorTool.RectangleMove), (4, SkinEditorTool.RectangleCopy)
	};
	(int Number, SkinEditorPart Part)[] parts =
	{
		(0, SkinEditorPart.Head), (1, SkinEditorPart.Torso), (2, SkinEditorPart.FrontShoulder),
		(3, SkinEditorPart.FrontArm), (4, SkinEditorPart.BackShoulder), (5, SkinEditorPart.BackArm),
		(6, SkinEditorPart.Legs)
	};
	foreach (var tool in tools)
		foreach (var part in parts)
		{
			string oldJson = $"{{\"tool\":{tool.Number},\"part\":{part.Number}}}";
			SkinEditorSettings settings = JsonSerializer.Deserialize<SkinEditorSettings>(oldJson, options)
				?? throw new InvalidOperationException("Legacy numeric editor settings could not be loaded.");
			settings.UpgradeLayout();
			if (settings.Tool != tool.Tool || settings.Part != part.Part)
				throw new InvalidOperationException($"Legacy tool {tool.Number} or part {part.Number} changed meaning after load or migration.");
			using JsonDocument saved = JsonDocument.Parse(JsonSerializer.Serialize(settings, options));
			if (saved.RootElement.GetProperty("tool").GetInt32() != tool.Number ||
				saved.RootElement.GetProperty("part").GetInt32() != part.Number)
				throw new InvalidOperationException("Saving legacy editor settings changed their numeric tool or part contract.");
		}
}

void TestEditorLegacyLayoutMigration()
{
	JsonSerializerOptions options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
	SkinEditorSettings legacy = JsonSerializer.Deserialize<SkinEditorSettings>("""
		{
			"framePanelWidth": 367,
			"previewX": 0.17, "previewY": 0.33,
			"previewWidth": 613, "previewHeight": 517,
			"previewScale": 5, "previewMinimized": true,
			"partWindowX": 0.81, "partWindowY": 0.92,
			"partWindowWidth": 731, "partWindowHeight": 625,
			"partWindowMinimized": true
		}
		""", options) ?? throw new InvalidOperationException("Legacy editor settings could not be deserialized.");
	if (legacy.LayoutRevision != 0)
		throw new InvalidOperationException("Missing layout revision must identify legacy JSON instead of skipping its migration.");
	legacy.UpgradeLayout();
	SkinEditorSettings fresh = SkinEditorSettings.CreateDefault();
	foreach (SkinEditorSettings settings in new[] { legacy, fresh })
		if (settings.LayoutRevision != SkinEditorSettings.CurrentLayoutRevision || settings.FramePanelWidth != 180 ||
			settings.PreviewX != 1 || settings.PreviewY != 1 || settings.PreviewWidth != 140 || settings.PreviewHeight != 144 ||
			settings.PreviewScale != 2 || settings.PreviewMinimized || settings.PartWindowX != 0 || settings.PartWindowY != 0 ||
			settings.PartWindowWidth != 168 || settings.PartWindowHeight != 222 || settings.PartWindowMinimized)
			throw new InvalidOperationException("Legacy custom or fresh layout failed to use compact default dimensions and opposite corners.");
}

void TestEditorCurrentLayoutPersistence()
{
	SkinEditorSettings customized = SkinEditorSettings.CreateDefault();
	if (customized.LayoutRevision != SkinEditorSettings.CurrentLayoutRevision)
		throw new InvalidOperationException("Fresh settings must be stamped before their first saved user customization.");
	customized.FramePanelWidth = 341;
	customized.PreviewX = 0.23f; customized.PreviewY = 0.67f;
	customized.PreviewWidth = 301; customized.PreviewHeight = 269;
	customized.PreviewScale = 3.5f; customized.PreviewMinimized = true;
	customized.PartWindowX = 0.49f; customized.PartWindowY = 0.72f;
	customized.PartWindowWidth = 287; customized.PartWindowHeight = 383; customized.PartWindowMinimized = true;
	JsonSerializerOptions options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
	string saved = JsonSerializer.Serialize(customized, options);
	SkinEditorSettings loaded = JsonSerializer.Deserialize<SkinEditorSettings>(saved, options)
		?? throw new InvalidOperationException("Current editor settings could not be deserialized.");
	loaded.UpgradeLayout();
	loaded.UpgradeLayout();
	if (JsonSerializer.Serialize(loaded, options) != saved)
		throw new InvalidOperationException("Current saved layout customization was reset by an already-applied migration.");
}

void TestEditorPreviewZoomRange()
{
	SkinEditorSettings settings = SkinEditorSettings.CreateDefault();
	settings.PreviewScale = 6;
	settings.AdjustPreviewScale(120);
	if (settings.PreviewScale != 6.5f)
		throw new InvalidOperationException("Action preview zoom cannot exceed its former 6x cap.");
	for (int index = 0; index < 200; index++) settings.AdjustPreviewScale(1);
	if (settings.PreviewScale != 32)
		throw new InvalidOperationException("Action preview zoom did not stop at the new 32x cap.");
	settings.AdjustPreviewScale(0);
	if (settings.PreviewScale != 32)
		throw new InvalidOperationException("No wheel movement changed preview zoom.");
	for (int index = 0; index < 200; index++) settings.AdjustPreviewScale(-120);
	if (settings.PreviewScale != 1)
		throw new InvalidOperationException("Action preview lost its existing 1x minimum.");
	foreach (float value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
		if (SkinEditorSettings.ClampPreviewScale(value) != 2)
			throw new InvalidOperationException("Invalid action preview zoom did not use the default.");
	if (SkinEditorSettings.ClampPreviewScale(-10) != 1 || SkinEditorSettings.ClampPreviewScale(200) != 32)
		throw new InvalidOperationException("Saved action preview zoom is not bounded to the supported range.");
	JsonSerializerOptions options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
	foreach (float scale in new[] { 6.5f, 16f, 32f })
	{
		settings.PreviewScale = scale;
		SkinEditorSettings loaded = JsonSerializer.Deserialize<SkinEditorSettings>(JsonSerializer.Serialize(settings, options), options)!;
		loaded.UpgradeLayout();
		loaded.PreviewScale = SkinEditorSettings.ClampPreviewScale(loaded.PreviewScale);
		if (loaded.PreviewScale != scale)
			throw new InvalidOperationException("Extended preview zoom was reset when reopening a saved project.");
	}
}

void TestEditorLayoutMigrationPreservesPreferences()
{
	SkinEditorSettings legacy = new()
	{
		PoseIndex = 8, Part = SkinEditorPart.BackArm, Gender = SkinEditorGender.Female, Tool = SkinEditorTool.RectangleCopy,
		Zoom = 17, CanvasPanX = -128.5f, CanvasPanY = 249.5f, ShapeFilled = true, ColorPanelWidth = 290,
		ShowGrid = false, ShowBackground = false, MirrorPreview = true, OnlySelectedPart = false, HighlightSelectedPart = false,
		Color = new SkinEditorColor(9, 23, 170, 83), ReferenceExpanded = true, ReferenceVisible = false, ReferenceOpacity = 73
	};
	SkinReferenceFrameSettings reference = new() { OffsetX = -13, OffsetY = 21, Mirror = true, Visible = false };
	legacy.ReferenceFrames.Add(reference);
	legacy.UpgradeLayout();
	if (legacy.PoseIndex != 8 || legacy.Part != SkinEditorPart.BackArm || legacy.Gender != SkinEditorGender.Female ||
		legacy.Tool != SkinEditorTool.RectangleCopy || legacy.Zoom != 17 || legacy.CanvasPanX != -128.5f || legacy.CanvasPanY != 249.5f ||
		!legacy.ShapeFilled || legacy.ColorPanelWidth != 290 || legacy.ShowGrid || legacy.ShowBackground || !legacy.MirrorPreview ||
		legacy.OnlySelectedPart || legacy.HighlightSelectedPart || legacy.Color != new SkinEditorColor(9, 23, 170, 83) ||
		!legacy.ReferenceExpanded || legacy.ReferenceVisible || legacy.ReferenceOpacity != 73 || legacy.ReferenceFrames.Count != 1 ||
		!ReferenceEquals(legacy.ReferenceFrames[0], reference) || reference.OffsetX != -13 || reference.OffsetY != 21 || !reference.Mirror || reference.Visible)
		throw new InvalidOperationException("Layout migration modified non-layout authoring preferences or reference-image placement.");
}

void TestEditorPartLayout()
{
	SkinEditorPart[] parts = Enum.GetValues<SkinEditorPart>();
	if (parts.Length != 7)
		throw new InvalidOperationException("The anatomical selector contract expects seven editor parts.");
	foreach (bool mirrored in new[] { false, true })
	{
		IReadOnlyList<SkinEditorPartCell> cells = SkinEditorPartLayout.GetCells(mirrored);
		if (cells.Count != 7 || parts.Any(part => cells.Count(cell => cell.Part == part) != 1) ||
			cells.Select(cell => (cell.Column, cell.Row)).Distinct().Count() != cells.Count)
			throw new InvalidOperationException("Part selector omitted or duplicated a part, or assigned conflicting cells.");
		SkinEditorPartCell[] bottom = cells.Where(cell => cell.Row == cells.Max(entry => entry.Row)).ToArray();
		if (bottom.Length != 1 || bottom[0] != new SkinEditorPartCell(SkinEditorPart.Legs, 1, 3, "legs", "腿部"))
			throw new InvalidOperationException("Part selector must have exactly one centered bottom shoe for the legs slot.");
	}
	var expected = new Dictionary<SkinEditorPart, (int Column, int Row)>
	{
		[SkinEditorPart.Head] = (1, 0),
		[SkinEditorPart.BackShoulder] = (0, 1),
		[SkinEditorPart.Torso] = (1, 1),
		[SkinEditorPart.FrontShoulder] = (2, 1),
		[SkinEditorPart.BackArm] = (0, 2),
		[SkinEditorPart.FrontArm] = (2, 2),
		[SkinEditorPart.Legs] = (1, 3)
	};
	if (SkinEditorPartLayout.GetCells(false).Any(cell => expected[cell.Part] != (cell.Column, cell.Row)))
		throw new InvalidOperationException("Default part selector does not match the facing-right anatomical map.");
}

void TestEditorPartLayoutMirror()
{
	IReadOnlyList<SkinEditorPartCell> facingRight = SkinEditorPartLayout.GetCells(false);
	IReadOnlyList<SkinEditorPartCell> facingLeft = SkinEditorPartLayout.GetCells(true);
	foreach (SkinEditorPartCell original in facingRight)
	{
		SkinEditorPartCell mirrored = facingLeft.Single(cell => cell.Part == original.Part);
		bool sidePart = original.Part is SkinEditorPart.FrontShoulder or SkinEditorPart.BackShoulder or
			SkinEditorPart.FrontArm or SkinEditorPart.BackArm;
		if (mirrored.Column != (sidePart ? 2 - original.Column : original.Column) || mirrored.Row != original.Row)
			throw new InvalidOperationException("Mirroring must swap front/back shoulder and arm columns without moving center parts.");
	}
}

void TestEditorPartLayoutPresentation()
{
	var expected = new Dictionary<(int Column, int Row), (string Icon, string Label)>
	{
		[(1, 0)] = ("head", "头部"),
		[(0, 1)] = ("shoulder-front", "左肩"),
		[(1, 1)] = ("torso", "身体"),
		[(2, 1)] = ("shoulder-back", "右肩"),
		[(0, 2)] = ("arm-front", "左手"),
		[(2, 2)] = ("arm-back", "右手"),
		[(1, 3)] = ("legs", "腿部")
	};
	foreach (bool mirrored in new[] { false, true })
	{
		IReadOnlyList<SkinEditorPartCell> cells = SkinEditorPartLayout.GetCells(mirrored);
		if (!ReferenceEquals(cells, SkinEditorPartLayout.GetCells(mirrored)))
			throw new InvalidOperationException("Part selector layout should reuse its cached cell collection.");
		if (cells.Any(cell => !expected.TryGetValue((cell.Column, cell.Row), out var presentation) ||
			presentation != (cell.Icon, cell.Label)))
			throw new InvalidOperationException("Part selector icons and left/right labels must stay anchored to their screen positions.");
	}
}

SkinEditorDocument CreateEmptyEditor()
	=> new(new byte[SkinEditorDocument.HeadWidth * SkinEditorDocument.HeadHeight * 4],
		new byte[SkinEditorDocument.BodyWidth * SkinEditorDocument.BodyHeight * 4],
		new byte[SkinEditorDocument.LegsWidth * SkinEditorDocument.LegsHeight * 4]);

void WriteReferencePixel(byte[] rgba, int width, int x, int y, SkinEditorColor color)
{
	int offset = (y * width + x) * 4;
	rgba[offset] = color.R;
	rgba[offset + 1] = color.G;
	rgba[offset + 2] = color.B;
	rgba[offset + 3] = color.A;
}

SkinEditorColor ReadEditorPixel(byte[] rgba, int x, int y)
{
	int offset = (y * SkinEditorDocument.CellWidth + x) * 4;
	return new SkinEditorColor(rgba[offset], rgba[offset + 1], rgba[offset + 2], rgba[offset + 3]);
}

byte[] DecodeEditorPngPayload(byte[] png, int width, int height)
{
	using MemoryStream compressed = new();
	int offset = 8;
	while (offset < png.Length)
	{
		int length = checked((int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset, 4)));
		string type = Encoding.ASCII.GetString(png, offset + 4, 4);
		if (type == "IDAT") compressed.Write(png, offset + 8, length);
		offset += length + 12;
		if (type == "IEND") break;
	}
	compressed.Position = 0;
	using ZLibStream zlib = new(compressed, CompressionMode.Decompress);
	using MemoryStream scanlines = new();
	zlib.CopyTo(scanlines);
	byte[] filtered = scanlines.ToArray();
	int stride = width * 4;
	if (filtered.Length != (stride + 1) * height)
		throw new InvalidOperationException("Editor PNG scanline length was invalid.");
	byte[] rgba = new byte[stride * height];
	for (int y = 0; y < height; y++)
	{
		if (filtered[y * (stride + 1)] != 0)
			throw new InvalidOperationException("Editor PNG used an unexpected scanline filter.");
		Buffer.BlockCopy(filtered, y * (stride + 1) + 1, rgba, y * stride, stride);
	}
	return rgba;
}

byte[] WithIndexedColorType(byte[] rgbaPng)
{
	byte[] indexed = (byte[])rgbaPng.Clone();
	// PNG signature (8), IHDR length/type (8), then bit depth and color type at data offsets 8/9.
	indexed[25] = 3;
	uint crc = Crc32.Compute(indexed.AsSpan(12, 4), indexed.AsSpan(16, 13));
	BinaryPrimitives.WriteUInt32BigEndian(indexed.AsSpan(29, 4), crc);
	return indexed;
}

string CreateCreatorProject(string name)
{
	string project = Path.Combine(tempRoot, name);
	Directory.CreateDirectory(Path.Combine(project, "textures"));
	File.WriteAllText(Path.Combine(project, "manifest.json"), ValidManifest(), new UTF8Encoding(false));
	File.Copy(Path.Combine(root, "Assets", "TestSkin", "Stage1ExampleIcon.png"), Path.Combine(project, "icon.png"));
	File.Copy(Path.Combine(root, "Assets", "TestSkin", "Stage0TestSkin_Head.png"), Path.Combine(project, "textures", "head.png"));
	File.Copy(Path.Combine(root, "Assets", "TestSkin", "Stage0TestSkin_Body.png"), Path.Combine(project, "textures", "body.png"));
	File.Copy(Path.Combine(root, "Assets", "TestSkin", "Stage0TestSkin_Legs.png"), Path.Combine(project, "textures", "legs.png"));
	return project;
}

void TestHashStable(byte[] manifestBytes, byte[] iconBytes, byte[] headBytes, byte[] bodyBytes, byte[] legsBytes)
{
	string first = SkinContentHasher.ComputeHash(manifestBytes, iconBytes, headBytes, bodyBytes, legsBytes, null);
	string second = SkinContentHasher.ComputeHash((byte[])manifestBytes.Clone(), (byte[])iconBytes.Clone(), (byte[])headBytes.Clone(), (byte[])bodyBytes.Clone(), (byte[])legsBytes.Clone(), null);
	if (first != second || first.Length != 64)
		throw new InvalidOperationException("Equivalent normalized content did not produce a stable SHA-256 hash.");
}

void TestHashMutation(byte[] manifestBytes, byte[] iconBytes, byte[] headBytes, byte[] bodyBytes, byte[] legsBytes)
{
	byte[] changedHead = (byte[])headBytes.Clone();
	changedHead[^1] ^= 1;
	string first = SkinContentHasher.ComputeHash(manifestBytes, iconBytes, headBytes, bodyBytes, legsBytes, null);
	string second = SkinContentHasher.ComputeHash(manifestBytes, iconBytes, changedHead, bodyBytes, legsBytes, null);
	if (first == second)
		throw new InvalidOperationException("A pixel mutation did not change the normalized content hash.");
}

string CreatePackage(string name, IEnumerable<(string Name, byte[] Data)> entries, string? symlinkEntry = null)
{
	string path = Path.Combine(tempRoot, name);
	using FileStream file = new(path, FileMode.Create, FileAccess.Write, FileShare.None);
	using ZipArchive archive = new(file, ZipArchiveMode.Create);
	foreach ((string entryName, byte[] data) in entries)
	{
		ZipArchiveEntry entry = archive.CreateEntry(entryName, CompressionLevel.SmallestSize);
		if (entryName == symlinkEntry)
			entry.ExternalAttributes = 0xa000 << 16;
		using Stream output = entry.Open();
		output.Write(data);
	}
	return path;
}

string WriteBytes(string name, byte[] data)
{
	string path = Path.Combine(tempRoot, name);
	File.WriteAllBytes(path, data);
	return path;
}

static byte[] RandomBytes(int length)
{
	byte[] data = new byte[length];
	new Random(12345).NextBytes(data);
	return data;
}

static IEnumerable<(string Name, byte[] Data)> StandardEntries(byte[] manifest, byte[] icon, byte[] head, byte[] body, byte[] legs)
{
	yield return ("manifest.json", manifest);
	yield return ("icon.png", icon);
	yield return ("textures/head.png", head);
	yield return ("textures/body.png", body);
	yield return ("textures/legs.png", legs);
}

static byte[] CorruptIdat(byte[] png)
{
	byte[] result = (byte[])png.Clone();
	int offset = 8;
	while (offset < result.Length)
	{
		int length = BinaryPrimitives.ReadInt32BigEndian(result.AsSpan(offset, 4));
		string type = Encoding.ASCII.GetString(result, offset + 4, 4);
		if (type == "IDAT" && length > 0)
		{
			result[offset + 8] ^= 1;
			return result;
		}
		offset += 12 + length;
	}
	throw new InvalidOperationException("IDAT not found.");
}

static byte[] AddActl(byte[] png)
{
	int insertAt = 8 + 12 + 13;
	byte[] data = new byte[8];
	BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(0, 4), 1);
	BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(4, 4), 0);
	byte[] type = Encoding.ASCII.GetBytes("acTL");
	byte[] chunk = new byte[20];
	BinaryPrimitives.WriteInt32BigEndian(chunk.AsSpan(0, 4), data.Length);
	type.CopyTo(chunk, 4);
	data.CopyTo(chunk, 8);
	BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(16, 4), Crc32.Compute(type, data));
	byte[] result = new byte[png.Length + chunk.Length];
	png.AsSpan(0, insertAt).CopyTo(result);
	chunk.CopyTo(result, insertAt);
	png.AsSpan(insertAt).CopyTo(result.AsSpan(insertAt + chunk.Length));
	return result;
}

static string ValidManifest() => """
{"schemaVersion":1,"profile":"terraria-humanoid-v1","id":"author.test_skin","name":"Test Skin","author":"Author","version":"1.0.0","description":"Validation test","license":"CC0-1.0","hide":{"hair":true,"headArmor":true,"bodyArmor":true,"legArmor":true,"faceAccessories":false,"bodyAccessories":false,"legAccessories":false,"wings":false}}
""";
