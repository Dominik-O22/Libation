using LibationFileManager;
using System.Collections.Generic;
using System.Text;
using LibationUiBase.Resources;

namespace LibationUiBase;

/// <summary>
/// User-facing copy when backups fail or are blocked due to insufficient disk space.
/// </summary>
public static class DiskFullUserMessage
{
	public static string DialogCaption => Strings.DiskFullUserMessage_NotEnoughDiskSpace;

	public static string BuildQueueStoppedBody(IReadOnlyList<DiskSpaceHelper.BackupDriveSpace> drives)
	{
		var sb = new StringBuilder();
		sb.AppendLine("Libation stopped the backup queue because a drive it uses ran out of free space.");
		sb.AppendLine();
		sb.AppendLine("Books is where finished audiobooks are stored. In progress holds temporary files while a title downloads and decrypts. They can be on different drives, and each needs enough free space.");
		sb.AppendLine();
		sb.AppendLine("Free space now (Libation may have removed some temporary files since the backup stopped, and a drive with a quota can run out while it still shows free space):");
		// The estimate is one average title, so it could make the drive that just filled up look big enough.
		AppendDriveLines(sb, drives, showEstimate: false);
		sb.AppendLine();
		sb.Append("Free space on the full drive, or move that folder to a larger drive in Settings, then retry your backups in smaller batches. You can also delete partial files under your In progress folder.");
		return sb.ToString();
	}

	public static string BuildPreflightBlockedBody(IReadOnlyList<DiskSpaceHelper.BackupDriveSpace> drives, int bookCount)
	{
		var sb = new StringBuilder();
		sb.AppendLine(string.Format(Strings.DiskFullUserMessage_YouAreAboutToBackUp, bookCount));
		sb.AppendLine();
		sb.AppendLine(Strings.DiskFullUserMessage_BooksIsWhereFinishedAudiobooksAre);
		sb.AppendLine();
		AppendDriveLines(sb, drives);
		sb.AppendLine();
		sb.Append(Strings.DiskFullUserMessage_FreeSpaceOrChangeTheBooks);
		return sb.ToString();
	}

	public static string BuildPreflightWarningBody(IReadOnlyList<DiskSpaceHelper.BackupDriveSpace> drives, int bookCount)
	{
		var sb = new StringBuilder();
		sb.AppendLine(string.Format(Strings.DiskFullUserMessage_YouAreAboutToBackUp2, bookCount, FormatBytes(bookCount * DiskSpaceHelper.EstimatedBytesPerAudiobookBackup), FormatBytes(DiskSpaceHelper.EstimatedBytesPerAudiobookBackup)));
		sb.AppendLine();
		sb.AppendLine(Strings.DiskFullUserMessage_BooksAndInProgressCanBe);
		sb.AppendLine();
		AppendDriveLines(sb, drives);
		sb.AppendLine();
		sb.Append(Strings.DiskFullUserMessage_ContinueAnyway);
		return sb.ToString();
	}

	private static void AppendDriveLines(StringBuilder sb, IReadOnlyList<DiskSpaceHelper.BackupDriveSpace> drives, bool showEstimate = true)
	{
		foreach (var drive in drives)
		{
			var free = drive.AvailableBytes is null ? "unknown" : FormatBytes(drive.AvailableBytes.Value);
			var needed = showEstimate ? $"  Estimated needed: {FormatBytes(drive.RequiredBytes)}" : "";
			var role = DescribeDriveUsage(drive.Usage);
			sb.AppendLine($"{drive.DriveRoot}  ({role})  Free: {free}{needed}");
			foreach (var path in drive.Paths)
				sb.AppendLine($"  {path}");
		}
	}

	private static string DescribeDriveUsage(DiskSpaceHelper.BackupDriveUsage usage)
	{
		var hasBooks = usage.HasFlag(DiskSpaceHelper.BackupDriveUsage.Books);
		var hasInProgress = usage.HasFlag(DiskSpaceHelper.BackupDriveUsage.InProgress);

		if (hasBooks && hasInProgress)
			return Strings.DiskFullUserMessage_BooksInProgress;

		if (hasBooks)
			return Strings.DiskFullUserMessage_Books;

		if (hasInProgress)
			return Strings.DiskFullUserMessage_InProgress;

		return Strings.DiskFullUserMessage_LibationPaths;
	}

	private static string FormatBytes(long bytes) => DiskSpaceHelper.FormatBytes(bytes);
}
