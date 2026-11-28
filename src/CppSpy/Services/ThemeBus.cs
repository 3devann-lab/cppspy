using System;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace CppSpy.App.Services;

public static class ThemeBus
{
	public static bool IsDark { get; private set; }

	public static event Action? Changed;

	public static void Update(FrameworkElement probe)
	{
		Color color = (TextElement.GetForeground(probe) as SolidColorBrush)?.Color ?? Colors.Black;
		bool flag = (color.R + color.G + color.B) / 3 > 128;
		if (flag != IsDark || ThemeBus.Changed != null)
		{
			IsDark = flag;
			ThemeBus.Changed?.Invoke();
		}
	}

	public static void ForceRefresh()
	{
		ThemeBus.Changed?.Invoke();
	}
}
