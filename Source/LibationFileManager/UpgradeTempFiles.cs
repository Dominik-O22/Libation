using System;
using System.IO;
using System.Linq;

namespace LibationFileManager;

/// <summary>
/// Housekeeping for the files an in-app upgrade leaves in the system temp folder: the per-run
/// <c>Libation-upgrade-*</c> staging folders holding the downloaded zip (and, on Windows, the copied
/// ZipExtractor.exe), plus the ZipExtractor.exe older versions copied straight into the temp root.
/// None of these were ever deleted.
/// </summary>
public static class UpgradeTempFiles
{
	public const string StagingPrefix = "Libation-upgrade-";
	public const string LegacyZipExtractorName = "ZipExtractor.exe";

	/// <summary>
	/// Long enough that a failed install can still be finished by hand from the temp folder (the failure
	/// message points there) and that the post-restart verification of a successful one has long since run.
	/// </summary>
	public static readonly TimeSpan DefaultStaleAge = TimeSpan.FromDays(7);

	private static string TempRoot => Path.GetFullPath(Path.GetTempPath());

	/// <summary>True if <paramref name="directory"/> is a staging folder created by the upgrader directly under <paramref name="tempRoot"/>.</summary>
	public static bool IsStagingDirectory(string? directory, string? tempRoot = null)
	{
		if (string.IsNullOrWhiteSpace(directory))
			return false;
		var full = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
		var root = Path.GetFullPath(tempRoot ?? TempRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
		return Path.GetFileName(full).StartsWith(StagingPrefix, StringComparison.Ordinal)
			&& string.Equals(Path.GetDirectoryName(full), root, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Deletes the staging folder holding <paramref name="upgradeBundlePath"/>. Does nothing unless that folder
	/// is one the upgrader created, so a bundle the user pointed at elsewhere is never touched. Never throws.
	/// </summary>
	public static bool TryDeleteStagingDirectoryFor(string? upgradeBundlePath, string? tempRoot = null)
	{
		try
		{
			var dir = string.IsNullOrWhiteSpace(upgradeBundlePath) ? null : Path.GetDirectoryName(Path.GetFullPath(upgradeBundlePath));
			if (!IsStagingDirectory(dir, tempRoot) || !Directory.Exists(dir))
				return false;
			Directory.Delete(dir!, recursive: true);
			try { Serilog.Log.Logger.Information("Removed upgrade staging folder {Folder}", dir); } catch { }
			return true;
		}
		catch (Exception ex)
		{
			Serilog.Log.Logger.Warning(ex, "Could not delete upgrade staging folder for {Bundle}", upgradeBundlePath);
			return false;
		}
	}

	/// <summary>
	/// Deletes staging folders, and a legacy ZipExtractor.exe in the temp root, that have not been written to for
	/// at least <paramref name="minAge"/>. The age gate keeps it from touching a download another Libation
	/// install (one with a different LibationFiles folder) may have in progress. Never throws.
	/// </summary>
	/// <returns>The number of folders and files deleted.</returns>
	public static int SweepStale(TimeSpan minAge, string? tempRoot = null)
	{
		int deleted = 0;
		try
		{
			var root = tempRoot ?? TempRoot;
			var cutoff = DateTime.UtcNow - minAge;

			foreach (var dir in Directory.EnumerateDirectories(root, StagingPrefix + "*").ToArray())
			{
				try
				{
					if (LastWriteUtc(dir) > cutoff)
						continue;
					Directory.Delete(dir, recursive: true);
					deleted++;
				}
				catch (Exception ex)
				{
					// e.g. another OS user's folder in a shared /tmp
					Serilog.Log.Logger.Debug(ex, "Could not delete stale upgrade folder {Folder}", dir);
				}
			}

			var legacyExtractor = Path.Combine(root, LegacyZipExtractorName);
			try
			{
				if (File.Exists(legacyExtractor) && File.GetLastWriteTimeUtc(legacyExtractor) <= cutoff)
				{
					File.Delete(legacyExtractor);
					deleted++;
				}
			}
			catch (Exception ex)
			{
				Serilog.Log.Logger.Debug(ex, "Could not delete {File}", legacyExtractor);
			}
		}
		catch (Exception ex)
		{
			Serilog.Log.Logger.Warning(ex, "Error sweeping stale upgrade files");
		}
		return deleted;
	}

	private static DateTime LastWriteUtc(string dir)
	{
		var latest = Directory.GetLastWriteTimeUtc(dir);
		foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
		{
			var t = File.GetLastWriteTimeUtc(file);
			if (t > latest) latest = t;
		}
		return latest;
	}
}
