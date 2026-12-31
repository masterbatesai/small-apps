using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace TaskbarVolumeControl;

internal static class Theme
{
	private static HashSet<string>? _fonts;

	public const string GlyphMute = "\ue74f";

	public const string GlyphVol0 = "\ue992";

	public const string GlyphVol1 = "\ue993";

	public const string GlyphVol2 = "\ue994";

	public const string GlyphVol3 = "\ue995";

	public const string GlyphCheck = "\ue73e";

	public static bool IsLight()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize");
			return registryKey?.GetValue("SystemUsesLightTheme") is int num && num != 0;
		}
		catch
		{
			return false;
		}
	}

	public static Color Accent(bool light)
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Accent");
			if (registryKey?.GetValue("AccentPalette") is byte[] array && array.Length >= 32)
			{
				int num = ((!light) ? 1 : 4);
				return Color.FromArgb(array[num * 4], array[num * 4 + 1], array[num * 4 + 2]);
			}
		}
		catch
		{
		}
		if (!light)
		{
			return Color.FromArgb(76, 194, 255);
		}
		return Color.FromArgb(0, 95, 184);
	}

	private static bool Has(string family)
	{
		if (_fonts == null)
		{
			using InstalledFontCollection installedFontCollection = new InstalledFontCollection();
			_fonts = new HashSet<string>(installedFontCollection.Families.Select((FontFamily f) => f.Name), StringComparer.OrdinalIgnoreCase);
		}
		return _fonts.Contains(family);
	}

	public static Font Font(float px, FontStyle style, params string[] families)
	{
		foreach (string text in families)
		{
			if (Has(text))
			{
				return new Font(text, px, style, GraphicsUnit.Pixel);
			}
		}
		return new Font("Segoe UI", px, style, GraphicsUnit.Pixel);
	}

	public static Font IconFont(float px)
	{
		return Font(px, FontStyle.Regular, "Segoe Fluent Icons", "Segoe MDL2 Assets");
	}

	public static string VolumeGlyph(float level, bool muted)
	{
		if (!muted)
		{
			if (!(level <= 0.001f))
			{
				if (!(level < 0.34f))
				{
					if (!(level < 0.67f))
					{
						return "\ue995";
					}
					return "\ue994";
				}
				return "\ue993";
			}
			return "\ue992";
		}
		return "\ue74f";
	}

	public static void RoundCorners(nint hwnd)
	{
		try
		{
			int value = 2;
			DwmSetWindowAttribute(hwnd, 33, ref value, 4);
		}
		catch
		{
		}
	}

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int value, int size);
}
