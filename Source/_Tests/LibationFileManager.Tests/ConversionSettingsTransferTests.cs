using AAXClean;
using AaxDecrypter;
using AssertionHelper;
using FileManager;
using LibationFileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ConversionSettingsTransferTests;

[TestClass]
[DoNotParallelize]
public class ConversionSettingsTransferTests
{
	[TestCleanup]
	public void Cleanup() => Configuration.RestoreSingletonInstance();

	private static ReplacementCharacters CreateReplacements()
	{
		var entries = ReplacementCharacters.Default(ntfs: false).Replacements
			.Select(r => new Replacement(r.CharacterToReplace, r.ReplacementString, r.Description) { Mandatory = r.Mandatory })
			.ToList();
		entries.Add(new Replacement('%', "pct", "Percent"));
		return new ReplacementCharacters { Replacements = entries };
	}

	private static void SetDistinctValues(Configuration config)
	{
		config.FolderTemplate = "<author>/<title> [<id>]";
		config.FileTemplate = "<title> - <author> [<id>]";
		config.ChapterFileTemplate = "<title> [<id>] - <ch# 0> - <ch title>";
		config.ChapterTitleTemplate = "<ch#>: <ch title>";
		config.ReplacementCharacters = CreateReplacements();
		config.FileDownloadQuality = Configuration.DownloadQuality.Normal;
		config.AllowLibationFixup = true;
		config.CreateCueSheet = true;
		config.RetainAaxFile = true;
		config.SplitFilesByChapter = true;
		config.MinimumFileDuration = 17;
		config.MergeOpeningAndEndCredits = true;
		config.StripUnabridged = true;
		config.UseBookDescriptionAsComment = true;
		config.StripAudibleBrandAudio = true;
		config.DecryptToLossy = true;
		config.MoveMoovToBeginning = true;
		config.MaxSampleRate = SampleRate.Hz_22050;
		config.LameTargetBitrate = true;
		config.LameEncoderQuality = NAudio.Lame.EncoderQuality.Fast;
		config.LameDownsampleMono = false;
		config.LameBitrate = 128;
		config.LameConstantBitrate = true;
		config.LameMatchSourceBR = false;
		config.LameVBRQuality = 7;
		config.DownloadCoverArt = true;
		config.CombineNestedChapterTitles = true;
		config.DownloadClipsBookmarks = true;
		config.ClipsBookmarksFileFormat = Configuration.ClipBookmarkFormat.Json;
		config.CreationTime = Configuration.DateTimeSource.Published;
		config.LastWriteTime = Configuration.DateTimeSource.Added;
		config.SaveMetadataToFile = true;
		config.UseCoverAsFolderIcon = true;
	}

	private static Configuration CreateConfigWithSettings()
	{
		var config = Configuration.CreateMockInstance();
		SetDistinctValues(config);
		return config;
	}

	private static JObject ExportJObject(Configuration config)
		=> JObject.Parse(ConversionSettingsTransfer.ExportToJson(config));

