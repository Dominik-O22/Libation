using DataLayer;
using Dinah.Core;
using LibationEngine;
using LibationFileManager;
using LibationUiBase.Forms;
using LibationUiBase.Resources;
using System.Threading.Tasks;

namespace LibationUiBase.ProcessQueue;

internal sealed class GuiLiberationInteraction : ILiberationInteraction
{
	public static GuiLiberationInteraction Instance { get; } = new();

	public async Task<BadBookAnswer> AskBadBookAsync(LiberationJob job)
	{
		var libraryBook = job.LibraryBook;
		string details;
		try
		{
			static string trunc(string str)
				=> string.IsNullOrWhiteSpace(str) ? Strings.ProcessBookViewModel_Empty
				: (str.Length > 50) ? $"{str.Truncate(47)}..."
				: str;

			details = string.Format(Strings.ProcessBookViewModel_TitleIDAuthorNarr, libraryBook.Book.TitleWithSubtitle, libraryBook.Book.AudibleProductId, trunc(libraryBook.Book.AuthorNames), trunc(libraryBook.Book.NarratorNames));
		}
		catch
		{
			details = Strings.ProcessBookViewModel_ErrorRetrievingDetails;
		}

		var skipDialogText = string.Format(Strings.ProcessBookViewModel_AnErrorOccurredWhileTryingTo, details);

		var result = await BadBookActionDialogBase.Show(skipDialogText, Strings.ProcessBookViewModel_SkipThisBook);
		return new BadBookAnswer(ToBadBookAction(result.Action), result.ApplyToAll, result.RememberInSettings);
	}

	private static Configuration.BadBookAction ToBadBookAction(DialogResult action)
		=> action switch
		{
			DialogResult.Abort => Configuration.BadBookAction.Abort,
			DialogResult.Retry => Configuration.BadBookAction.Retry,
			DialogResult.Ignore => Configuration.BadBookAction.Ignore,
			_ => Configuration.BadBookAction.Retry
		};
}
