using AaxDecrypter;
using FileManager;
using LibationFileManager.Templates;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LibationFileManager;

/// <summary>
/// Portable JSON export/import for the file-conversion settings: naming templates, replacement
/// characters, audio quality and fix-up options. Paths, accounts, tokens, Audiobookshelf
/// credentials, window/grid layout and other machine-specific settings are never included.
/// </summary>
public static class ConversionSettingsTransfer
{
	public const string FormatName = "Libation.ConversionSettings";
	public const int FormatVersion = 1;
	public const string DefaultFileName = "libation-conversion-settings.json";

	private const string FormatProperty = "format";
	private const string VersionProperty = "version";
	private const string SettingsProperty = "settings";

	/// <summary>Upper bound for <see cref="ReplacementCharacters.Replacements"/> entries accepted on import.</summary>
	public const int MaxReplacementEntries = 100;

	private const int MinMinimumFileDuration = 0;
	/// <summary>Both settings UIs cap the minimum chapter duration at 120 seconds.</summary>
	private const int MaxMinimumFileDuration = 120;
	private const int MinLameBitrate = 16;
	private const int MaxLameBitrate = 320;
	private const int MinLameVBRQuality = 0;
	private const int MaxLameVBRQuality = 9;

	public static string ExportToJson(Configuration config)
	{
		ArgumentNullException.ThrowIfNull(config);

		var settings = ToJObject(Read(config));
		var root = new JObject
		{
			[FormatProperty] = FormatName,
			[VersionProperty] = FormatVersion,
			[SettingsProperty] = settings
		};
		return root.ToString(Formatting.Indented);
	}

	/// <summary>
	/// Validate <paramref name="json"/> completely, then apply it to <paramref name="config"/>.
	/// Throws <see cref="InvalidConversionSettingsException"/> without touching the configuration
	/// when the document is malformed, from an unsupported version, or contains invalid values.
	/// </summary>
	public static void ImportFromJson(Configuration config, string json)
	{
		ArgumentNullException.ThrowIfNull(config);

		var incoming = Parse(json);
		var original = Read(config);

		try
		{
			Write(config, incoming);
		}
		catch
		{
			try
			{
				Write(config, original);
			}
			catch (Exception rollbackException)
			{
				Serilog.Log.Logger.Error(rollbackException, "Failed to restore conversion settings after a failed import");
			}
			throw;
		}
	}

	private sealed class SettingsSnapshot
	{
		public required string FolderTemplate { get; init; }
		public required string FileTemplate { get; init; }
		public required string ChapterFileTemplate { get; init; }
		public required string ChapterTitleTemplate { get; init; }
		public required ReplacementCharacters ReplacementCharacters { get; init; }
		public required Configuration.DownloadQuality FileDownloadQuality { get; init; }
		public required bool AllowLibationFixup { get; init; }
		public required bool CreateCueSheet { get; init; }
		public required bool RetainAaxFile { get; init; }
		public required bool SplitFilesByChapter { get; init; }
		public required int MinimumFileDuration { get; init; }
		public required bool MergeOpeningAndEndCredits { get; init; }
		public required bool StripUnabridged { get; init; }
		public required bool UseBookDescriptionAsComment { get; init; }
		public required bool StripAudibleBrandAudio { get; init; }
		public required bool DecryptToLossy { get; init; }
		public required bool MoveMoovToBeginning { get; init; }
		public required AAXClean.SampleRate MaxSampleRate { get; init; }
		public required bool LameTargetBitrate { get; init; }
		public required NAudio.Lame.EncoderQuality LameEncoderQuality { get; init; }
		public required bool LameDownsampleMono { get; init; }
		public required int LameBitrate { get; init; }
		public required bool LameConstantBitrate { get; init; }
		public required bool LameMatchSourceBR { get; init; }
		public required int LameVBRQuality { get; init; }
		public required bool DownloadCoverArt { get; init; }
		public required bool CombineNestedChapterTitles { get; init; }
		public required bool DownloadClipsBookmarks { get; init; }
		public required Configuration.ClipBookmarkFormat ClipsBookmarksFileFormat { get; init; }
		public required Configuration.DateTimeSource CreationTime { get; init; }
		public required Configuration.DateTimeSource LastWriteTime { get; init; }
		public required bool SaveMetadataToFile { get; init; }
		public required bool UseCoverAsFolderIcon { get; init; }
	}

