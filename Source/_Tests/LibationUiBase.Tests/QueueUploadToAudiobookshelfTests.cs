using DataLayer;
using LibationFileManager;
using LibationUiBase.Forms;
using LibationUiBase.ProcessQueue;

namespace LibationUiBase.Tests;

/// <summary>
/// The queueing side of the GUI "Upload to Audiobookshelf" entry: settings are checked with an actionable
/// dialog, only downloaded books are queued, and the queue loop is replaced by a fake so nothing touches
/// the network or the disk.
/// </summary>
[TestClass]
[DoNotParallelize]
public class QueueUploadToAudiobookshelfTests
{
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

	private string tempDir = "";
	private List<(string Message, string Caption)> Dialogs { get; } = [];

	[TestInitialize]
	public void Initialize()
	{
		// ProcessQueueViewModel raises property changes through the current SynchronizationContext.
		SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());

		tempDir = Path.Combine(Path.GetTempPath(), "LibationQueueUploadTests", Path.GetRandomFileName());

		var config = Configuration.CreateMockInstance();
		config.Books = Path.Combine(tempDir, "Books");
		config.InProgress = Path.Combine(tempDir, "InProgress");

		MessageBoxBase.ShowAsyncImpl = (_, message, caption, _, _, _, _) =>
		{
			Dialogs.Add((message, caption));
			return Task.FromResult(DialogResult.OK);
		};
	}

	[TestCleanup]
	public void Cleanup()
	{
		MessageBoxBase.ShowAsyncImpl = null!;
		Configuration.RestoreSingletonInstance();

		// QueueUploadToAudiobookshelfAsync checks DecryptInProgressDirectory, which holds its .owner.lock open.
		AudibleFileStorage.ReleaseDecryptScratchDirectories();

		if (Directory.Exists(tempDir))
			Directory.Delete(tempDir, recursive: true);
	}

	private static LibraryBook Book(string asin, LiberatedStatus status)
	{
		var contributor = Contributor.GetEmpty();
		var book = new Book(new AudibleProductId(asin), asin, null, null, 1, ContentType.Product, [contributor], [contributor], "us");
		book.UserDefinedItem.BookStatus = status;
		return new LibraryBook(book, new DateTime(2026, 8, 10), "account");
	}

	private static void ConfigureAudiobookshelf(Configuration config)
	{
		config.AudiobookshelfEnabled = true;
		config.AudiobookshelfServerUrl = "http://localhost:13378";
		config.AudiobookshelfApiToken = "test-token";
		config.AudiobookshelfLibraryId = "test-library-id";
		config.AudiobookshelfFolderId = "test-folder-id";
	}

	private static async Task WaitForQueueAsync(ProcessQueueViewModel queue)
	{
		var runner = queue.QueueRunner;
		Assert.IsNotNull(runner, "The queue loop never started.");
		var finished = await Task.WhenAny(runner, Task.Delay(Patience));
		Assert.AreSame(runner, finished, $"The queue loop did not finish within {Patience.TotalSeconds}s.");
		await runner;
	}

	[TestMethod]
	public async Task upload_reports_missing_settings_instead_of_queueing()
	{
		var queue = new ProcessQueueViewModel();

		var queued = await queue.QueueUploadToAudiobookshelfAsync([Book("B0LIB00001", LiberatedStatus.Liberated)]);

		Assert.IsFalse(queued);
		Assert.AreEqual(0, queue.Queue.Count);
		Assert.AreEqual(1, Dialogs.Count);
		Assert.AreEqual("Audiobookshelf not configured", Dialogs[0].Caption);
		StringAssert.Contains(Dialogs[0].Message, "Audiobookshelf upload is turned off.");
		StringAssert.Contains(Dialogs[0].Message, "Server URL is not set.");
		StringAssert.Contains(Dialogs[0].Message, "API token is not set.");
		StringAssert.Contains(Dialogs[0].Message, "No library is selected.");
		StringAssert.Contains(Dialogs[0].Message, "No folder is selected.");
		StringAssert.Contains(Dialogs[0].Message, "Settings -> Audiobookshelf");
	}

	[TestMethod]
	public async Task upload_lists_only_the_settings_that_are_missing()
	{
		var config = Configuration.Instance;
		config.AudiobookshelfEnabled = true;
		config.AudiobookshelfServerUrl = "http://localhost:13378";
		config.AudiobookshelfApiToken = "test-token";

		var queue = new ProcessQueueViewModel();
		var queued = await queue.QueueUploadToAudiobookshelfAsync([Book("B0LIB00001", LiberatedStatus.Liberated)]);

		Assert.IsFalse(queued);
		Assert.AreEqual(0, queue.Queue.Count);
		Assert.AreEqual(1, Dialogs.Count);
		StringAssert.Contains(Dialogs[0].Message, "No library is selected.");
		StringAssert.Contains(Dialogs[0].Message, "No folder is selected.");
		Assert.IsFalse(Dialogs[0].Message.Contains("Server URL is not set", StringComparison.Ordinal));
		Assert.IsFalse(Dialogs[0].Message.Contains("API token is not set", StringComparison.Ordinal));
	}

	[TestMethod]
	public async Task upload_explains_when_no_selected_book_is_downloaded()
	{
		ConfigureAudiobookshelf(Configuration.Instance);
		var queue = new ProcessQueueViewModel();

		var queued = await queue.QueueUploadToAudiobookshelfAsync(
			[Book("B0NOTLIB01", LiberatedStatus.NotLiberated), Book("B0ERROR001", LiberatedStatus.Error)]);

		Assert.IsFalse(queued);
		Assert.AreEqual(0, queue.Queue.Count);
		Assert.AreEqual(1, Dialogs.Count);
		Assert.AreEqual("Nothing to upload", Dialogs[0].Caption);
		StringAssert.Contains(Dialogs[0].Message, "None of the selected books are marked as downloaded");
	}

	[TestMethod]
	public async Task upload_skips_a_book_that_is_already_queued()
	{
		var config = Configuration.Instance;
		ConfigureAudiobookshelf(config);
		var book = Book("B0QUEUED01", LiberatedStatus.Liberated);
		var queue = new ProcessQueueViewModel();
		queue.Queue.Enqueue([new ProcessBookViewModel(book, config)]);

		var queued = await queue.QueueUploadToAudiobookshelfAsync([book]);

		Assert.IsFalse(queued);
		Assert.AreEqual(1, queue.Queue.Count);
		Assert.AreEqual(1, Dialogs.Count);
		Assert.AreEqual("Nothing to upload", Dialogs[0].Caption);
		StringAssert.Contains(Dialogs[0].Message, "already in the upload queue");
	}

	[TestMethod]
	public async Task upload_queues_only_downloaded_books_once_each()
	{
		ConfigureAudiobookshelf(Configuration.Instance);
		var queue = new ProcessQueueViewModel();
		var handled = new List<string>();
		queue.ProcessBookHandler = book =>
		{
			handled.Add(book.LibraryBook.Book.AudibleProductId);
			book.Result = ProcessBookResult.Success;
			book.Status = ProcessBookStatus.Completed;
			return Task.FromResult(ProcessBookResult.Success);
		};

		var liberated = Book("B0LIB00001", LiberatedStatus.Liberated);
		var queued = await queue.QueueUploadToAudiobookshelfAsync(
		[
			liberated,
			liberated,
			Book("B0NOTLIB01", LiberatedStatus.NotLiberated),
			Book("B0ERROR001", LiberatedStatus.Error),
			Book("B0LIB00002", LiberatedStatus.Liberated),
		]);

		Assert.IsTrue(queued);
		Assert.AreEqual(0, Dialogs.Count);
		await WaitForQueueAsync(queue);

		CollectionAssert.AreEqual(new[] { "B0LIB00001", "B0LIB00002" }, handled);
		Assert.AreEqual(2, queue.Queue.Completed.Count);
	}

	[TestMethod]
	public async Task a_finished_upload_can_be_queued_again()
	{
		ConfigureAudiobookshelf(Configuration.Instance);
		var book = Book("B0RETRY001", LiberatedStatus.Liberated);
		var handled = new List<string>();
		var queue = new ProcessQueueViewModel();
		queue.ProcessBookHandler = bookVm =>
		{
			handled.Add(bookVm.LibraryBook.Book.AudibleProductId);
			bookVm.Result = ProcessBookResult.Success;
			bookVm.Status = ProcessBookStatus.Completed;
			return Task.FromResult(ProcessBookResult.Success);
		};

		Assert.IsTrue(await queue.QueueUploadToAudiobookshelfAsync([book]));
		await WaitForQueueAsync(queue);
		Assert.AreEqual(1, queue.Queue.Completed.Count);

		// Upload failures are soft and still end as Finished, so a finished row must not block a retry.
		// Awaiting moved this test off its original thread, and ProcessBookViewModel captures the current context.
		SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
		Assert.IsTrue(await queue.QueueUploadToAudiobookshelfAsync([book]));
		await WaitForQueueAsync(queue);

		Assert.AreEqual(2, handled.Count);
		Assert.AreEqual(1, queue.Queue.Count);
	}
}