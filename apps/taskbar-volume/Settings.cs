using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TaskbarVolumeControl;

internal class Settings
{
	private static readonly string SettingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskbarVolumeControl", "settings.json");

	public float VolumeStep { get; set; } = 0.02f;


	public int ThrottleMs { get; set; } = 50;


	public string PopupPosition { get; set; } = "BottomRight";


	[JsonIgnore]
	public bool ShowDebugOutput { get; set; }

	public static Settings Load()
	{
		try
		{
			if (File.Exists(SettingsPath))
			{
				return JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath)) ?? new Settings();
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("Failed to load settings: " + ex.Message);
		}
		return new Settings();
	}

	public void Save()
	{
		try
		{
			string directoryName = Path.GetDirectoryName(SettingsPath);
			if (!Directory.Exists(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			JsonSerializerOptions options = new JsonSerializerOptions
			{
				WriteIndented = true
			};
			string contents = JsonSerializer.Serialize(this, options);
			File.WriteAllText(SettingsPath, contents);
		}
		catch (Exception ex)
		{
			Console.WriteLine("Failed to save settings: " + ex.Message);
		}
	}

	public int GetVolumeStepPercent()
	{
		return (int)(VolumeStep * 100f);
	}

	public void SetVolumeStepPercent(int percent)
	{
		VolumeStep = (float)Math.Clamp(percent, 1, 20) / 100f;
	}
}
