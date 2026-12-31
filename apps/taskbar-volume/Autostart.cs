using System;
using Microsoft.Win32;

namespace TaskbarVolumeControl;

internal static class Autostart
{
	private const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

	private const string ValueName = "TaskbarVolumeControl";

	public static bool IsEnabled()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run");
			string text = (registryKey?.GetValue("TaskbarVolumeControl") as string)?.Trim().Trim('"');
			return text != null && string.Equals(text, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	public static void Set(bool enabled)
	{
		using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run");
		if (enabled)
		{
			registryKey.SetValue("TaskbarVolumeControl", "\"" + Environment.ProcessPath + "\"");
		}
		else
		{
			registryKey.DeleteValue("TaskbarVolumeControl", throwOnMissingValue: false);
		}
	}
}
