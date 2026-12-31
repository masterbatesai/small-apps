using System;
using System.Threading;
using System.Windows.Forms;

namespace TaskbarVolumeControl;

internal static class Program
{
	[STAThread]
	private static void Main()
	{
		bool createdNew;
		using (new Mutex(initiallyOwned: true, "TaskbarVolumeControl_SingleInstance", out createdNew))
		{
			if (createdNew)
			{
				Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
				Application.EnableVisualStyles();
				Application.SetCompatibleTextRenderingDefault(defaultValue: false);
				Application.Run(new VolumeControlContext());
			}
		}
	}
}
