using DataLayer;
using LibationFileManager;
using LibationSearchEngine;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ApplicationServices;

/// <summary>
/// A temporary search engine created in InProgress/TempSearchEngine.
/// Used for Trash Bin searches to avoid interfering with the main search engine.
/// <para>
/// Each instance indexes into its own subfolder and deletes it when disposed. All instances used to share one
/// folder whose path was fixed the first time the type was touched (so it ignored later InProgress changes),
/// and the index was never removed.
/// </para>
/// </summary>
public class TempSearchEngine : ISearchEngine, IDisposable
{
	/// <summary>The folder holding every instance's index, under the current InProgress setting.</summary>
	public static string RootPath => Path.Combine(Configuration.Instance.InProgress, nameof(TempSearchEngine));

	/// <summary>This instance's index folder.</summary>
	public string SearchEnginePath { get; }
	private SearchEngine SearchEngine { get; }

	public TempSearchEngine() : this(RootPath) { }

	public TempSearchEngine(string rootDirectory)
	{
		SearchEnginePath = Path.Combine(rootDirectory, Guid.NewGuid().ToString("N"));
		SearchEngine = new SearchEngine(SearchEnginePath);
	}

	public bool ReindexSearchEngine(IEnumerable<LibraryBook> books)
	{
		try
		{
			SearchEngine.CreateNewIndex(books, overwrite: true);
			return true;
		}
		catch
		{
			return false;
		}
	}
	public SearchResultSet? GetSearchResultSet(string? searchString)
	{
		if (string.IsNullOrEmpty(searchString))
			return null;

		try
		{
			return SearchEngine.Search(searchString);
		}
		catch
		{
			return null;
		}
	}

	/// <summary>Deletes this instance's index. Best-effort.</summary>
	public void Dispose()
	{
		var removed = false;
		try
		{
			if (Directory.Exists(SearchEnginePath))
			{
				Directory.Delete(SearchEnginePath, recursive: true);
				removed = true;
			}
		}
		catch (Exception ex)
		{
			Serilog.Log.Logger.Debug(ex, "Could not delete temporary search index {Path}", SearchEnginePath);
		}
		if (removed)
			try { Serilog.Log.Logger.Information("Removed temporary search index {Folder}", SearchEnginePath); } catch { }
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Deletes index folders, and files of the old shared index directly in the root, that have not been written
	/// to for at least <paramref name="minAge"/> - left by a crash, or by Libation versions that never cleaned up.
	/// Never throws.
	/// </summary>
	/// <returns>The number of folders and files deleted.</returns>
	public static int SweepStale(TimeSpan minAge, string? rootDirectory = null)
	{
		int deleted = 0;
		try
		{
			var root = rootDirectory ?? RootPath;
			if (!Directory.Exists(root))
				return 0;
			var cutoff = DateTime.UtcNow - minAge;

			foreach (var dir in Directory.EnumerateDirectories(root).ToArray())
			{
				try
				{
					var lastWrite = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
						.Select(f => File.GetLastWriteTimeUtc(f))
						.DefaultIfEmpty(Directory.GetLastWriteTimeUtc(dir))
						.Max();
					if (lastWrite > cutoff)
						continue;
					Directory.Delete(dir, recursive: true);
					deleted++;
				}
				catch (Exception ex)
				{
					Serilog.Log.Logger.Debug(ex, "Could not delete stale search index {Path}", dir);
				}
			}

			foreach (var file in Directory.EnumerateFiles(root).ToArray())
			{
				try
				{
					if (File.GetLastWriteTimeUtc(file) > cutoff)
						continue;
					File.Delete(file);
					deleted++;
				}
				catch (Exception ex)
				{
					Serilog.Log.Logger.Debug(ex, "Could not delete stale search index file {Path}", file);
				}
			}
		}
		catch (Exception ex)
		{
			Serilog.Log.Logger.Warning(ex, "Error sweeping stale temporary search indexes");
		}
		return deleted;
	}
}