	#region export

	private static SettingsSnapshot Read(Configuration config)
		=> new()
		{
			FolderTemplate = config.FolderTemplate,
			FileTemplate = config.FileTemplate,
			ChapterFileTemplate = config.ChapterFileTemplate,
			ChapterTitleTemplate = config.ChapterTitleTemplate,
			ReplacementCharacters = config.ReplacementCharacters,
			FileDownloadQuality = config.FileDownloadQuality,
			AllowLibationFixup = config.AllowLibationFixup,
			CreateCueSheet = config.CreateCueSheet,
			RetainAaxFile = config.RetainAaxFile,
			SplitFilesByChapter = config.SplitFilesByChapter,
			MinimumFileDuration = Math.Clamp(config.MinimumFileDuration, MinMinimumFileDuration, MaxMinimumFileDuration),
			MergeOpeningAndEndCredits = config.MergeOpeningAndEndCredits,
			StripUnabridged = config.StripUnabridged,
			UseBookDescriptionAsComment = config.UseBookDescriptionAsComment,
			StripAudibleBrandAudio = config.StripAudibleBrandAudio,
			DecryptToLossy = config.DecryptToLossy,
			MoveMoovToBeginning = config.MoveMoovToBeginning,
			MaxSampleRate = config.MaxSampleRate,
			LameTargetBitrate = config.LameTargetBitrate,
			LameEncoderQuality = config.LameEncoderQuality,
			LameDownsampleMono = config.LameDownsampleMono,
			LameBitrate = config.LameBitrate,
			LameConstantBitrate = config.LameConstantBitrate,
			LameMatchSourceBR = config.LameMatchSourceBR,
			LameVBRQuality = config.LameVBRQuality,
			DownloadCoverArt = config.DownloadCoverArt,
			CombineNestedChapterTitles = config.CombineNestedChapterTitles,
			DownloadClipsBookmarks = config.DownloadClipsBookmarks,
			ClipsBookmarksFileFormat = config.ClipsBookmarksFileFormat,
			CreationTime = config.CreationTime,
			LastWriteTime = config.LastWriteTime,
			SaveMetadataToFile = config.SaveMetadataToFile,
			UseCoverAsFolderIcon = config.UseCoverAsFolderIcon,
		};

	private static JObject ToJObject(SettingsSnapshot s)
		=> new()
		{
			[nameof(s.FolderTemplate)] = s.FolderTemplate,
			[nameof(s.FileTemplate)] = s.FileTemplate,
			[nameof(s.ChapterFileTemplate)] = s.ChapterFileTemplate,
			[nameof(s.ChapterTitleTemplate)] = s.ChapterTitleTemplate,
			[nameof(s.ReplacementCharacters)] = JToken.FromObject(s.ReplacementCharacters),
			[nameof(s.FileDownloadQuality)] = s.FileDownloadQuality.ToString(),
			[nameof(s.AllowLibationFixup)] = s.AllowLibationFixup,
			[nameof(s.CreateCueSheet)] = s.CreateCueSheet,
			[nameof(s.RetainAaxFile)] = s.RetainAaxFile,
			[nameof(s.SplitFilesByChapter)] = s.SplitFilesByChapter,
			[nameof(s.MinimumFileDuration)] = s.MinimumFileDuration,
			[nameof(s.MergeOpeningAndEndCredits)] = s.MergeOpeningAndEndCredits,
			[nameof(s.StripUnabridged)] = s.StripUnabridged,
			[nameof(s.UseBookDescriptionAsComment)] = s.UseBookDescriptionAsComment,
			[nameof(s.StripAudibleBrandAudio)] = s.StripAudibleBrandAudio,
			[nameof(s.DecryptToLossy)] = s.DecryptToLossy,
			[nameof(s.MoveMoovToBeginning)] = s.MoveMoovToBeginning,
			[nameof(s.MaxSampleRate)] = s.MaxSampleRate.ToString(),
			[nameof(s.LameTargetBitrate)] = s.LameTargetBitrate,
			[nameof(s.LameEncoderQuality)] = s.LameEncoderQuality.ToString(),
			[nameof(s.LameDownsampleMono)] = s.LameDownsampleMono,
			[nameof(s.LameBitrate)] = s.LameBitrate,
			[nameof(s.LameConstantBitrate)] = s.LameConstantBitrate,
			[nameof(s.LameMatchSourceBR)] = s.LameMatchSourceBR,
			[nameof(s.LameVBRQuality)] = s.LameVBRQuality,
			[nameof(s.DownloadCoverArt)] = s.DownloadCoverArt,
			[nameof(s.CombineNestedChapterTitles)] = s.CombineNestedChapterTitles,
			[nameof(s.DownloadClipsBookmarks)] = s.DownloadClipsBookmarks,
			[nameof(s.ClipsBookmarksFileFormat)] = s.ClipsBookmarksFileFormat.ToString(),
			[nameof(s.CreationTime)] = s.CreationTime.ToString(),
			[nameof(s.LastWriteTime)] = s.LastWriteTime.ToString(),
			[nameof(s.SaveMetadataToFile)] = s.SaveMetadataToFile,
			[nameof(s.UseCoverAsFolderIcon)] = s.UseCoverAsFolderIcon,
		};

