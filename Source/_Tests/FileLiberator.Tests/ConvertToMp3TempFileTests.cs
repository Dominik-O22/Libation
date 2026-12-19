using FileManager;
using LibationFileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace FileLiberator.Tests;

/// <summary>
/// The MP3 conversion writes a full-size scratch file. It used to come from Path.GetTempFileName() and was only
/// removed on cancellation, so any conversion error left the whole file behind in the system temp folder.
/// </summary>
[TestClass]
[DoNotParallelize]
public class ConvertToMp3TempFileTests
{
	private string scratchDir = string.Empty;
	private string booksDir = string.Empty;

	[TestInitialize]
	public void Initialize()
	{
		var root = Path.Combine(Path.GetTempPath(), $"libation-mp3-temp-tests-{Guid.NewGuid():N}");
		scratchDir = Directory.CreateDirectory(Path.Combine(root, "DecryptInProgress")).FullName;
		booksDir = Directory.CreateDirectory(Path.Combine(root, "Books")).FullName;
	}

	[TestCleanup]
	public void Cleanup()
	{
		try { Directory.Delete(Path.GetDirectoryName(scratchDir)!, recursive: true); }
		catch (IOException) { }
	}

	private string[] ScratchFiles() => Directory.GetFiles(scratchDir);

	[TestMethod]
	public async Task success_moves_file_and_leaves_no_scratch_file()
	{
		var dest = Path.Combine(booksDir, "book.mp3");
		string? seenTemp = null;

		var final = await ConvertToMp3.WriteToTempThenMoveAsync(
			scratchDir,
			s => s.WriteAsync(new byte[] { 1, 2, 3 }).AsTask(),
			temp => { seenTemp = temp; File.Move(temp, dest); return dest; },
			CancellationToken.None);

		// LongPath adds the \\?\ prefix on Windows
		Assert.AreEqual(dest, final.PathWithoutPrefix);
		Assert.IsNotNull(seenTemp);
		LongPath seenDir = Path.GetDirectoryName(seenTemp)!;
		Assert.AreEqual(scratchDir, seenDir.PathWithoutPrefix, "scratch file must live in the configured DecryptInProgress folder, not system temp");
		Assert.AreEqual(3, new FileInfo(dest).Length);
		Assert.AreEqual(0, ScratchFiles().Length);
	}

	[TestMethod]
	public async Task conversion_error_deletes_scratch_file()
	{
		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => ConvertToMp3.WriteToTempThenMoveAsync(
			scratchDir,
			async s => { await s.WriteAsync(new byte[1024]); throw new InvalidOperationException("encoder blew up"); },
			_ => throw new AssertFailedException("must not move a failed conversion"),
			CancellationToken.None));

		Assert.AreEqual(0, ScratchFiles().Length);
	}

	[TestMethod]
	public async Task cancellation_deletes_scratch_file_and_does_not_move()
	{
		using var cts = new CancellationTokenSource();
		await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => ConvertToMp3.WriteToTempThenMoveAsync(
			scratchDir,
			async s => { await s.WriteAsync(new byte[16]); cts.Cancel(); },
			_ => throw new AssertFailedException("must not move a cancelled conversion"),
			cts.Token));

		Assert.AreEqual(0, ScratchFiles().Length);
	}

	[TestMethod]
	public async Task failed_move_deletes_scratch_file()
	{
		await Assert.ThrowsExactlyAsync<IOException>(() => ConvertToMp3.WriteToTempThenMoveAsync(
			scratchDir,
			s => s.WriteAsync(new byte[16]).AsTask(),
			_ => throw new IOException("destination unavailable"),
			CancellationToken.None));

		Assert.AreEqual(0, ScratchFiles().Length);
	}

	[TestMethod]
	public async Task missing_scratch_directory_throws_before_writing()
	{
		var wrote = false;
		await Assert.ThrowsExactlyAsync<DirectoryNotFoundException>(() => ConvertToMp3.WriteToTempThenMoveAsync(
			null,
			s => { wrote = true; return Task.CompletedTask; },
			p => p,
			CancellationToken.None));
		Assert.IsFalse(wrote);
	}
}
