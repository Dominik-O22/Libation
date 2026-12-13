using ApplicationServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;

namespace ApplicationServices.Tests;

[TestClass]
public class TempSearchEngineCleanupTests
{
	private string root = string.Empty;

	[TestInitialize]
	public void Initialize()
		=> root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"libation-tempsearch-tests-{Guid.NewGuid():N}")).FullName;

	[TestCleanup]
	public void Cleanup()
	{
		try { Directory.Delete(root, recursive: true); }
		catch (IOException) { }
	}

	[TestMethod]
	public void each_instance_gets_its_own_folder_and_dispose_deletes_it()
	{
		var a = new TempSearchEngine(root);
		using var b = new TempSearchEngine(root);
		Assert.AreNotEqual(a.SearchEnginePath, b.SearchEnginePath);

		Directory.CreateDirectory(a.SearchEnginePath);
		File.WriteAllText(Path.Combine(a.SearchEnginePath, "segments_1"), "x");

		a.Dispose();

		Assert.IsFalse(Directory.Exists(a.SearchEnginePath));
	}

	[TestMethod]
	public void sweep_removes_old_indexes_and_legacy_files_only()
	{
		var oldDir = Directory.CreateDirectory(Path.Combine(root, "old")).FullName;
		var oldFile = Path.Combine(oldDir, "segments_1");
		File.WriteAllText(oldFile, "x");
		File.SetLastWriteTimeUtc(oldFile, DateTime.UtcNow.AddDays(-3));
		Directory.SetLastWriteTimeUtc(oldDir, DateTime.UtcNow.AddDays(-3));

		var liveDir = Directory.CreateDirectory(Path.Combine(root, "live")).FullName;
		File.WriteAllText(Path.Combine(liveDir, "segments_1"), "x");

		var legacy = Path.Combine(root, "_0.cfs");
		File.WriteAllText(legacy, "x");
		File.SetLastWriteTimeUtc(legacy, DateTime.UtcNow.AddDays(-3));

		var deleted = TempSearchEngine.SweepStale(TimeSpan.FromDays(1), root);

		Assert.AreEqual(2, deleted);
		Assert.IsFalse(Directory.Exists(oldDir));
		Assert.IsFalse(File.Exists(legacy));
		Assert.IsTrue(Directory.Exists(liveDir), "an open trash bin dialog may be using it");
	}

	[TestMethod]
	public void sweep_of_missing_root_is_not_an_error()
		=> Assert.AreEqual(0, TempSearchEngine.SweepStale(TimeSpan.Zero, Path.Combine(root, "nope")));
}
