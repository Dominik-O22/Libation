using DataLayer;
using LibationFileManager;

namespace LibationUiBase.Tests;

[TestClass]
public class StartupTempCleanupTests
{
	private static LibraryBook LibraryBook(string asin, LiberatedStatus bookStatus, bool isDeleted = false)
	{
		var contributor = Contributor.GetEmpty();
		var book = new Book(new AudibleProductId(asin), asin, null, null, 1, ContentType.Product, [contributor], [contributor], "us");
		book.UserDefinedItem.BookStatus = bookStatus;
		return new LibraryBook(book, new DateTime(2026, 8, 10), "account") { IsDeleted = isDeleted };
	}

	[TestMethod]
	public void classifier_maps_library_state_to_partial_owner()
	{
		var classify = StartupTempCleanup.CreateClassifier(
		[
			LibraryBook("B000000001", LiberatedStatus.Liberated),
			LibraryBook("B000000002", LiberatedStatus.NotLiberated),
			LibraryBook("B000000003", LiberatedStatus.Error),
			LibraryBook("B000000004", LiberatedStatus.Liberated, isDeleted: true),
		]);

		Assert.AreEqual(PartialDownloadOwner.Liberated, classify("B000000001"));
		Assert.AreEqual(PartialDownloadOwner.Liberated, classify("b000000001"), "file names may differ in case");
		Assert.AreEqual(PartialDownloadOwner.Pending, classify("B000000002"));
		Assert.AreEqual(PartialDownloadOwner.Pending, classify("B000000003"), "an errored book may still be retried");
		Assert.AreEqual(PartialDownloadOwner.NotInLibrary, classify("B000000004"), "trashed");
		Assert.AreEqual(PartialDownloadOwner.NotInLibrary, classify("B0UNKNOWN0"));
	}

	[TestMethod]
	public void empty_library_never_sweeps()
		=> Assert.AreEqual(0, StartupTempCleanup.SweepPartialDownloads([]));
}
