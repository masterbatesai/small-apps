using System;
using System.IO;

namespace TaskbarVolumeControl;

internal static class Logger
{
	private static readonly object _lock = new object();

	private static readonly string _path = Path.Combine(AppContext.BaseDirectory, "debug.log");

	public static Settings? Settings;

	public static void Write(string msg)
	{
		Settings? settings = Settings;
		if (settings == null || !settings.ShowDebugOutput)
		{
			return;
		}
		try
		{
			Console.WriteLine(msg);
		}
		catch
		{
		}
		lock (_lock)
		{
			try
			{
				FileInfo fileInfo = new FileInfo(_path);
				if (fileInfo.Exists && fileInfo.Length > 2000000)
				{
					File.WriteAllText(_path, "");
				}
				File.AppendAllText(_path, $"{DateTime.Now:HH:mm:ss.fff} {msg}{Environment.NewLine}");
			}
			catch
			{
			}
		}
	}
}
