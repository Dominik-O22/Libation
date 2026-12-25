using AaxDecrypter;
using Dinah.Core;
using FileManager;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LibationFileManager;

public abstract class AudibleFileStorage
{
	protected abstract LongPath? GetFilePathCustom(string productId);
	protected abstract List<LongPath> GetFilePathsCustom(string productId);

	#region static

	/*
	 * Operations like LibraryCommands.GetCounts() hit the file system hard.
	 * Since failing to create a directory and exception handling is expensive,
	 * only retry creating InProgress subdirectories every RetryInProgressInterval.
	 */
	private static DateTime lastInProgressFail;
	private static readonly TimeSpan RetryInProgressInterval = TimeSpan.FromSeconds(2);

	private static DirectoryInfo? CreateInProgressDirectory(string subDirectory)
	{
		try
		{
			if ((DateTime.UtcNow - lastInProgressFail) < RetryInProgressInterval)
				return null;

			var parent = new DirectoryInfo(Configuration.Instance.InProgress);
			var dir = parent.CreateSubdirectoryEx(subDirectory);

			// On Unix, lock down the parent and the subdir to the current user (0700).
			// Prevents other local users from reading partial downloads / decrypted artifacts
			// when InProgress lives on a world-traversable filesystem like /tmp.
			TrySetOwnerOnlyMode(parent.FullName);
			TrySetOwnerOnlyMode(dir.FullName);

			return dir;
		}
		catch (Exception ex)
		{
			Serilog.Log.Error(ex, "Error creating subdirectory in {InProgress}", Configuration.Instance.InProgress);
			lastInProgressFail = DateTime.UtcNow;
			return null;
		}
	}

	private static void TrySetOwnerOnlyMode(string path)
	{
		if (OperatingSystem.IsWindows())
			return;
		try
		{
			File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
		catch
		{
			// best-effort. user may have intentionally set their own perms, or the FS may not support it.
		}
	}

	public static LongPath? DownloadsInProgressDirectory => CreateInProgressDirectory("DownloadsInProgress")?.FullName;

	/// <summary>
	/// This process's own scratch folder inside InProgress/DecryptInProgress. Decrypt output is disposable, but
	/// several Libation processes (the GUI and any number of LibationCli runs) may decrypt at once, so each gets
	/// its own folder and only folders whose owning process is gone are ever swept. See <see cref="ProcessScratchDirectory"/>.
	/// </summary>
	public static LongPath? DecryptInProgressDirectory => GetDecryptScratchDirectory()?.FullName;

	/// <summary>Loose files directly in DecryptInProgress come from older Libation versions. Only remove ones nobody has written to for this long.</summary>
	private static readonly TimeSpan LooseDecryptFileMinAge = TimeSpan.FromHours(12);
	private static readonly Lock decryptScratchLocker = new();
	private static ProcessScratchDirectory? decryptScratch;
	// Folders from an earlier InProgress setting. Not deleted while running in case a decrypt is still writing
	// there; released at process exit (or swept by the next Libation to start).
	private static readonly List<ProcessScratchDirectory> retiredDecryptScratch = [];
	private static bool exitHookRegistered;

	private static ProcessScratchDirectory? GetDecryptScratchDirectory()
	{
		if (CreateInProgressDirectory("DecryptInProgress") is not DirectoryInfo parent)
			return null;

		lock (decryptScratchLocker)
		{
			if (decryptScratch is not null
				&& string.Equals(decryptScratch.ParentDirectory, Path.GetFullPath(parent.FullName), StringComparison.OrdinalIgnoreCase)
				&& Directory.Exists(decryptScratch.FullName))
				return decryptScratch;

			ProcessScratchDirectory created;
			try
			{
				created = ProcessScratchDirectory.Create(parent.FullName);
				TrySetOwnerOnlyMode(created.FullName);
			}
			catch (Exception ex)
			{
				try { Serilog.Log.Error(ex, "Error creating scratch folder in {DecryptInProgress}", parent.FullName); } catch { }
				lastInProgressFail = DateTime.UtcNow;
				return null;
			}

			if (decryptScratch is not null)
				retiredDecryptScratch.Add(decryptScratch);
			decryptScratch = created;

			if (!exitHookRegistered)
			{
				exitHookRegistered = true;
				AppDomain.CurrentDomain.ProcessExit += (_, _) => ReleaseDecryptScratchDirectories();
			}

			// Clean up after earlier Libation processes that have exited. This runs on the first successful
			// creation rather than in a static constructor, so a transient failure to create InProgress at startup
			// no longer disables the cleanup for the rest of the process.
			ProcessScratchDirectory.SweepStale(parent.FullName, created.FullName, LooseDecryptFileMinAge);

			return created;
		}
	}

	// internal so tests that point InProgress at a temp folder can release the held .owner.lock before deleting it
	internal static void ReleaseDecryptScratchDirectories()
	{
		lock (decryptScratchLocker)
		{
			foreach (var dir in retiredDecryptScratch)
				dir.Dispose();
			retiredDecryptScratch.Clear();
			decryptScratch?.Dispose();
			decryptScratch = null;
		}
	}

	private static AaxcFileStorage AAXC { get; } = new AaxcFileStorage();
	public static bool AaxcExists(string productId) => AAXC.Exists(productId);

	public static AudioFileStorage Audio { get; } = new AudioFileStorage();

	public static SupplementFileStorage Supplement { get; } = new SupplementFileStorage();

	/// <summary>
	/// The fully-qualified Books durectory path if the directory exists, otherwise null.
	/// </summary>
	public static LongPath? BooksDirectory
	{
		get
		{
			if (string.IsNullOrWhiteSpace(Configuration.Instance.Books))
				return null;
			try
			{
				return Directory.CreateDirectory(Configuration.Instance.Books)?.FullName;
			}
			catch (Exception ex)
			{
				Serilog.Log.Error(ex, "Error creating Books directory: {BooksDirectory}", Configuration.Instance.Books);
				return null;
			}
		}
	}
	#endregion

	#region instance
	private FileType[] Types { get; }
	private string regexTemplate { get; }

	protected AudibleFileStorage(params FileType[] fileTypes)
	{
		Types = fileTypes;

		var extAggr = Types.SelectMany(t => FileTypes.GetExtensions(t)).Aggregate((a, b) => $"{a}|{b}");
		regexTemplate = $@"{{0}}.*?\.({extAggr})$";
	}

	protected LongPath? GetFilePath(string productId)
	{
		// primary lookup
		var cachedFile = Types.Select(t => FilePathCache.GetFirstPath(productId, t)).FirstOrDefault(p => p is not null);
		if (cachedFile is not null && File.Exists(cachedFile))
			return cachedFile;

		// secondary lookup attempt
		var firstOrNull = GetFilePathCustom(productId);
		if (firstOrNull is not null)
			FilePathCache.Insert(productId, firstOrNull);

		return firstOrNull;
	}

	public List<LongPath> GetPaths(string productId)
		=> GetFilePathsCustom(productId);

	protected Regex GetBookSearchRegex(string productId)
	{
		var pattern = string.Format(regexTemplate, productId);
		return new Regex(pattern, RegexOptions.IgnoreCase);
	}
	#endregion
}

internal class AaxcFileStorage : AudibleFileStorage
{
	internal AaxcFileStorage() : base(FileType.AAXC) { }