	private static void AssertAllValues(Configuration expected, Configuration actual)
	{
		Assert.AreEqual(expected.FolderTemplate, actual.FolderTemplate);
		Assert.AreEqual(expected.FileTemplate, actual.FileTemplate);
		Assert.AreEqual(expected.ChapterFileTemplate, actual.ChapterFileTemplate);
		Assert.AreEqual(expected.ChapterTitleTemplate, actual.ChapterTitleTemplate);
		Assert.AreEqual(expected.ReplacementCharacters, actual.ReplacementCharacters);
		Assert.AreEqual(expected.FileDownloadQuality, actual.FileDownloadQuality);
		Assert.AreEqual(expected.AllowLibationFixup, actual.AllowLibationFixup);
		Assert.AreEqual(expected.CreateCueSheet, actual.CreateCueSheet);
		Assert.AreEqual(expected.RetainAaxFile, actual.RetainAaxFile);
		Assert.AreEqual(expected.SplitFilesByChapter, actual.SplitFilesByChapter);
		Assert.AreEqual(expected.MinimumFileDuration, actual.MinimumFileDuration);
		Assert.AreEqual(expected.MergeOpeningAndEndCredits, actual.MergeOpeningAndEndCredits);
		Assert.AreEqual(expected.StripUnabridged, actual.StripUnabridged);
		Assert.AreEqual(expected.UseBookDescriptionAsComment, actual.UseBookDescriptionAsComment);
		Assert.AreEqual(expected.StripAudibleBrandAudio, actual.StripAudibleBrandAudio);
		Assert.AreEqual(expected.DecryptToLossy, actual.DecryptToLossy);
		Assert.AreEqual(expected.MoveMoovToBeginning, actual.MoveMoovToBeginning);
		Assert.AreEqual(expected.MaxSampleRate, actual.MaxSampleRate);
		Assert.AreEqual(expected.LameTargetBitrate, actual.LameTargetBitrate);
		Assert.AreEqual(expected.LameEncoderQuality, actual.LameEncoderQuality);
		Assert.AreEqual(expected.LameDownsampleMono, actual.LameDownsampleMono);
		Assert.AreEqual(expected.LameBitrate, actual.LameBitrate);
		Assert.AreEqual(expected.LameConstantBitrate, actual.LameConstantBitrate);
		Assert.AreEqual(expected.LameMatchSourceBR, actual.LameMatchSourceBR);
		Assert.AreEqual(expected.LameVBRQuality, actual.LameVBRQuality);
		Assert.AreEqual(expected.DownloadCoverArt, actual.DownloadCoverArt);
		Assert.AreEqual(expected.CombineNestedChapterTitles, actual.CombineNestedChapterTitles);
		Assert.AreEqual(expected.DownloadClipsBookmarks, actual.DownloadClipsBookmarks);
		Assert.AreEqual(expected.ClipsBookmarksFileFormat, actual.ClipsBookmarksFileFormat);
		Assert.AreEqual(expected.CreationTime, actual.CreationTime);
		Assert.AreEqual(expected.LastWriteTime, actual.LastWriteTime);
		Assert.AreEqual(expected.SaveMetadataToFile, actual.SaveMetadataToFile);
		Assert.AreEqual(expected.UseCoverAsFolderIcon, actual.UseCoverAsFolderIcon);
	}

	private static void AssertImportRejected(string expectedMessagePart, Action<JObject> tamper)
	{
		var source = CreateConfigWithSettings();
		var root = ExportJObject(source);
		tamper(root);

		var target = CreateConfigWithSettings();
		var before = ConversionSettingsTransfer.ExportToJson(target);

		var ex = Assert.ThrowsExactly<InvalidConversionSettingsException>(
			() => ConversionSettingsTransfer.ImportFromJson(target, root.ToString()));

		StringAssert.Contains(ex.Message, expectedMessagePart);
		Assert.AreEqual(before, ConversionSettingsTransfer.ExportToJson(target), "Invalid import must not modify any setting.");
	}

	[TestMethod]
	public void Export_WritesVersionedFormat()
	{
		var root = ExportJObject(CreateConfigWithSettings());

		Assert.AreEqual(ConversionSettingsTransfer.FormatName, (string?)root["format"]);
		Assert.AreEqual(ConversionSettingsTransfer.FormatVersion, (int?)root["version"]);
		Assert.IsNotNull(root["settings"] as JObject);
	}

	[TestMethod]
	public void RoundTrip_AllSettings()
	{
		var source = CreateConfigWithSettings();
		var json = ConversionSettingsTransfer.ExportToJson(source);

		var target = Configuration.CreateMockInstance();
		ConversionSettingsTransfer.ImportFromJson(target, json);

		AssertAllValues(source, target);
	}

	[TestMethod]
	public void RoundTrip_Defaults()
	{
		var source = Configuration.CreateMockInstance();
		var json = ConversionSettingsTransfer.ExportToJson(source);

		var target = Configuration.CreateMockInstance();
		ConversionSettingsTransfer.ImportFromJson(target, json);

		AssertAllValues(source, target);
	}

