using FileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Linq;

namespace FileLiberator.Tests;

/// <summary>
/// What <see cref="DownloadDecryptBook.CleanUpAfterProcessing"/> leaves on disk for each way ProcessAsync can end.
/// </summary>
[TestClass]
[DoNotParallelize]
public class DownloadDecryptCleanupTests
{
	private string root = string.Empty;
	private string decryptDir = string.Empty;
	private string cacheDir = string.Empty;
	private string booksDir = string.Empty;

	[TestInitialize]
	public void Initialize()
	{
		root = Path.Combine(Path.GetTempPath(), $"libation-dd-cleanup-tests-{Guid.NewGuid():N}");
		decryptDir = Directory.CreateDirectory(Path.Combine(root, "DecryptInProgress")).FullName;
		cacheDir = Directory.CreateDirectory(Path.Combine(root, "DownloadsInProgress")).FullName;
		booksDir = Directory.CreateDirectory(Path.Combine(root, "Books")).FullName;
	}

	[TestCleanup]
	public void Cleanup()
	{
		try { Directory.Delete(root, recursive: true); }
		catch (IOException) { }
	}

	private static LongPath Touch(string dir, string name)
	{
		var path = Path.Combine(dir, name);
		File.WriteAllText(path, "x");
		return path;
	}

	private LongPath[] CacheFiles() => [Touch(cacheDir, "B0TEST.aaxc"), Touch(cacheDir, "B0TEST.json"), Touch(cacheDir, "B0TEST.key")];

	[TestMethod]
	public void decrypt_failure_deletes_output_but_keeps_resumable_cache()
	{
		LongPath[] outputs = [Touch(decryptDir, "a.m4b"), Touch(decryptDir, "a.cue")];
		var cache = CacheFiles();

		DownloadDecryptBook.CleanUpAfterProcessing(outputs, cache, audioMovedToBooks: false);

		Assert.AreEqual(0, Directory.GetFiles(decryptDir).Length);
		Assert.IsTrue(cache.All(p => File.Exists(p)), "partials must survive so the download can resume");
	}

	[TestMethod]
	public void move_failing_part_way_deletes_remaining_output()
	{
		// split-by-chapter: the first part made it to Books, the move threw on the second
		var moved = Path.Combine(booksDir, "part1.m4b");
		var part1 = Touch(decryptDir, "p1.m4b");
		File.Move(part1, moved);
		var part2 = Touch(decryptDir, "p2.m4b");
		var cache = CacheFiles();

		DownloadDecryptBook.CleanUpAfterProcessing([part1, part2], cache, audioMovedToBooks: false);

		Assert.IsFalse(File.Exists(part2));
		Assert.IsTrue(File.Exists(moved), "files already in Books are not touched");
		Assert.IsTrue(cache.All(p => File.Exists(p)));
	}

	[TestMethod]
	public void late_exception_after_move_still_deletes_cache_files()
	{
		// Audio already in Books; then e.g. UpdateBookStatusAsync threw.
		var output = Touch(decryptDir, "a.m4b");
		File.Move(output, Path.Combine(booksDir, "a.m4b"));
		var cache = CacheFiles();

		DownloadDecryptBook.CleanUpAfterProcessing([output], cache, audioMovedToBooks: true);

		Assert.IsFalse(cache.Any(p => File.Exists(p)));
		Assert.IsTrue(File.Exists(Path.Combine(booksDir, "a.m4b")));
	}

	[TestMethod]
	public void retain_aax_only_json_remains_and_is_deleted()
	{
		var cache = CacheFiles();
		// RetainAaxFile: .aaxc and .key were moved to Books with the audio
		File.Move(cache[0], Path.Combine(booksDir, "B0TEST.aaxc"));
		File.Move(cache[2], Path.Combine(booksDir, "B0TEST.key"));

		DownloadDecryptBook.CleanUpAfterProcessing([], cache, audioMovedToBooks: true);

		Assert.IsFalse(File.Exists(cache[1]));
		Assert.IsTrue(File.Exists(Path.Combine(booksDir, "B0TEST.aaxc")));
		Assert.IsTrue(File.Exists(Path.Combine(booksDir, "B0TEST.key")));
	}

	[TestMethod]
	public void nothing_to_clean_does_not_throw()
		=> DownloadDecryptBook.CleanUpAfterProcessing([Path.Combine(decryptDir, "gone.m4b")], [], audioMovedToBooks: true);
}
