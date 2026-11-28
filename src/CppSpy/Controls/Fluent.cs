using System;

namespace CppSpy.App.Controls;

internal static class Fluent
{
	public static T With<T>(this T value, Action<T> configure)
	{
		configure(value);
		return value;
	}
}
