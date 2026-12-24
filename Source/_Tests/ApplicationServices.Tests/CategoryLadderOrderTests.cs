using AudibleUtilities;
using DataLayer;
using DtoImporterService;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AudibleCategoryLadder = AudibleApi.Common.CategoryLadder;
using Item = AudibleApi.Common.Item;
using Ladder = AudibleApi.Common.Ladder;

namespace ApplicationServices.Tests;

/// <summary>
/// A category ladder's order comes from the persisted position of each category in the ladder,
/// not from the order in which the database happens to return the join rows (issue #2212).
/// </summary>
[TestClass]
public class CategoryLadderOrderTests
{
	private const string Asin = "B0LADDER01";
	private const string MigrationBeforeLadderPositions = "20260826123725_AddBookCopyright";

	private string dbPath = null!;

	[TestInitialize]
	public void CreateDatabasePath()
	{
		dbPath = Path.Combine(Path.GetTempPath(), $"CategoryLadderOrderTests-{Guid.NewGuid():N}.db");
	}

	[TestCleanup]
	public void DeleteDatabase() => File.Delete(dbPath);

	private LibationContext OpenDatabase() => LibationContextFactory.CreateSqlite($"Data Source={dbPath};Pooling=False");

	private static Category Category(string id, string name) => new(new AudibleCategoryId(id), name);

	private void SaveBookWithLadder(params (string Id, string Name)[] categories)
	{
		using var context = OpenDatabase();
		LibationContextFactory.ApplyMigrations(context, dbPath);

		var ladder = new CategoryLadder(categories.Select(c => Category(c.Id, c.Name)).ToList());
		var book = new Book(
			new AudibleProductId(Asin), "Title", "", "", 600, ContentType.Product,
			[new Contributor("Author")], [new Contributor("Narrator")], "us");
		book.SetCategoryLadders([ladder]);
		context.LibraryBooks.Add(new LibraryBook(book, DateTime.UtcNow, "account"));
		context.SaveChanges();
	}

	[TestMethod]
	public void a_saved_ladder_reloads_in_audible_order()
	{
		SaveBookWithLadder(
			("cat1", "Business & Careers"),
			("cat2", "Money & Finance"),
			("cat3", "White Collar & Corporate Crime"));

		using var context = OpenDatabase();
		var book = context.GetLibraryBook_Flat_NoTracking(Asin)!.Book;
		var ladder = book.Categories.Single().CategoryLadder;

		CollectionAssert.AreEqual(
			new[] { "Business & Careers", "Money & Finance", "White Collar & Corporate Crime" },
			ladder.Categories.Select(c => c.Name).ToArray());
		CollectionAssert.AreEqual(new[] { 0, 1, 2 }, ladder.CategoriesLink.Select(link => link.Position).Order().ToArray());
		Assert.AreEqual("Business & Careers > Money & Finance > White Collar & Corporate Crime", ladder.ToString());
		CollectionAssert.AreEqual(new[] { "White Collar & Corporate Crime" }, book.LowestCategoryNames());
	}

	[TestMethod]
	public async Task physical_row_order_does_not_change_the_lowest_category()
	{
		SaveBookWithLadder(("cat1", "Business & Careers"), ("cat2", "Money & Finance"), ("cat3", "White Collar & Corporate Crime"));

		// Rewrite the join rows in reverse physical order (what a PostgreSQL table can return after
		// updates or VACUUM FULL) while keeping each category's Position.
		using (var context = OpenDatabase())
		{
			var ids = new Dictionary<string, int>();
			foreach (var audibleId in new[] { "cat1", "cat2", "cat3" })
				ids[audibleId] = await context.Database
					.SqlQueryRaw<int>("""SELECT "CategoryId" AS "Value" FROM "Categories" WHERE "AudibleCategoryId" = {0}""", audibleId)
					.SingleAsync();
			var ladderId = await context.Database
				.SqlQueryRaw<int>("SELECT \"CategoryLadderId\" AS \"Value\" FROM \"CategoryLadders\"")
				.SingleAsync();

			await context.Database.ExecuteSqlRawAsync("""DELETE FROM "CategoryCategoryLadder" """);
			await context.Database.ExecuteSqlAsync(
				$"""INSERT INTO "CategoryCategoryLadder" ("_categoriesCategoryId", "_categoryLaddersCategoryLadderId", "Position") VALUES ({ids["cat3"]}, {ladderId}, 2), ({ids["cat2"]}, {ladderId}, 1), ({ids["cat1"]}, {ladderId}, 0)""");
		}

		using (var context = OpenDatabase())
		{
			var book = context.GetLibraryBook_Flat_NoTracking(Asin)!.Book;
			var ladder = book.Categories.Single().CategoryLadder;

			CollectionAssert.AreEqual(
				new[] { "Business & Careers", "Money & Finance", "White Collar & Corporate Crime" },
				ladder.Categories.Select(c => c.Name).ToArray());
			CollectionAssert.AreEqual(new[] { "White Collar & Corporate Crime" }, book.LowestCategoryNames());
		}
	}