	[TestMethod]
	public void Export_DoesNotContainMachineOrPrivateSettings()
	{
		var config = CreateConfigWithSettings();
		config.Books = "C:\\SecretBooksPath";
		config.InProgress = "C:\\SecretTempPath";
		config.AudiobookshelfEnabled = true;
		config.AudiobookshelfServerUrl = "https://secret-abs.invalid";
		config.AudiobookshelfApiToken = "secret-abs-token";
		config.AudiobookshelfLibraryId = "secret-library-id";
		config.AudiobookshelfFolderId = "secret-folder-id";
		config.ThemeVariant = Configuration.Theme.Dark;
		config.GridScaleFactor = 1.5f;
		config.GridFontScaleFactor = 1.25f;
		config.LogLevel = Serilog.Events.LogEventLevel.Verbose;
		config.OverwriteExisting = true;
		config.MaxConcurrentDownloads = 7;
		config.DownloadSpeedLimit = 12345;

		var json = ConversionSettingsTransfer.ExportToJson(config);
		var settings = (JObject)JObject.Parse(json)["settings"]!;

		foreach (var privateValue in new[]
		{
			"SecretBooksPath", "SecretTempPath", "secret-abs.invalid", "secret-abs-token",
			"secret-library-id", "secret-folder-id", "Audiobookshelf", "ThemeVariant", "GridScaleFactor",
			"GridFontScaleFactor", "LogLevel", "OverwriteExisting", "MaxConcurrentDownloads", "DownloadSpeedLimit",
			"Books", "InProgress", "Account", "Token"
		})
		{
			Assert.IsFalse(json.Contains(privateValue, StringComparison.Ordinal), $"'{privateValue}' must not be present in exported JSON.");
		}

		foreach (var settingName in new[]
		{
			"Books", "InProgress", "OverwriteExisting", "ThemeVariant", "GridScaleFactor", "GridFontScaleFactor",
			"LogLevel", "AudiobookshelfEnabled", "AudiobookshelfServerUrl", "AudiobookshelfApiToken",
			"AudiobookshelfLibraryId", "AudiobookshelfFolderId", "MaxConcurrentDownloads", "DownloadSpeedLimit"
		})
		{
			Assert.IsNull(settings[settingName], $"'{settingName}' must not be exported.");
		}
	}

	[TestMethod]
	public void Import_IgnoresMachineSettingsInTargetConfig()
	{
		var source = CreateConfigWithSettings();
		var json = ConversionSettingsTransfer.ExportToJson(source);

		var target = Configuration.CreateMockInstance();
		target.Books = "C:\\TargetBooks";
		target.InProgress = "C:\\TargetTemp";
		target.AudiobookshelfApiToken = "target-token";
		target.ThemeVariant = Configuration.Theme.Dark;
		target.OverwriteExisting = true;
		target.DownloadSpeedLimit = 131072;

		ConversionSettingsTransfer.ImportFromJson(target, json);

		AssertAllValues(source, target);
		Assert.AreEqual("C:\\TargetBooks", target.Books?.PathWithoutPrefix);
		Assert.AreEqual("C:\\TargetTemp", target.InProgress);
		Assert.AreEqual("target-token", target.AudiobookshelfApiToken);
		Assert.AreEqual(Configuration.Theme.Dark, target.ThemeVariant);
		Assert.IsTrue(target.OverwriteExisting);
		Assert.AreEqual(131072L, target.DownloadSpeedLimit);
	}

	[TestMethod]
	[DataRow("Settings.json", "not valid JSON")]
	[DataRow("", "empty")]
	[DataRow("[]", "not a Libation conversion settings file")]
	public void Import_RejectsMalformedJson(string json, string expectedMessagePart)
	{
		var config = CreateConfigWithSettings();
		var before = ConversionSettingsTransfer.ExportToJson(config);

		var ex = Assert.ThrowsExactly<InvalidConversionSettingsException>(
			() => ConversionSettingsTransfer.ImportFromJson(config, json));

		StringAssert.Contains(ex.Message, expectedMessagePart);
		Assert.AreEqual(before, ConversionSettingsTransfer.ExportToJson(config));
	}

	[TestMethod]
	public void Import_RejectsWrongFormatName()
		=> AssertImportRejected("not a Libation conversion settings file", root => root["format"] = "SomethingElse");

	[TestMethod]
	public void Import_RejectsUnknownTopLevelProperty()
		=> AssertImportRejected("Unknown top-level property 'Books'", root => root["Books"] = "C:\\Secret");

	[TestMethod]
	public void Import_RejectsNewerFormatVersion()
		=> AssertImportRejected("newer version of Libation", root => root["version"] = ConversionSettingsTransfer.FormatVersion + 1);

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	public void Import_RejectsUnsupportedFormatVersion(int version)
		=> AssertImportRejected("Unsupported settings format version", root => root["version"] = version);

	[TestMethod]
	public void Import_RejectsNonIntegerVersion()
		=> AssertImportRejected("missing a valid", root => root["version"] = "1");

