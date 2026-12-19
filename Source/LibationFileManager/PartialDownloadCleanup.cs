using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LibationFileManager;

/// <summary>How a set of partial-download files in DownloadsInProgress relates to the library.</summary>
public enum PartialDownloadOwner
{
	/// <summary>The book is in the library and not yet downloaded: the files are a resumable download. Never removed.</summary>
	Pending,
	/// <summary>The book is already liberated: the files are leftovers nothing will ever resume.</summary>
	Liberated,
	/// <summary>No such book in the library (removed, or in the trash).</summary>
	NotInLibrary,
}

/// <summary>
/// Removes partial downloads that nothing will ever resume. DownloadsInProgress holds &lt;productId&gt;.aaxc,
/// .json (download state, including a signed URL) and .key (plaintext decryption key) per book; they are
/// deliberately kept across failures for resume, but nothing ever removed them once the book was liberated some
/// other way or left the library.
/// <para>
/// A book's files are only removed together, and only once none of them has been written to for the
/// owner-specific minimum age, so a download in progress (in this process or a concurrent LibationCli) is never
/// touched. Partials for books still waiting to be downloaded are always kept.
/// </para>
/// </summary>
public static class PartialDownloadCleanup
{
	public static readonly TimeSpan DefaultLiberatedMinAge = TimeSpan.FromDays(1);
	/// <summary>Generous so a book restored from the trash, or re-added by the next scan, can still resume.</summary>
	public static readonly TimeSpan DefaultNotInLibraryMinAge = TimeSpan.FromDays(30);

	/// <summary>Files in <paramref name="downloadsInProgressDirectory"/> that may be deleted.</summary>
	public static List<string> FindRemovable(
		string downloadsInProgressDirectory,
		Func<string, PartialDownloadOwner> classify,
		DateTime utcNow,
		TimeSpan liberatedMinAge,
		TimeSpan notInLibraryMinAge)
	{
		if (!Directory.Exists(downloadsInProgressDirectory))
			return [];

		var removable = new List<string>();
		var groups = Directory.EnumerateFiles(downloadsInProgressDirectory)
			.GroupBy(ProductIdOf, StringComparer.OrdinalIgnoreCase);

		foreach (var group in groups)
		{
			if (string.IsNullOrWhiteSpace(group.Key))
				continue;

			var minAge = classify(group.Key) switch
			{
				PartialDownloadOwner.Liberated => liberatedMinAge,
				PartialDownloadOwner.NotInLibrary => notInLibraryMinAge,
				_ => (TimeSpan?)null,
			};
			if (minAge is null)
				continue;

			var lastWrite = group.Max(f => File.GetLastWriteTimeUtc(f));
			if (utcNow - lastWrite >= minAge)
				removable.AddRange(group);
		}
		return removable;
	}

	/// <summary>Deletes what <see cref="FindRemovable"/> returns. Never throws.</summary>
	/// <returns>The number of files deleted.</returns>
	public static int Sweep(
		string? downloadsInProgressDirectory,
		Func<string, PartialDownloadOwner> classify,
		TimeSpan? liberatedMinAge = null,
		TimeSpan? notInLibraryMinAge = null)
	{
		if (string.IsNullOrWhiteSpace(downloadsInProgressDirectory))
			return 0;
		try
		{
			var files = FindRemovable(
				downloadsInProgressDirectory,
				classify,
				DateTime.UtcNow,
				liberatedMinAge ?? DefaultLiberatedMinAge,
				notInLibraryMinAge ?? DefaultNotInLibraryMinAge);

			return files.Count(f => FileManager.FileUtility.TrySaferDelete(f));
		}
		catch (Exception ex)
		{
			Serilog.Log.Logger.Warning(ex, "Error cleaning up stale partial downloads in {Folder}", downloadsInProgressDirectory);
			return 0;
		}
	}

	/// <summary>"B0ABC12345.aaxc" -&gt; "B0ABC12345"</summary>
	internal static string ProductIdOf(string path)
	{
		var name = Path.GetFileName(path);
		var dot = name.IndexOf('.');
		return dot < 0 ? name : name[..dot];
	}
}
