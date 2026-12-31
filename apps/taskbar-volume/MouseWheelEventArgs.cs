using System;
using System.Drawing;

namespace TaskbarVolumeControl;

internal class MouseWheelEventArgs : EventArgs
{
	public Point Location { get; set; }

	public int Delta { get; set; }
}
