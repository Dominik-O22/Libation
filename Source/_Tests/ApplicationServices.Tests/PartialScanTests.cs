using AudibleApi;
using AudibleApi.Common;
using AudibleUtilities;
using DataLayer;
using DtoImporterService;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace ApplicationServices.Tests;

/// <summary>
/// A scan where one marketplace can't be read. Reported in issue #2197: 298 uk books were found and then
/// discarded because the account's us marketplace refused the request.
/// </summary>
[TestClass]
public class PartialScanTests
{
	private const string AccountId = "me@example.com";
	private const string MissingBook = "B0MISSING1";

	private string dbPath = null!;

	[TestInitialize]
	public void CreateDatabase()
	{
		dbPath = Path.Combine(Path.GetTempPath(), $"PartialScanTests-{Guid.NewGuid():N}.db");
		using var context = OpenDatabase();
		LibationContextFactory.ApplyMigrations(context, dbPath);
	}

	[TestCleanup]
	public void DeleteDatabase() => File.Delete(dbPath);

	private LibationContext OpenDatabase() => LibationContextFactory.CreateSqlite($"Data Source={dbPath};Pooling=False");

	private static ImportItem Scanned(string asin, string locale = "uk", DateTimeOffset? issueDate = null)
		=> new(new Item { Asin = asin, Title = asin, ContentType = "Product", IssueDate = issueDate }, AccountId, locale);

	private void Import(IEnumerable<ImportItem> items, params string[] incompleteAccountIds)
	{
		using var context = OpenDatabase();
		new LibraryBookImporter(context, incompleteAccountIds.ToHashSet()).Import(items);
		context.SaveChanges();
	}

	private bool IsAbsent(string asin)
	{
		using var context = OpenDatabase();
		return context.LibraryBooks.Single(lb => lb.Book.AudibleProductId == asin).AbsentFromLastScan;
	}

	[TestMethod]
	public async Task A_marketplace_that_fails_does_not_discard_the_others()
	{
		var account = new Account(AccountId);
		var failedAccounts = new List<Account>();

		var (items, errors) = await LibraryCommands.collectFetchesAsync(
			[
				new(account, Localization.Get("us"), Task.FromException<List<ImportItem>>(new InvalidOperationException("ADP token is null"))),
				new(account, Localization.Get("uk"), Task.FromResult<List<ImportItem>>([Scanned("B0UKBOOK01")])),
			],
			failedAccounts);

		Assert.AreEqual("B0UKBOOK01", items.Single().DtoItem.Asin);
		Assert.AreSame(account, failedAccounts.Single());
		StringAssert.Contains(errors.Single().Message, "us marketplace");
		// auto-scan pauses and asks for a login only if it can still recognize the cause
		Assert.IsTrue(AuthenticationExceptionHelper.IsAuthenticationFailure(errors.Single()));
	}

	// The importer finds missing books differently above 100 items
	[TestMethod]
	[DataRow(1)]
	[DataRow(101)]
	public void Books_missing_from_an_incomplete_scan_are_not_marked_absent(int scannedCount)
	{
		var scanned = Enumerable.Range(0, scannedCount).Select(i => Scanned($"B0{i:D8}")).ToList();
		Import([Scanned(MissingBook, "us")]);

		Import(scanned, AccountId);
		Assert.IsFalse(IsAbsent(MissingBook), "after an incomplete scan");

		Import(scanned);
		Assert.IsTrue(IsAbsent(MissingBook), "after a complete scan");
	}

	[TestMethod]
	public void An_unavailable_copy_does_not_hide_the_one_in_the_marketplace_that_failed()
	{
		Import([Scanned("B0BOTHSTOR", "us")]);
		var unavailable = Scanned("B0BOTHSTOR", "uk", issueDate: DateTimeOffset.UtcNow.AddYears(1));

		Import([unavailable], AccountId);
		Assert.IsFalse(IsAbsent("B0BOTHSTOR"), "after an incomplete scan");

		Import([unavailable]);
		Assert.IsTrue(IsAbsent("B0BOTHSTOR"), "after a complete scan");
	}
}