	protected override LongPath? GetFilePathCustom(string productId)
		=> GetFilePathsCustom(productId).FirstOrDefault();

	//GetFilePathsCustom gets called for every book during LibraryCommands.GetCounts().
	//Cache the results for a short time to avoid excessive file system hits.
	private DateTime lastDlInProgressEnumeration;
	private static readonly TimeSpan dlInProgressCacheTime = TimeSpan.FromSeconds(10);
	private LongPath[]? dlInProgressFilesCache;
	private Lock dlInProgressLocker { get; } = new();

	protected override List<LongPath> GetFilePathsCustom(string productId)
	{
		LongPath[] files;
		lock (dlInProgressLocker)
		{
			if (DateTime.UtcNow - lastDlInProgressEnumeration > dlInProgressCacheTime)
				dlInProgressFilesCache = null;

			if (dlInProgressFilesCache is null)
			{
				// Creates the folder and sets its permissions, so only ask when it is about to be listed
				if (DownloadsInProgressDirectory is not LongPath dlFolder)
					return [];

				dlInProgressFilesCache
					= FileUtility
					.SaferEnumerateFiles(dlFolder, "*.*", SearchOption.AllDirectories)
					.ToArray();

				lastDlInProgressEnumeration = DateTime.UtcNow;
			}

			files = dlInProgressFilesCache;
		}

		if (files.Length == 0)
			return [];

		var regex = GetBookSearchRegex(productId);
		return files.Where(s => regex.IsMatch(s)).ToList();
	}

	public bool Exists(string productId) => GetFilePath(productId) is not null;
}

public class AudioFileStorage : AudibleFileStorage
{
	internal AudioFileStorage() : base(FileType.Audio)
		=> BookDirectoryFiles ??= newBookDirectoryFiles();

	private static BackgroundFileSystem? BookDirectoryFiles { get; set; }
	private static Lock bookDirectoryFilesLocker { get; } = new();
	private static EnumerationOptions enumerationOptions { get; } = new()
	{
		RecurseSubdirectories = true,
		IgnoreInaccessible = true,
		AttributesToSkip = FileAttributes.Hidden,
	};

	protected override LongPath? GetFilePathCustom(string productId)
		=> GetFilePathsCustom(productId).FirstOrDefault();