	[TestMethod]
	public void Import_RejectsUnknownSetting()
		=> AssertImportRejected("Unknown setting 'Books'", root => ((JObject)root["settings"]!)["Books"] = "C:\\Secret");

	[TestMethod]
	public void Import_RejectsMissingSetting()
		=> AssertImportRejected("Missing setting(s): LameBitrate", root => ((JObject)root["settings"]!).Remove("LameBitrate"));

	[TestMethod]
	[DataRow("CreateCueSheet", "true")]
	[DataRow("CreateCueSheet", 1)]
	[DataRow("LameBitrate", "128")]
	[DataRow("LameBitrate", 128.5)]
	[DataRow("FileDownloadQuality", 0)]
	[DataRow("FileDownloadQuality", "Ultra")]
	[DataRow("FileDownloadQuality", "0")]
	[DataRow("CreationTime", "None")]
	[DataRow("ClipsBookmarksFileFormat", "Xml")]
	[DataRow("LameEncoderQuality", "Medium")]
	[DataRow("MaxSampleRate", "Hz_96000")]
	[DataRow("MaxSampleRate", "Hz_7350")]
	[DataRow("MaxSampleRate", 44100)]
	[DataRow("FolderTemplate", 42)]
	public void Import_RejectsWrongTypesAndUnsupportedEnumValues(string settingName, object value)
		=> AssertImportRejected(settingName, root => ((JObject)root["settings"]!)[settingName] = JToken.FromObject(value));

	[TestMethod]
	[DataRow("LameBitrate", 15)]
	[DataRow("LameBitrate", 321)]
	[DataRow("LameVBRQuality", -1)]
	[DataRow("LameVBRQuality", 10)]
	[DataRow("MinimumFileDuration", -1)]
	[DataRow("MinimumFileDuration", 121)]
	public void Import_RejectsOutOfRangeNumbers(string settingName, int value)
		=> AssertImportRejected($"Setting '{settingName}' must be between", root => ((JObject)root["settings"]!)[settingName] = value);

	[TestMethod]
	public void Import_RejectsFolderTemplateWithFullPath()
		=> AssertImportRejected("Setting 'FolderTemplate' is not a valid template",
			root => ((JObject)root["settings"]!)["FolderTemplate"] = Path.Combine(Path.GetTempPath(), "<author>", "<title>"));

	[TestMethod]
	public void Import_RejectsReplacementCharactersWithTooFewEntries()
		=> AssertImportRejected("between 6 and 100",
			root => ((JObject)root["settings"]!)["ReplacementCharacters"] = JObject.Parse("""{"Replacement":[]}"""));

	[TestMethod]
	public void Import_RejectsReplacementCharactersWithTooManyEntries()
	{
		var replacements = new JArray();
		var fixedChars = ReplacementCharacters.Default(ntfs: false).Replacements;
		foreach (var r in fixedChars)
			replacements.Add(new JObject { ["CharacterToReplace"] = r.CharacterToReplace.ToString(), ["ReplacementString"] = r.ReplacementString, ["Description"] = r.Description });
		for (var i = 0; i < ConversionSettingsTransfer.MaxReplacementEntries - fixedChars.Count + 1; i++)
			replacements.Add(new JObject { ["CharacterToReplace"] = ((char)('a' + i % 20)).ToString() + "", ["ReplacementString"] = "_", ["Description"] = "extra" });

		AssertImportRejected("between 6 and 100",
			root => ((JObject)root["settings"]!)["ReplacementCharacters"] = new JObject { ["Replacement"] = replacements });
	}

	[TestMethod]
	public void Import_RejectsReplacementCharactersWithAlteredMandatoryEntry()
		=> AssertImportRejected("must be the required",
			root =>
			{
				var first = (JObject)((JObject)root["settings"]!)["ReplacementCharacters"]!["Replacement"]![0]!;
				first["Description"] = "Renamed";
			});

	[TestMethod]
	public void Import_RejectsReplacementCharactersWithUnknownProperty()
		=> AssertImportRejected("contains unknown property 'Extra'",
			root =>
			{
				var first = (JObject)((JObject)root["settings"]!)["ReplacementCharacters"]!["Replacement"]![0]!;
				first["Extra"] = true;
			});

