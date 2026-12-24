using System;
using System.Runtime.InteropServices;
using System.Text;

namespace LibationUiBase;

/// <summary>
/// Best-effort access to Samba's <c>user.DOSATTRIB</c> extended attribute, which stores the Windows
/// attributes as a hex string (for example <c>0x20</c>). Failures (filesystems without user xattrs,
/// libc not present) are ignored: the icon files themselves are still written.
/// </summary>
internal static class LinuxDosAttributes
{
	public const int ReadOnly = 0x01;
	public const int Hidden = 0x02;
	public const int System = 0x04;
	public const int Archive = 0x20;

	const string DosAttributesXattr = "user.DOSATTRIB";

	public static void TrySet(string path, int dosAttributes)
	{
		if (!OperatingSystem.IsLinux())
			return;

		try
		{
			var value = Encoding.ASCII.GetBytes($"0x{dosAttributes:x}");
			SetXAttr(path, DosAttributesXattr, value, (nuint)value.Length, 0);
		}
		catch
		{
			// Best effort only.
		}
	}

	public static string? TryGet(string path)
	{
		if (!OperatingSystem.IsLinux())
			return null;

		try
		{
			var buffer = new byte[64];
			var length = GetXAttr(path, DosAttributesXattr, buffer, (nuint)buffer.Length, 0);
			return length < 0 ? null : Encoding.ASCII.GetString(buffer, 0, (int)Math.Min((ulong)length, (ulong)buffer.Length));
		}
		catch
		{
			return null;
		}
	}

	[DllImport("libc", EntryPoint = "setxattr", SetLastError = true)]
	private static extern int SetXAttr(
		[MarshalAs(UnmanagedType.LPUTF8Str)] string path,
		[MarshalAs(UnmanagedType.LPUTF8Str)] string name,
		byte[] value,
		nuint size,
		int flags);

	[DllImport("libc", EntryPoint = "getxattr", SetLastError = true)]
	private static extern nint GetXAttr(
		[MarshalAs(UnmanagedType.LPUTF8Str)] string path,
		[MarshalAs(UnmanagedType.LPUTF8Str)] string name,
		[Out] byte[] value,
		nuint size,
		int flags);
}