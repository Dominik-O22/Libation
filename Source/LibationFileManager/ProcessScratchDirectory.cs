using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace LibationFileManager;

/// <summary>
/// A scratch folder owned by one Libation process, created as a subfolder of a shared parent such as
/// InProgress/DecryptInProgress.
/// <para>
/// Libation used to sweep every file in DecryptInProgress when the first AudibleFileStorage member was touched.
/// LibationCli is deliberately allowed to run next to the GUI, so starting it during a GUI decrypt deleted the
/// GUI's in-flight output (on macOS and Linux unlinking an open file succeeds) and the GUI's later move failed.
/// Giving each process its own folder means a sweep only ever removes folders whose owner is gone.
/// </para>
/// <para>
/// Ownership is proven two ways so a sweep stays safe on file systems where one of them is unreliable: the
/// folder holds a lock file opened with <see cref="FileShare.None"/> for the life of the process (a mandatory
/// share lock on Windows, an advisory flock on Unix) and its name carries the owner's process id.
/// A folder is stale only when its lock can be taken and that process is no longer running.
/// </para>
/// </summary>
public sealed class ProcessScratchDirectory : IDisposable
{
	public const string FolderPrefix = "proc-";
	public const string LockFileName = ".owner.lock";

	private readonly FileStream lockStream;

	public string FullName { get; }
	public string ParentDirectory { get; }

	private ProcessScratchDirectory(string parent, string fullName, FileStream lockStream)
	{
		ParentDirectory = parent;
		FullName = fullName;
		this.lockStream = lockStream;
	}

	/// <summary>Creates and locks a new scratch folder for the current process inside <paramref name="parentDirectory"/>.</summary>
	public static ProcessScratchDirectory Create(string parentDirectory)
	{
		var parent = Path.GetFullPath(parentDirectory);
		var dir = Directory.CreateDirectory(Path.Combine(parent, $"{FolderPrefix}{Environment.ProcessId}-{Guid.NewGuid():N}"));
		try
		{
			var lockStream = new FileStream(Path.Combine(dir.FullName, LockFileName), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
			return new ProcessScratchDirectory(parent, dir.FullName, lockStream);
		}
		catch
		{
			try { dir.Delete(recursive: true); } catch { }
			throw;
		}
	}

	/// <summary>Releases the lock and deletes the folder and anything left in it. Best-effort.</summary>
	public void Dispose()
	{
		try { lockStream.Dispose(); } catch { }
		var removed = false;
		try
		{
			if (Directory.Exists(FullName))
			{
				Directory.Delete(FullName, recursive: true);
				removed = true;
			}
		}
		catch (Exception ex)
		{
			try { Serilog.Log.Logger.Debug(ex, "Could not delete scratch folder {Folder}", FullName); } catch { }
		}
		// may run at process exit, after Serilog has been shut down
		if (removed)
			try { Serilog.Log.Logger.Information("Removed process scratch folder {Folder}", FullName); } catch { }
	}

	/// <summary>
	/// Deletes scratch folders in <paramref name="parentDirectory"/> whose owning process has exited, and loose
	/// top-level files (left by Libation versions that wrote straight into the parent) that have not been written
	/// to for at least <paramref name="looseFileMinAge"/>. The age gate protects an older Libation version that
	/// may still be writing loose files there. Never throws.
	/// </summary>
	/// <returns>The number of folders and files deleted.</returns>
	public static int SweepStale(string parentDirectory, string? excludeDirectory, TimeSpan looseFileMinAge)
	{
		int deleted = 0;
		try
		{
			if (!Directory.Exists(parentDirectory))
				return 0;

			var exclude = excludeDirectory is null ? null : Path.GetFullPath(excludeDirectory);
			foreach (var dir in Directory.EnumerateDirectories(parentDirectory, FolderPrefix + "*").ToArray())
			{
				if (exclude is not null && string.Equals(Path.GetFullPath(dir), exclude, StringComparison.OrdinalIgnoreCase))
					continue;
				if (!IsStale(dir))
					continue;
				try
				{
					Directory.Delete(dir, recursive: true);
					deleted++;
				}
				catch (Exception ex)
				{
					try { Serilog.Log.Logger.Debug(ex, "Could not delete stale scratch folder {Folder}", dir); } catch { }
				}
			}

			var cutoff = DateTime.UtcNow - looseFileMinAge;
			foreach (var file in Directory.EnumerateFiles(parentDirectory).ToArray())
			{
				try
				{
					if (File.GetLastWriteTimeUtc(file) <= cutoff)
					{
						File.Delete(file);
						deleted++;
					}
				}
				catch (Exception ex)
				{
					try { Serilog.Log.Logger.Debug(ex, "Could not delete stale file {File}", file); } catch { }
				}
			}
		}
		catch (Exception ex)
		{
			// may be called very early, before Serilog is configured
			try { Serilog.Log.Logger.Warning(ex, "Error sweeping stale scratch files in {Folder}", parentDirectory); } catch { }
		}
		if (deleted > 0)
			try { Serilog.Log.Logger.Information("Removed {Count} stale scratch folders and files from {Folder}", deleted, parentDirectory); } catch { }
		return deleted;
	}

	/// <summary>True when no running process owns <paramref name="scratchDirectory"/>.</summary>
	public static bool IsStale(string scratchDirectory)
	{
		if (IsLockHeld(Path.Combine(scratchDirectory, LockFileName)))
			return false;

		var name = Path.GetFileName(scratchDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
		if (!name.StartsWith(FolderPrefix, StringComparison.Ordinal))
			return false;
		var pidText = name[FolderPrefix.Length..].Split('-')[0];
		if (!int.TryParse(pidText, out var pid))
			return false; // not ours to judge

		return !IsProcessRunning(pid);
	}

	private static bool IsLockHeld(string lockFile)
	{
		try
		{
			using var probe = new FileStream(lockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
			return false;
		}
		catch (FileNotFoundException) { return false; }
		catch (DirectoryNotFoundException) { return false; }
		catch (IOException) { return true; } // sharing violation / lock held by another handle
		catch (UnauthorizedAccessException) { return true; } // not ours; leave it alone
	}

	internal static bool IsProcessRunning(int pid)
	{
		try
		{
			using var process = Process.GetProcessById(pid);
			return !process.HasExited;
		}
		catch (ArgumentException) { return false; } // no such process
		catch (InvalidOperationException) { return false; }
		catch { return true; } // can't tell: assume alive
	}
}
