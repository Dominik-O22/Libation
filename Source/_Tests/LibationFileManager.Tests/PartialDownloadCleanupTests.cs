using LibationFileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LibationFileManager.Tests;

[TestClass]
public class PartialDownloadCleanupTests
{
	private string dir = string.Empty;
	private static readonly DateTime Now = DateTime.UtcNow;

	[TestInitialize]
	public void Initialize()
		=> dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"libation-partials-tests-{Guid.NewGuid():N}")).FullName;

	[TestCleanup]
	public void Cleanup()
	{
		try { Directory.Delete(dir, recursive: true); }
		catch (IOException) { }
	}

	private string[] Partials(string productId, TimeSpan age)
	{
		var files = new[] { ".aaxc", ".json", ".key" }.Select(ext => Path.Combine(dir, productId + ext)).ToArray();
		foreach (var f in files)
		{
			File.WriteAllText(f, "x");
			File.SetLastWriteTimeUtc(f, Now - age);
		}
		return files;
	}

	private static readonly Dictionary<string, PartialDownloadOwner> Owners = new()
	{
		["PENDING01"] = PartialDownloadOwner.Pending,
		["LIBERATED"] = PartialDownloadOwner.Liberated,
	};
	private static PartialDownloadOwner Classify(string id) => Owners.TryGetValue(id, out var o) ? o : PartialDownloadOwner.NotInLibrary;

	private List<string> Find() => PartialDownloadCleanup.FindRemovable(dir, Classify, Now, TimeSpan.FromDays(1), TimeSpan.FromDays(30));

	[TestMethod]
	public void pending_partials_are_never_removed()
	{
		Partials("PENDING01", TimeSpan.FromDays(365));
		Assert.AreEqual(0, Find().Count);
	}

	[TestMethod]
	public void liberated_partials_removed_after_min_age()
	{
		var old = Partials("LIBERATED", TimeSpan.FromDays(2));
		CollectionAssert.AreEquivalent(old, Find());
	}

	[TestMethod]
	public void recently_touched_liberated_partials_are_kept()
	{
		// might be an in-flight re-download of a book that was liberated when the library was loaded
		Partials("LIBERATED", TimeSpan.FromMinutes(10));
		Assert.AreEqual(0, Find().Count);
	}

	[TestMethod]
	public void one_recent_file_protects_the_whole_group()
	{
		var files = Partials("LIBERATED", TimeSpan.FromDays(2));
		File.SetLastWriteTimeUtc(files[0], Now); // .aaxc still being written
		Assert.AreEqual(0, Find().Count);
	}

	[TestMethod]
	public void books_not_in_library_use_the_longer_age()
	{
		Partials("GONE00001", TimeSpan.FromDays(10));
		var old = Partials("GONE00002", TimeSpan.FromDays(31));
		CollectionAssert.AreEquivalent(old, Find());
	}

	[TestMethod]
	public void sweep_deletes_removable_files()
	{
		Partials("LIBERATED", TimeSpan.FromDays(2));
		var keep = Partials("PENDING01", TimeSpan.FromDays(2));

		var deleted = PartialDownloadCleanup.Sweep(dir, Classify);

		Assert.AreEqual(3, deleted);
		CollectionAssert.AreEquivalent(keep, Directory.GetFiles(dir));
	}

	[TestMethod]
	public void subdirectories_are_left_alone()
	{
		var sub = Directory.CreateDirectory(Path.Combine(dir, "LIBERATED")).FullName;
		File.WriteAllText(Path.Combine(sub, "LIBERATED.aaxc"), "x");
		File.SetLastWriteTimeUtc(Path.Combine(sub, "LIBERATED.aaxc"), Now.AddDays(-5));
		Assert.AreEqual(0, Find().Count);
	}

	[TestMethod]
	public void missing_directory_is_not_an_error()
	{
		Assert.AreEqual(0, PartialDownloadCleanup.Sweep(Path.Combine(dir, "nope"), Classify));
		Assert.AreEqual(0, PartialDownloadCleanup.Sweep(null, Classify));
	}
}