	private static BackgroundFileSystem? newBookDirectoryFiles()
	{
		try
		{
			return BooksDirectory is LongPath books
				? new BackgroundFileSystem(books, "*.*", SearchOption.AllDirectories)
				: null;
		}
		// The first call here comes from the static initializer of AudibleFileStorage, by way of the Audio
		// field. The runtime caches a failed initializer and rethrows it at every later reader of the type, so
		// one unreadable Books directory would cost the process every path that touches BooksDirectory - down
		// to the startup logging, which is where a failing USB drive turned into a crash on launch that
		// outlasted the drive itself. See issue #1984. Files are still found without this cache, through
		// FilePathCache and direct existence checks.
		catch (Exception ex)
		{
			try { Serilog.Log.Error(ex, "Could not build the Books directory file cache. Book files will be located without it."); }
			catch { }
			return null;
		}
	}

	protected override List<LongPath> GetFilePathsCustom(string productId)
	{
		var diskFiles = FindBookDirectoryFiles(GetBookSearchRegex(productId));

		//Find all extant files matching the productId
		//using both the file system and the file path cache
		return
			FilePathCache
			.GetFiles(productId)
			.Where(c => c.fileType == FileType.Audio && File.Exists(c.path))
			.Select(c => c.path)
			.Union(diskFiles)
			.ToList();
	}

	/// <summary>
	/// Files anywhere in the Books directory whose path matches <paramref name="regex"/>, from the listing of
	/// it kept here. Shared with <see cref="SupplementFileStorage"/> so that finding a book's PDF costs no
	/// second walk of the library.
	/// </summary>
	internal List<LongPath> FindBookDirectoryFiles(Regex regex)
	{
		ValidateBookDirectoryFiles();
		return BookDirectoryFiles?.FindFiles(regex) ?? [];
	}

	public void Refresh()
	{
		ValidateBookDirectoryFiles();
		BookDirectoryFiles?.RefreshFiles();
	}

	private void ValidateBookDirectoryFiles()
	{
		lock (bookDirectoryFilesLocker)
		{
			if (BooksDirectory != BookDirectoryFiles?.RootDirectory)
			{
				//Will happen if the user changed the Books directory
				//or if BackgroundFileSystem errored out.
				BookDirectoryFiles?.Dispose();
				BookDirectoryFiles = newBookDirectoryFiles();
			}
		}
	}


	public LongPath? GetPath(string productId) => GetFilePath(productId);

	public static async IAsyncEnumerable<FilePathCache.CacheEntry> FindAudiobooksAsync(LongPath searchDirectory, [EnumeratorCancellation] CancellationToken cancellationToken)
	{
		ArgumentValidator.EnsureNotNull(searchDirectory, nameof(searchDirectory));

		foreach (LongPath path in Directory.EnumerateFiles(searchDirectory, "*.*", enumerationOptions))
		{
			if (cancellationToken.IsCancellationRequested)
				yield break;

			if (getFormatByExtension(path) is not OutputFormat format)
				continue;

			FilePathCache.CacheEntry? audioFile = default;

			try
			{
				if (format is OutputFormat.M4b)
				{
					var tags = await Task.Run(() => Mpeg4Lib.MetadataItems.FromFile(path));

					if (tags?.Asin is not null)
						audioFile = new FilePathCache.CacheEntry(tags.Asin, FileType.Audio, path);
				}
				else
				{
					using var fileStream = File.OpenRead(path);
					var id3 = await Task.Run(() => Mpeg4Lib.ID3.Id3Tag.Create(fileStream));

					var asin = id3?.Children
						.OfType<Mpeg4Lib.ID3.TXXXFrame>()
						.FirstOrDefault(f => f.FieldName == "AUDIBLE_ASIN")
						?.FieldValue;

					if (!string.IsNullOrWhiteSpace(asin))
						audioFile = new FilePathCache.CacheEntry(asin, FileType.Audio, path);
				}
			}
			catch (Exception ex)
			{
				Serilog.Log.Error(ex, "Error checking for asin in {file}", path);
			}
			finally
			{
				GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
			}

			if (audioFile is not null)
				yield return audioFile;
		}

		static OutputFormat? getFormatByExtension(string path)
		{
			var ext = Path.GetExtension(path).ToLower();

			return ext == ".mp3" ? OutputFormat.Mp3
				: ext == ".m4b" ? OutputFormat.M4b
				: null;
		}
	}
}

/// <summary>
/// A book's supplement: the PDF, or occasionally an archive, that the PDF download saves in the book's folder.
/// Found the way its audio is, by the product id appearing in its path.
/// </summary>
public class SupplementFileStorage : AudibleFileStorage
{
	internal SupplementFileStorage() : base(FileType.PDF, FileType.Zip) { }

	protected override LongPath? GetFilePathCustom(string productId)
		=> GetFilePathsCustom(productId).FirstOrDefault();

	protected override List<LongPath> GetFilePathsCustom(string productId)
		=> Audio.FindBookDirectoryFiles(GetBookSearchRegex(productId));

	public LongPath? GetPath(string productId) => GetFilePath(productId);
}
