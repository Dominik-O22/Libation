using SkiaSharp;

namespace LibationUiBase.Tests;

[TestClass]
public class FolderIconTests
{
	[TestMethod]
	public void set_icon_writes_ico_and_desktop_ini()
	{
		var dir = NewTempDirectory();
		try
		{
			var icon = MakeIcon();
			FolderIcon.SetIcon(dir, icon, "Music");

			var iconPath = Path.Combine(dir, "Icon.ico");
			var desktopIniPath = Path.Combine(dir, "desktop.ini");

			CollectionAssert.AreEqual(icon, File.ReadAllBytes(iconPath));

			var desktopIni = File.ReadAllLines(desktopIniPath);
			CollectionAssert.AreEqual(new[]
			{
				"[.ShellClassInfo]",
				"ConfirmFileOp=0",
				"IconResource=Icon.ico,0",
				"[ViewState]",
				"Mode=",
				"Vid=",
				"FolderType=Music",
			}, desktopIni);

			if (OperatingSystem.IsWindows())
			{
				Assert.AreEqual(FileAttributes.Hidden | FileAttributes.ReadOnly, File.GetAttributes(desktopIniPath) & (FileAttributes.Hidden | FileAttributes.ReadOnly));
				Assert.AreEqual(FileAttributes.Hidden | FileAttributes.ReadOnly, File.GetAttributes(iconPath) & (FileAttributes.Hidden | FileAttributes.ReadOnly));
				Assert.IsTrue(File.GetAttributes(dir).HasFlag(FileAttributes.System));
			}
			else if (OperatingSystem.IsLinux())
			{
				// Samba reads these back for Windows Explorer on an SMB share.
				Assert.AreEqual("0x23", LinuxDosAttributes.TryGet(desktopIniPath));
				Assert.AreEqual("0x23", LinuxDosAttributes.TryGet(iconPath));
				Assert.AreEqual("0x4", LinuxDosAttributes.TryGet(dir));
			}
		}
		finally
		{
			DeleteTempDirectory(dir);
		}
	}

	[TestMethod]
	public void set_icon_replaces_previous_files_and_deletes_stale_hidden_marker()
	{
		var dir = NewTempDirectory();
		try
		{
			FolderIcon.SetIcon(dir, MakeIcon(), "Music");
			var hiddenMarker = Path.Combine(dir, ".hidden");
			File.WriteAllText(hiddenMarker, "");

			var replacement = MakeIcon(SKColors.Blue);
			FolderIcon.SetIcon(dir, replacement, "Music");

			CollectionAssert.AreEqual(replacement, File.ReadAllBytes(Path.Combine(dir, "Icon.ico")));
			Assert.IsFalse(File.Exists(hiddenMarker));
		}
		finally
		{
			DeleteTempDirectory(dir);
		}
	}

	[TestMethod]
	public void delete_icon_removes_all_icon_files_and_is_idempotent()
	{
		var dir = NewTempDirectory();
		try
		{
			FolderIcon.SetIcon(dir, MakeIcon(), "Music");
			File.WriteAllText(Path.Combine(dir, ".hidden"), "");

			FolderIcon.DeleteIcon(dir);

			Assert.IsFalse(File.Exists(Path.Combine(dir, "Icon.ico")));
			Assert.IsFalse(File.Exists(Path.Combine(dir, "desktop.ini")));
			Assert.IsFalse(File.Exists(Path.Combine(dir, ".hidden")));

			// A second call (or a folder that never had an icon) is a no-op.
			FolderIcon.DeleteIcon(dir);
		}
		finally
		{
			DeleteTempDirectory(dir);
		}
	}

	[TestMethod]
	public void to_icon_produces_a_valid_multi_size_ico()
	{
		var icon = MakeIcon();

		using var stream = new MemoryStream(icon);
		using var reader = new BinaryReader(stream);

		Assert.AreEqual((short)0, reader.ReadInt16()); // reserved
		Assert.AreEqual((short)1, reader.ReadInt16()); // 1 = icon
		var count = reader.ReadInt16();
		Assert.AreEqual(8, count);

		var dataStart = 6 + (16 * count);
		for (var i = 0; i < count; i++)
		{
			var width = reader.ReadByte();
			var height = reader.ReadByte();
			Assert.AreEqual(width, height);

			reader.ReadByte(); // palette size
			reader.ReadByte(); // reserved
			reader.ReadInt16(); // color planes
			reader.ReadInt16(); // bits per pixel
			var size = reader.ReadInt32();
			var offset = reader.ReadInt32();

			Assert.IsGreaterThanOrEqualTo(dataStart, offset);
			Assert.IsLessThanOrEqualTo(icon.Length, offset + size);

			var png = icon.AsSpan(offset, size).ToArray();
			CollectionAssert.AreEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png.Take(8).ToArray());

			using var decoded = SKBitmap.Decode(png);
			Assert.IsNotNull(decoded);
			Assert.AreEqual(decoded.Width, decoded.Height);
			if (width != 0)
				Assert.AreEqual((int)width, decoded.Width);
			else
				Assert.IsGreaterThanOrEqualTo(256, decoded.Width);
		}
	}

	[TestMethod]
	public void linux_dos_attributes_only_apply_on_linux()
	{
		var dir = NewTempDirectory();
		try
		{
			var file = Path.Combine(dir, "desktop.ini");
			File.WriteAllText(file, "");

			LinuxDosAttributes.TrySet(file, LinuxDosAttributes.Hidden | LinuxDosAttributes.ReadOnly);

			if (OperatingSystem.IsLinux())
				Assert.AreEqual("0x3", LinuxDosAttributes.TryGet(file));
			else
				Assert.IsNull(LinuxDosAttributes.TryGet(file));
		}
		finally
		{
			DeleteTempDirectory(dir);
		}
	}

	private static byte[] MakeIcon(SKColor? color = null)
	{
		using var bitmap = new SKBitmap(64, 64);
		using (var canvas = new SKCanvas(bitmap))
			canvas.Clear(color ?? SKColors.Red);
		return bitmap.ToIcon();
	}

	private static string NewTempDirectory()
	{
		var dir = Path.Combine(Path.GetTempPath(), $"LibationFolderIconTests-{Guid.NewGuid():N}");
		Directory.CreateDirectory(dir);
		return dir;
	}

	private static void DeleteTempDirectory(string dir)
	{
		try
		{
			FolderIcon.DeleteIcon(dir);
			Directory.Delete(dir, recursive: true);
		}
		catch
		{
			// Best-effort cleanup of test temp directories.
		}
	}
}