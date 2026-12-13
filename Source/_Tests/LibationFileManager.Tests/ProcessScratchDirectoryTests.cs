using LibationFileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;

namespace LibationFileManager.Tests;

[TestClass]
public class ProcessScratchDirectoryTests
{
	private string parent = string.Empty;

	// No process can have this id (ids are well below int.MaxValue on every supported OS).
	private const int DeadPid = int.MaxValue;

	[TestInitialize]
	public void Initialize()
		=> parent = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"libation-scratch-tests-{Guid.NewGuid():N}")).FullName;

	[TestCleanup]
	public void Cleanup()
	{
		try { Directory.Delete(parent, recursive: true); }
		catch (IOException) { }
	}

	private string MakeFolder(int pid)
	{
		var dir = Directory.CreateDirectory(Path.Combine(parent, $"{ProcessScratchDirectory.FolderPrefix}{pid}-{Guid.NewGuid():N}")).FullName;
		File.WriteAllText(Path.Combine(dir, "abc.m4b"), "partial decrypt");
		return dir;
	}

	[TestMethod]
	public void create_makes_locked_folder_named_for_this_process()
	{
		using var scratch = ProcessScratchDirectory.Create(parent);

		Assert.IsTrue(Directory.Exists(scratch.FullName));
		StringAssert.StartsWith(Path.GetFileName(scratch.FullName), $"{ProcessScratchDirectory.FolderPrefix}{Environment.ProcessId}-");
		Assert.IsTrue(File.Exists(Path.Combine(scratch.FullName, ProcessScratchDirectory.LockFileName)));
		Assert.IsFalse(ProcessScratchDirectory.IsStale(scratch.FullName));
	}

	[TestMethod]
	public void dispose_deletes_folder_and_contents()
	{
		var scratch = ProcessScratchDirectory.Create(parent);
		File.WriteAllText(Path.Combine(scratch.FullName, "out.m4b"), "x");

		scratch.Dispose();

		Assert.IsFalse(Directory.Exists(scratch.FullName));
	}

	[TestMethod]
	public void sweep_deletes_folder_of_exited_process()
	{
		var stale = MakeFolder(DeadPid);

		var deleted = ProcessScratchDirectory.SweepStale(parent, null, TimeSpan.FromHours(12));

		Assert.AreEqual(1, deleted);
		Assert.IsFalse(Directory.Exists(stale));
	}

	[TestMethod]
	public void sweep_never_touches_folder_of_a_running_process()
	{
		// e.g. the GUI mid-decrypt while LibationCli starts up
		using var live = ProcessScratchDirectory.Create(parent);
		var inFlight = Path.Combine(live.FullName, "in-flight.m4b");
		File.WriteAllText(inFlight, "x");

		ProcessScratchDirectory.SweepStale(parent, excludeDirectory: null, TimeSpan.FromHours(12));

		Assert.IsTrue(File.Exists(inFlight));
	}

	[TestMethod]
	public void held_lock_protects_folder_even_if_pid_looks_dead()
	{
		var dir = MakeFolder(DeadPid);
		using var held = new FileStream(Path.Combine(dir, ProcessScratchDirectory.LockFileName), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);

		ProcessScratchDirectory.SweepStale(parent, null, TimeSpan.FromHours(12));

		Assert.IsTrue(Directory.Exists(dir));
	}

	[TestMethod]
	public void live_pid_protects_folder_without_lock_file()
	{
		// lock files can be unreliable on some network file systems; the pid check still protects
		var dir = MakeFolder(Environment.ProcessId);

		ProcessScratchDirectory.SweepStale(parent, null, TimeSpan.FromHours(12));

		Assert.IsTrue(Directory.Exists(dir));
	}

	[TestMethod]
	public void sweep_skips_excluded_folder_and_unrelated_folders()
	{
		var own = MakeFolder(DeadPid);
		var unrelated = Directory.CreateDirectory(Path.Combine(parent, "something-else")).FullName;

		ProcessScratchDirectory.SweepStale(parent, own, TimeSpan.FromHours(12));

		Assert.IsTrue(Directory.Exists(own));
		Assert.IsTrue(Directory.Exists(unrelated));
	}

	[TestMethod]
	public void loose_legacy_files_are_age_gated()
	{
		var old = Path.Combine(parent, "old-guid.m4b");
		var fresh = Path.Combine(parent, "fresh-guid.m4b");
		File.WriteAllText(old, "x");
		File.WriteAllText(fresh, "x");
		File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));

		ProcessScratchDirectory.SweepStale(parent, null, TimeSpan.FromHours(12));

		Assert.IsFalse(File.Exists(old));
		Assert.IsTrue(File.Exists(fresh), "a recently written loose file may belong to an older Libation still running");
	}

	[TestMethod]
	public void missing_parent_is_not_an_error()
		=> Assert.AreEqual(0, ProcessScratchDirectory.SweepStale(Path.Combine(parent, "nope"), null, TimeSpan.Zero));
}
