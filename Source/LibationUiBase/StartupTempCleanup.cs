using DataLayer;
using LibationFileManager;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace LibationUiBase;

/// <summary>
/// Best-effort removal of temporary files earlier runs left behind. Started by the GUI once it owns the
/// single-instance lock, on a background thread so it never delays startup. Every step is age-gated or
/// ownership-checked so it cannot disturb a LibationCli run or another Libation install working at the same time.
/// </summary>
public static class StartupTempCleanup
{
	public static Task RunInBackground(Task<List<LibraryBook>>? libraryTask)
		=> Task.Run(async () =>
		{
			Run("stale upgrade files", () => UpgradeTempFiles.SweepStale(UpgradeTempFiles.DefaultStaleAge));
			Run("stale trash-bin search indexes", () => ApplicationServices.TempSearchEngine.SweepStale(TimeSpan.FromDays(1)));

			if (libraryTask is not null)
			{
				List<LibraryBook> library;
				try { library = await libraryTask; }
				catch { return; } // the library load reports its own failure

				Run("stale partial downloads", () => SweepPartialDownloads(library));
			}
		});

	internal static int SweepPartialDownloads(IReadOnlyCollection<LibraryBook> library)
	{
		// An empty library more likely means it failed to load than that every partial is an orphan.
		if (library.Count == 0)
			return 0;

		var classify = CreateClassifier(library);
		return PartialDownloadCleanup.Sweep(AudibleFileStorage.DownloadsInProgressDirectory, classify);
	}

	internal static Func<string, PartialDownloadOwner> CreateClassifier(IEnumerable<LibraryBook> library)
	{
		var status = new Dictionary<string, LiberatedStatus>(StringComparer.OrdinalIgnoreCase);
		foreach (var lb in library.Where(lb => !lb.IsDeleted && lb.Book?.AudibleProductId is not null))
			status[lb.Book.AudibleProductId] = lb.Book.UserDefinedItem.BookStatus;

		return productId
			=> !status.TryGetValue(productId, out var s) ? PartialDownloadOwner.NotInLibrary
			: s is LiberatedStatus.Liberated ? PartialDownloadOwner.Liberated
			: PartialDownloadOwner.Pending;
	}

	private static void Run(string description, Func<int> step)
	{
		try
		{
			var count = step();
			if (count > 0)
				Serilog.Log.Logger.Information("Startup cleanup removed {Count} {Description}", count, description);
		}
		catch (Exception ex)
		{
			Serilog.Log.Logger.Warning(ex, "Startup cleanup of {Description} failed", description);
		}
	}
}