	[TestMethod]
	public async Task changing_position_changes_the_lowest_category()
	{
		SaveBookWithLadder(("cat1", "Business & Careers"), ("cat2", "Money & Finance"), ("cat3", "White Collar & Corporate Crime"));

		using (var context = OpenDatabase())
			await context.Database.ExecuteSqlRawAsync(
				"""UPDATE "CategoryCategoryLadder" SET "Position" = 2 - "Position" """);

		using (var context = OpenDatabase())
		{
			var book = context.GetLibraryBook_Flat_NoTracking(Asin)!.Book;

			CollectionAssert.AreEqual(new[] { "Business & Careers" }, book.LowestCategoryNames());
			CollectionAssert.AreEqual(
				new[] { "White Collar & Corporate Crime", "Money & Finance", "Business & Careers" },
				book.Categories.Single().CategoryLadder.Categories.Select(c => c.Name).ToArray());
		}
	}

	[TestMethod]
	public void ladders_are_only_equal_when_the_category_order_matches()
	{
		var broadThenDeep = new CategoryLadder([Category("1", "Fiction"), Category("2", "Horror")]);
		var deepThenBroad = new CategoryLadder([Category("2", "Horror"), Category("1", "Fiction")]);
		var sameOrder = new CategoryLadder([Category("1", "Fiction"), Category("2", "Horror")]);

		Assert.AreEqual(broadThenDeep, sameOrder);
		Assert.AreEqual(broadThenDeep.GetHashCode(), sameOrder.GetHashCode());
		Assert.AreNotEqual(broadThenDeep, deepThenBroad);
		Assert.IsTrue(new HashSet<CategoryLadder> { broadThenDeep }.Contains(sameOrder));
		Assert.IsFalse(new HashSet<CategoryLadder> { broadThenDeep }.Contains(deepThenBroad));
		Assert.IsFalse(broadThenDeep.Equals(new[] { "2", "1" }));
		Assert.IsTrue(broadThenDeep.Equals(new[] { "1", "2" }));
	}

	[TestMethod]
	public void rescanning_the_same_book_does_not_add_a_duplicate_ladder()
	{
		Item item = new()
		{
			Asin = Asin,
			Title = "Title",
			ContentType = "Product",
			CategoryLadders =
			[
				new AudibleCategoryLadder
				{
					Ladder =
					[
						new Ladder { Id = "cat1", Name = "Business & Careers" },
						new Ladder { Id = "cat2", Name = "Money & Finance" },
						new Ladder { Id = "cat3", Name = "White Collar & Corporate Crime" },
					]
				}
			]
		};

		using (var context = OpenDatabase())
		{
			LibationContextFactory.ApplyMigrations(context, dbPath);
			new LibraryBookImporter(context, new HashSet<string>()).Import([new ImportItem(item, "me@example.com", "us")]);
			context.SaveChanges();
		}

		// A second scan loads the stored ladders and must recognise the ladder already saved with the same order.
		using (var context = OpenDatabase())
		{
			new LibraryBookImporter(context, new HashSet<string>()).Import([new ImportItem(item, "me@example.com", "us")]);
			context.SaveChanges();
		}

		using (var context = OpenDatabase())
		{
			var ladder = context.GetCategoryLadders().Single();
			Assert.AreEqual("Business & Careers > Money & Finance > White Collar & Corporate Crime", ladder.ToString());
		}
	}

	[TestMethod]
	public async Task migration_assigns_positions_in_existing_row_order()
	{
		using (var context = OpenDatabase())
		{
			await context.GetService<IMigrator>().MigrateAsync(MigrationBeforeLadderPositions);

			await context.Database.ExecuteSqlRawAsync(
				"""
				INSERT INTO "Categories" ("CategoryId", "AudibleCategoryId", "Name") VALUES
					(1, 'cat1', 'Business & Careers'),
					(2, 'cat2', 'Money & Finance'),
					(3, 'cat3', 'White Collar & Corporate Crime'),
					(4, 'cat4', 'Fiction'),
					(5, 'cat5', 'Horror');
				""");
			await context.Database.ExecuteSqlRawAsync("""INSERT INTO "CategoryLadders" ("CategoryLadderId") VALUES (10), (20)""");
			// Row insertion order is the order the old implicit join table returned on SQLite.
			await context.Database.ExecuteSqlRawAsync(
				"""
				INSERT INTO "CategoryCategoryLadder" ("_categoriesCategoryId", "_categoryLaddersCategoryLadderId") VALUES
					(1, 10), (2, 10), (3, 10),
					(4, 20), (5, 20);
				""");
		}

		using (var context = OpenDatabase())
		{
			LibationContextFactory.ApplyMigrations(context, dbPath);

			var ladders = context.GetCategoryLadders().OrderBy(l => l.CategoryLadderId).ToList();
			Assert.AreEqual(2, ladders.Count);

			CollectionAssert.AreEqual(
				new[] { "Business & Careers", "Money & Finance", "White Collar & Corporate Crime" },
				ladders[0].Categories.Select(c => c.Name).ToArray());
			CollectionAssert.AreEqual(new[] { 0, 1, 2 }, ladders[0].CategoriesLink.Select(link => link.Position).Order().ToArray());

			CollectionAssert.AreEqual(
				new[] { "Fiction", "Horror" },
				ladders[1].Categories.Select(c => c.Name).ToArray());
			CollectionAssert.AreEqual(new[] { 0, 1 }, ladders[1].CategoriesLink.Select(link => link.Position).Order().ToArray());
		}
	}
}