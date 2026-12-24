using DataLayer;
using FileLiberator;
using LibationFileManager;

namespace LibationUiBase;

/// <summary>
/// Defaults for the manual Clips and Bookmarks export dialog in both frontends. They mirror the
/// automatic clips/bookmarks download: start in the book's own folder and use the configured format
/// (issue #1396).
/// </summary>
public static class BookRecordsExportDefaults
{
	/// <summary>Formats in the order both export dialogs list them.</summary>
	public static IReadOnlyList<Configuration.ClipBookmarkFormat> Formats { get; } =
	[
		Configuration.ClipBookmarkFormat.Xlsx,
		Configuration.ClipBookmarkFormat.CSV,
		Configuration.ClipBookmarkFormat.Json,
	];

	/// <summary>File extension for a clips/bookmarks format, without the leading dot.</summary>
	public static string GetExtension(Configuration.ClipBookmarkFormat format) => format switch
	{
		Configuration.ClipBookmarkFormat.Xlsx => "xlsx",
		Configuration.ClipBookmarkFormat.CSV => "csv",
		Configuration.ClipBookmarkFormat.Json => "json",
		_ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unsupported clips and bookmarks format")
	};

	/// <summary>1-based WinForms SaveFileDialog.FilterIndex for the format, following <see cref="Formats"/>.</summary>
	public static int GetFilterIndex(Configuration.ClipBookmarkFormat format)
	{
		var index = Formats.ToList().IndexOf(format);
		if (index < 0)
			throw new ArgumentOutOfRangeException(nameof(format), format, "Unsupported clips and bookmarks format");
		return index + 1;
	}

	/// <summary>
	/// Folder the export dialog should open in: the book's own folder, where the automatic
	/// clips/bookmarks download writes, when it exists. A book that has not been downloaded yet falls
	/// back to the Books directory, or null to leave the dialog's own default when Books is not set.
	/// </summary>
	public static string? GetDefaultDirectory(LibraryBook libraryBook, Configuration? config = null)
	{
		config ??= Configuration.Instance;

		string? bookDirectory = null;
		try
		{
			bookDirectory = AudibleFileStorage.Audio.GetDestinationDirectory(libraryBook, config);
		}
		catch (Exception ex)
		{
			Serilog.Log.Logger.Warning(ex, "Could not determine the clips and bookmarks directory for {Book}", libraryBook.Book.TitleWithSubtitle);
		}

		if (bookDirectory is not null)
		{
			var directory = ToUnprefixedPath(bookDirectory);
			if (System.IO.Directory.Exists(directory))
				return directory;
		}

		var booksDirectory = config.Books?.PathWithoutPrefix;
		return !string.IsNullOrWhiteSpace(booksDirectory) && System.IO.Directory.Exists(booksDirectory)
			? booksDirectory
			: null;
	}

	// Folder templates build Windows paths with the long-path prefix; file pickers expect the plain path.
	private static string ToUnprefixedPath(string path)
		=> path.StartsWith(@"\\?\") ? path[4..] : path;
}