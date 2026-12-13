using LibationFileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;

namespace LibationFileManager.Tests;

[TestClass]
public class UpgradeTempFilesTests
{
	private string tempRoot = string.Empty;

	[TestInitialize]
	public void Initialize()
		=> tempRoot = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"libation-upgrade-tests-{Guid.NewGuid():N}")).FullName;

	[TestCleanup]
	public void Cleanup()
	{
		try { Directory.Delete(tempRoot, recursive: true); }
		catch (IOException) { }
	}

	private string MakeStaging(TimeSpan age)
	{
		var dir = Directory.CreateDirectory(Path.Combine(tempRoot, UpgradeTempFiles.StagingPrefix + Guid.NewGuid().ToString("N")[..8])).FullName;
		var zip = Path.Combine(dir, "Libation.13.0.0-windows-chardonnay.zip");
		File.WriteAllText(zip, "zip");
		var when = DateTime.UtcNow - age;
		File.SetLastWriteTimeUtc(zip, when);
		Directory.SetLastWriteTimeUtc(dir, when);
		return dir;
	}

	[TestMethod]
	public void sweep_deletes_only_old_staging_folders()
	{
		var old = MakeStaging(TimeSpan.FromDays(10));
		var fresh = MakeStaging(TimeSpan.FromMinutes(5));
		var unrelated = Directory.CreateDirectory(Path.Combine(tempRoot, "SomethingElse")).FullName;
		Directory.SetLastWriteTimeUtc(unrelated, DateTime.UtcNow.AddDays(-30));

		var deleted = UpgradeTempFiles.SweepStale(UpgradeTempFiles.DefaultStaleAge, tempRoot);

		Assert.AreEqual(1, deleted);
		Assert.IsFalse(Directory.Exists(old));
		Assert.IsTrue(Directory.Exists(fresh), "may be a download in progress");
		Assert.IsTrue(Directory.Exists(unrelated));
	}

	[TestMethod]
	public void sweep_deletes_old_legacy_zip_extractor()
	{
		var exe = Path.Combine(tempRoot, UpgradeTempFiles.LegacyZipExtractorName);
		File.WriteAllText(exe, "MZ");
		File.SetLastWriteTimeUtc(exe, DateTime.UtcNow.AddDays(-8));

		UpgradeTempFiles.SweepStale(UpgradeTempFiles.DefaultStaleAge, tempRoot);

		Assert.IsFalse(File.Exists(exe));
	}

	[TestMethod]
	public void delete_for_bundle_removes_its_staging_folder()
	{
		var dir = MakeStaging(TimeSpan.Zero);

		Assert.IsTrue(UpgradeTempFiles.TryDeleteStagingDirectoryFor(Path.Combine(dir, "x.zip"), tempRoot));
		Assert.IsFalse(Directory.Exists(dir));
	}

	[TestMethod]
	public void delete_for_bundle_outside_a_staging_folder_does_nothing()
	{
		// e.g. MockUpgrader's bundle, or a user-supplied path
		var userDir = Directory.CreateDirectory(Path.Combine(tempRoot, "Downloads")).FullName;
		var bundle = Path.Combine(userDir, "Libation.zip");
		File.WriteAllText(bundle, "zip");

		Assert.IsFalse(UpgradeTempFiles.TryDeleteStagingDirectoryFor(bundle, tempRoot));
		Assert.IsTrue(File.Exists(bundle));
		Assert.IsFalse(UpgradeTempFiles.TryDeleteStagingDirectoryFor(null, tempRoot));
	}

	[TestMethod]
	public void staging_folder_must_sit_directly_in_temp_root()
	{
		var nested = Path.Combine(tempRoot, "sub", UpgradeTempFiles.StagingPrefix + "abc");
		Assert.IsFalse(UpgradeTempFiles.IsStagingDirectory(nested, tempRoot));
		Assert.IsTrue(UpgradeTempFiles.IsStagingDirectory(Path.Combine(tempRoot, UpgradeTempFiles.StagingPrefix + "abc"), tempRoot));
	}
}