	#endregion

	#region import

	private static readonly string[] KnownSettings =
	[
		nameof(SettingsSnapshot.FolderTemplate),
		nameof(SettingsSnapshot.FileTemplate),
		nameof(SettingsSnapshot.ChapterFileTemplate),
		nameof(SettingsSnapshot.ChapterTitleTemplate),
		nameof(SettingsSnapshot.ReplacementCharacters),
		nameof(SettingsSnapshot.FileDownloadQuality),
		nameof(SettingsSnapshot.AllowLibationFixup),
		nameof(SettingsSnapshot.CreateCueSheet),
		nameof(SettingsSnapshot.RetainAaxFile),
		nameof(SettingsSnapshot.SplitFilesByChapter),
		nameof(SettingsSnapshot.MinimumFileDuration),
		nameof(SettingsSnapshot.MergeOpeningAndEndCredits),
		nameof(SettingsSnapshot.StripUnabridged),
		nameof(SettingsSnapshot.UseBookDescriptionAsComment),
		nameof(SettingsSnapshot.StripAudibleBrandAudio),
		nameof(SettingsSnapshot.DecryptToLossy),
		nameof(SettingsSnapshot.MoveMoovToBeginning),
		nameof(SettingsSnapshot.MaxSampleRate),
		nameof(SettingsSnapshot.LameTargetBitrate),
		nameof(SettingsSnapshot.LameEncoderQuality),
		nameof(SettingsSnapshot.LameDownsampleMono),
		nameof(SettingsSnapshot.LameBitrate),
		nameof(SettingsSnapshot.LameConstantBitrate),
		nameof(SettingsSnapshot.LameMatchSourceBR),
		nameof(SettingsSnapshot.LameVBRQuality),
		nameof(SettingsSnapshot.DownloadCoverArt),
		nameof(SettingsSnapshot.CombineNestedChapterTitles),
		nameof(SettingsSnapshot.DownloadClipsBookmarks),
		nameof(SettingsSnapshot.ClipsBookmarksFileFormat),
		nameof(SettingsSnapshot.CreationTime),
		nameof(SettingsSnapshot.LastWriteTime),
		nameof(SettingsSnapshot.SaveMetadataToFile),
		nameof(SettingsSnapshot.UseCoverAsFolderIcon),
	];