	[TestMethod]
	public void Import_RejectsReplacementCharactersWithUnknownRootProperty()
		=> AssertImportRejected("contains unknown property 'Extra'",
			root => ((JObject)root["settings"]!)["ReplacementCharacters"]!["Extra"] = true);

	[TestMethod]
	public void Import_RejectsReplacementCharactersWithDuplicateCharacter()
		=> AssertImportRejected("listed more than once",
			root =>
			{
				var replacements = (JArray)((JObject)root["settings"]!)["ReplacementCharacters"]!["Replacement"]!;
				replacements.Add(new JObject { ["CharacterToReplace"] = "%", ["ReplacementString"] = "pct", ["Description"] = "Percent" });
				replacements.Add(new JObject { ["CharacterToReplace"] = "%", ["ReplacementString"] = "percent", ["Description"] = "Percent again" });
			});

	[TestMethod]
	public void Import_RejectsReplacementCharactersWithInvalidCharacter()
		=> AssertImportRejected("must be a single character",
			root =>
			{
				var replacements = (JArray)((JObject)root["settings"]!)["ReplacementCharacters"]!["Replacement"]!;
				replacements[0]!["CharacterToReplace"] = "ab";
			});

	[TestMethod]
	public void Import_RejectsReplacementCharactersWithControlCharacter()
		=> AssertImportRejected("printable character",
			root =>
			{
				var replacements = (JArray)((JObject)root["settings"]!)["ReplacementCharacters"]!["Replacement"]!;
				replacements.Add(new JObject { ["CharacterToReplace"] = "\u0001", ["ReplacementString"] = "_", ["Description"] = "Control" });
			});

	[TestMethod]
	public void Import_RejectsReplacementCharactersWithNullReplacementString()
		=> AssertImportRejected("must be a string",
			root =>
			{
				var replacements = (JArray)((JObject)root["settings"]!)["ReplacementCharacters"]!["Replacement"]!;
				var extra = new JObject { ["CharacterToReplace"] = "%", ["ReplacementString"] = JValue.CreateNull(), ["Description"] = "Percent" };
				replacements.Add(extra);
			});

	[TestMethod]
	public void Import_AcceptsCustomReplacementCharacter()
	{
		var source = CreateConfigWithSettings();
		var root = ExportJObject(source);
		var replacements = (JArray)((JObject)root["settings"]!)["ReplacementCharacters"]!["Replacement"]!;
		replacements.Add(new JObject { ["CharacterToReplace"] = "#", ["ReplacementString"] = "num", ["Description"] = "Hash" });

		var target = Configuration.CreateMockInstance();
		ConversionSettingsTransfer.ImportFromJson(target, root.ToString());

		var imported = target.ReplacementCharacters.Replacements.Single(r => r.CharacterToReplace == '#');
		Assert.AreEqual("num", imported.ReplacementString);
		Assert.AreEqual("Hash", imported.Description);
		Assert.IsFalse(imported.Mandatory);
	}

	[TestMethod]
	public void Import_RejectsInvalidLastSettingWithoutPartialWrites()
	{
		var source = CreateConfigWithSettings();
		var root = ExportJObject(source);
		((JObject)root["settings"]!)["LameBitrate"] = 999;
		((JObject)root["settings"]!)["FolderTemplate"] = "<author> [<id>]";

		var target = Configuration.CreateMockInstance();
		target.FolderTemplate = "ORIGINAL FOLDER";
		target.FileTemplate = "ORIGINAL FILE";
		target.MinimumFileDuration = 9;

		var ex = Assert.ThrowsExactly<InvalidConversionSettingsException>(
			() => ConversionSettingsTransfer.ImportFromJson(target, root.ToString()));

		StringAssert.Contains(ex.Message, "LameBitrate");
		Assert.AreEqual("ORIGINAL FOLDER", target.FolderTemplate);
		Assert.AreEqual("ORIGINAL FILE", target.FileTemplate);
		Assert.AreEqual(9, target.MinimumFileDuration);
		Assert.AreEqual(false, target.CreateCueSheet);
	}

	[TestMethod]
	public void Export_ClampsMinimumFileDurationToUiRange()
	{
		var config = Configuration.CreateMockInstance();
		config.MinimumFileDuration = 500;

		var root = ExportJObject(config);

		Assert.AreEqual(120, (int?)((JObject)root["settings"]!)["MinimumFileDuration"]);
	}
}