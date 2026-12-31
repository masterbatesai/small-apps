namespace TaskbarVolumeControl;

internal class TaskbarTarget
{
	public string DisplayName { get; set; } = "";


	public int ProcessId { get; set; }

	public string ProcessName { get; set; } = "";


	public string? ExePath { get; set; }
}