	private static SettingsSnapshot Parse(string json)
	{
		if (string.IsNullOrWhiteSpace(json))
			throw new InvalidConversionSettingsException("The file is empty.");

		JObject root;
		try
		{
			using var stringReader = new StringReader(json);
			using var jsonReader = new JsonTextReader(stringReader) { DateParseHandling = DateParseHandling.None };
			if (JToken.ReadFrom(jsonReader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error }) is not JObject parsedRoot)
				throw new InvalidConversionSettingsException("The file is not a Libation conversion settings file.");
			while (jsonReader.Read())
			{
				if (jsonReader.TokenType != JsonToken.Comment)
					throw new InvalidConversionSettingsException("The file contains unexpected content after the settings document.");
			}
			root = parsedRoot;
		}
		catch (InvalidConversionSettingsException)
		{
			throw;
		}
		catch (Newtonsoft.Json.JsonException ex)
		{
			throw new InvalidConversionSettingsException($"The file is not valid JSON: {ex.Message}");
		}

		foreach (var property in root.Properties())
		{
			if (property.Name is not (FormatProperty or VersionProperty or SettingsProperty))
				throw new InvalidConversionSettingsException($"Unknown top-level property '{property.Name}'. This is not a Libation conversion settings file.");
		}

		if (root[FormatProperty]?.Type is not JTokenType.String || (string?)root[FormatProperty] != FormatName)
			throw new InvalidConversionSettingsException($"The file is not a Libation conversion settings file (expected \"{FormatProperty}\": \"{FormatName}\").");

		var versionToken = root[VersionProperty];
		if (versionToken?.Type is not JTokenType.Integer)
			throw new InvalidConversionSettingsException($"The file is missing a valid \"{VersionProperty}\".");
		long version;
		try
		{
			version = versionToken.Value<long>();
		}
		catch (OverflowException)
		{
			throw new InvalidConversionSettingsException($"The file was created by a newer version of Libation (format version {versionToken}; this version supports version {FormatVersion}).");
		}
		if (version > FormatVersion)
			throw new InvalidConversionSettingsException($"The file was created by a newer version of Libation (format version {version}; this version supports version {FormatVersion}).");
		if (version != FormatVersion)
			throw new InvalidConversionSettingsException($"Unsupported settings format version {version}. This version of Libation supports version {FormatVersion}.");

		if (root[SettingsProperty] is not JObject settings)
			throw new InvalidConversionSettingsException($"The file is missing the \"{SettingsProperty}\" object.");

		foreach (var property in settings.Properties())
		{
			if (!KnownSettings.Contains(property.Name, StringComparer.Ordinal))
				throw new InvalidConversionSettingsException($"Unknown setting '{property.Name}'. Only file conversion settings can be imported.");
		}

		var missing = KnownSettings.Where(name => settings[name] is null).ToArray();
		if (missing.Length > 0)
			throw new InvalidConversionSettingsException($"Missing setting(s): {string.Join(", ", missing)}.");

		return new SettingsSnapshot
		{
			FolderTemplate = ParseTemplate<Templates.Templates.FolderTemplate>(settings, nameof(SettingsSnapshot.FolderTemplate)),
			FileTemplate = ParseTemplate<Templates.Templates.FileTemplate>(settings, nameof(SettingsSnapshot.FileTemplate)),
			ChapterFileTemplate = ParseTemplate<Templates.Templates.ChapterFileTemplate>(settings, nameof(SettingsSnapshot.ChapterFileTemplate)),
			ChapterTitleTemplate = ParseTemplate<Templates.Templates.ChapterTitleTemplate>(settings, nameof(SettingsSnapshot.ChapterTitleTemplate)),
			ReplacementCharacters = ParseReplacementCharacters(settings[nameof(SettingsSnapshot.ReplacementCharacters)]!),
			FileDownloadQuality = ParseEnum<Configuration.DownloadQuality>(settings, nameof(SettingsSnapshot.FileDownloadQuality)),
			AllowLibationFixup = ParseBool(settings, nameof(SettingsSnapshot.AllowLibationFixup)),
			CreateCueSheet = ParseBool(settings, nameof(SettingsSnapshot.CreateCueSheet)),
			RetainAaxFile = ParseBool(settings, nameof(SettingsSnapshot.RetainAaxFile)),
			SplitFilesByChapter = ParseBool(settings, nameof(SettingsSnapshot.SplitFilesByChapter)),
			MinimumFileDuration = ParseInt(settings, nameof(SettingsSnapshot.MinimumFileDuration), MinMinimumFileDuration, MaxMinimumFileDuration),
			MergeOpeningAndEndCredits = ParseBool(settings, nameof(SettingsSnapshot.MergeOpeningAndEndCredits)),
			StripUnabridged = ParseBool(settings, nameof(SettingsSnapshot.StripUnabridged)),
			UseBookDescriptionAsComment = ParseBool(settings, nameof(SettingsSnapshot.UseBookDescriptionAsComment)),
			StripAudibleBrandAudio = ParseBool(settings, nameof(SettingsSnapshot.StripAudibleBrandAudio)),
			DecryptToLossy = ParseBool(settings, nameof(SettingsSnapshot.DecryptToLossy)),
			MoveMoovToBeginning = ParseBool(settings, nameof(SettingsSnapshot.MoveMoovToBeginning)),
			MaxSampleRate = ParseSampleRate(settings, nameof(SettingsSnapshot.MaxSampleRate)),
			LameTargetBitrate = ParseBool(settings, nameof(SettingsSnapshot.LameTargetBitrate)),
			LameEncoderQuality = ParseEnum<NAudio.Lame.EncoderQuality>(settings, nameof(SettingsSnapshot.LameEncoderQuality)),
			LameDownsampleMono = ParseBool(settings, nameof(SettingsSnapshot.LameDownsampleMono)),
			LameBitrate = ParseInt(settings, nameof(SettingsSnapshot.LameBitrate), MinLameBitrate, MaxLameBitrate),
			LameConstantBitrate = ParseBool(settings, nameof(SettingsSnapshot.LameConstantBitrate)),
			LameMatchSourceBR = ParseBool(settings, nameof(SettingsSnapshot.LameMatchSourceBR)),
			LameVBRQuality = ParseInt(settings, nameof(SettingsSnapshot.LameVBRQuality), MinLameVBRQuality, MaxLameVBRQuality),
			DownloadCoverArt = ParseBool(settings, nameof(SettingsSnapshot.DownloadCoverArt)),
			CombineNestedChapterTitles = ParseBool(settings, nameof(SettingsSnapshot.CombineNestedChapterTitles)),
			DownloadClipsBookmarks = ParseBool(settings, nameof(SettingsSnapshot.DownloadClipsBookmarks)),
			ClipsBookmarksFileFormat = ParseEnum<Configuration.ClipBookmarkFormat>(settings, nameof(SettingsSnapshot.ClipsBookmarksFileFormat)),
			CreationTime = ParseEnum<Configuration.DateTimeSource>(settings, nameof(SettingsSnapshot.CreationTime)),
			LastWriteTime = ParseEnum<Configuration.DateTimeSource>(settings, nameof(SettingsSnapshot.LastWriteTime)),
			SaveMetadataToFile = ParseBool(settings, nameof(SettingsSnapshot.SaveMetadataToFile)),
			UseCoverAsFolderIcon = ParseBool(settings, nameof(SettingsSnapshot.UseCoverAsFolderIcon)),
		};
	}

	private static void Write(Configuration config, SettingsSnapshot s)
	{
		config.FolderTemplate = s.FolderTemplate;
		config.FileTemplate = s.FileTemplate;
		config.ChapterFileTemplate = s.ChapterFileTemplate;
		config.ChapterTitleTemplate = s.ChapterTitleTemplate;
		config.ReplacementCharacters = s.ReplacementCharacters;
		config.FileDownloadQuality = s.FileDownloadQuality;
		config.AllowLibationFixup = s.AllowLibationFixup;
		config.CreateCueSheet = s.CreateCueSheet;
		config.RetainAaxFile = s.RetainAaxFile;
		config.SplitFilesByChapter = s.SplitFilesByChapter;
		config.MinimumFileDuration = s.MinimumFileDuration;
		config.MergeOpeningAndEndCredits = s.MergeOpeningAndEndCredits;
		config.StripUnabridged = s.StripUnabridged;
		config.UseBookDescriptionAsComment = s.UseBookDescriptionAsComment;
		config.StripAudibleBrandAudio = s.StripAudibleBrandAudio;
		config.DecryptToLossy = s.DecryptToLossy;
		config.MoveMoovToBeginning = s.MoveMoovToBeginning;
		config.MaxSampleRate = s.MaxSampleRate;
		config.LameTargetBitrate = s.LameTargetBitrate;
		config.LameEncoderQuality = s.LameEncoderQuality;
		config.LameDownsampleMono = s.LameDownsampleMono;
		config.LameBitrate = s.LameBitrate;
		config.LameConstantBitrate = s.LameConstantBitrate;
		config.LameMatchSourceBR = s.LameMatchSourceBR;
		config.LameVBRQuality = s.LameVBRQuality;
		config.DownloadCoverArt = s.DownloadCoverArt;
		config.CombineNestedChapterTitles = s.CombineNestedChapterTitles;
		config.DownloadClipsBookmarks = s.DownloadClipsBookmarks;
		config.ClipsBookmarksFileFormat = s.ClipsBookmarksFileFormat;
		config.CreationTime = s.CreationTime;
		config.LastWriteTime = s.LastWriteTime;
		config.SaveMetadataToFile = s.SaveMetadataToFile;
		config.UseCoverAsFolderIcon = s.UseCoverAsFolderIcon;
	}

	private static string ParseTemplate<T>(JObject settings, string name)
		where T : Templates.Templates, ITemplate, new()
	{
		var text = ParseString(settings, name);
		if (!Templates.Templates.TryGetTemplate<T>(text, out var template) || template.Errors.Any())
		{
			var details = template is null ? "" : string.Join(" ", template.Errors);
			throw new InvalidConversionSettingsException(
				$"Setting '{name}' is not a valid template.{(string.IsNullOrWhiteSpace(details) ? "" : " " + details)}");
		}
		return text;
	}

	private static ReplacementCharacters ParseReplacementCharacters(JToken token)
	{
		const string settingName = nameof(SettingsSnapshot.ReplacementCharacters);

		if (token is not JObject obj)
			throw new InvalidConversionSettingsException($"Setting '{settingName}' must be an object with a \"Replacement\" array.");

		foreach (var property in obj.Properties())
		{
			if (property.Name != nameof(Replacement))
				throw new InvalidConversionSettingsException($"Setting '{settingName}' contains unknown property '{property.Name}'.");
		}

		if (obj[nameof(Replacement)] is not JArray array)
			throw new InvalidConversionSettingsException($"Setting '{settingName}' must contain a \"Replacement\" array.");

		if (array.Count < Replacement.FIXED_COUNT || array.Count > MaxReplacementEntries)
			throw new InvalidConversionSettingsException(
				$"Setting '{settingName}' must contain between {Replacement.FIXED_COUNT} and {MaxReplacementEntries} entries.");

		var fixedDefaults = ReplacementCharacters.Default(ntfs: false).Replacements;
		var entries = new List<Replacement>(array.Count);
		var seenChars = new HashSet<char>();

		for (var i = 0; i < array.Count; i++)
		{
			var entryName = $"{settingName}[{i}]";
			if (array[i] is not JObject item)
				throw new InvalidConversionSettingsException($"{entryName} must be an object.");

			foreach (var property in item.Properties())
			{
				if (property.Name is not (nameof(Replacement.CharacterToReplace) or nameof(Replacement.ReplacementString) or nameof(Replacement.Description)))
					throw new InvalidConversionSettingsException($"{entryName} contains unknown property '{property.Name}'.");
			}

			var character = ParseReplacementChar(item, entryName);
			var replacementText = ParseString(item, nameof(Replacement.ReplacementString), entryName);
			var description = ParseString(item, nameof(Replacement.Description), entryName);

			if (i < Replacement.FIXED_COUNT)
			{
				if (character != fixedDefaults[i].CharacterToReplace || description != fixedDefaults[i].Description)
					throw new InvalidConversionSettingsException(
						$"{entryName} must be the required \"{fixedDefaults[i].Description}\" replacement.");

				seenChars.Add(character);
				entries.Add(new Replacement(character, replacementText, description) { Mandatory = true });
			}
			else
			{
				if (character == default || char.IsControl(character))
					throw new InvalidConversionSettingsException($"{entryName}.{nameof(Replacement.CharacterToReplace)} must be a printable character.");
				if (!seenChars.Add(character))
					throw new InvalidConversionSettingsException($"{entryName}.{nameof(Replacement.CharacterToReplace)} '{character}' is listed more than once.");
				entries.Add(new Replacement(character, replacementText, description));
			}
		}

		return new ReplacementCharacters { Replacements = entries };
	}

	private static char ParseReplacementChar(JObject item, string entryName)
	{
		var token = item[nameof(Replacement.CharacterToReplace)]
			?? throw new InvalidConversionSettingsException($"{entryName} is missing \"{nameof(Replacement.CharacterToReplace)}\".");
		if (token.Type is not JTokenType.String || token.Value<string>() is not { Length: 1 } text)
			throw new InvalidConversionSettingsException($"{entryName}.{nameof(Replacement.CharacterToReplace)} must be a single character.");
		return text[0];
	}

	private static string ParseString(JObject obj, string name, string? owner = null)
	{
		var prefix = owner is null ? "" : owner + ".";
		var token = obj[name] ?? throw new InvalidConversionSettingsException($"Missing setting '{prefix}{name}'.");
		if (token.Type is not JTokenType.String || token.Value<string>() is not string value)
			throw new InvalidConversionSettingsException($"Setting '{prefix}{name}' must be a string.");
		return value;
	}

	private static bool ParseBool(JObject settings, string name)
	{
		var token = settings[name]!;
		if (token.Type is not JTokenType.Boolean)
			throw new InvalidConversionSettingsException($"Setting '{name}' must be true or false.");
		return token.Value<bool>();
	}

	private static int ParseInt(JObject settings, string name, int min, int max)
	{
		var token = settings[name]!;
		if (token.Type is not JTokenType.Integer)
			throw new InvalidConversionSettingsException($"Setting '{name}' must be a whole number between {min} and {max}.");

		long value;
		try
		{
			value = token.Value<long>();
		}
		catch (OverflowException)
		{
			throw new InvalidConversionSettingsException($"Setting '{name}' must be a whole number between {min} and {max}.");
		}

		if (value < min || value > max)
			throw new InvalidConversionSettingsException($"Setting '{name}' must be between {min} and {max} (got {value}).");
		return (int)value;
	}

	private static T ParseEnum<T>(JObject settings, string name) where T : struct, Enum
	{
		var token = settings[name]!;
		if (token.Type is not JTokenType.String || token.Value<string>() is not string text)
			throw new InvalidConversionSettingsException($"Setting '{name}' must be one of: {string.Join(", ", Enum.GetNames<T>())}.");

		if (!Enum.GetNames<T>().Contains(text, StringComparer.Ordinal))
			throw new InvalidConversionSettingsException($"Setting '{name}' has an unsupported value \"{text}\". Expected one of: {string.Join(", ", Enum.GetNames<T>())}.");
		return Enum.Parse<T>(text);
	}

	private static AAXClean.SampleRate ParseSampleRate(JObject settings, string name)
	{
		var token = settings[name]!;
		var supported = Enum.GetValues<AAXClean.SampleRate>()
			.Where(r => r >= AAXClean.SampleRate.Hz_8000 && r <= AAXClean.SampleRate.Hz_48000)
			.ToArray();
		var supportedNames = supported.Select(r => r.ToString()).ToArray();

		if (token.Type is not JTokenType.String || token.Value<string>() is not string text || !supportedNames.Contains(text, StringComparer.Ordinal))
			throw new InvalidConversionSettingsException($"Setting '{name}' has an unsupported value. Expected one of: {string.Join(", ", supportedNames)}.");
		return Enum.Parse<AAXClean.SampleRate>(text);
	}

	#endregion
}

/// <summary>The imported conversion settings file is malformed or contains invalid or unsupported values.</summary>
public sealed class InvalidConversionSettingsException : Exception
{
	public InvalidConversionSettingsException(string message) : base(message) { }
}