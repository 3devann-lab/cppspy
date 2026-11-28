using System;

namespace CppSpy.Core;

public static class PathDisplay
{
	private static readonly string? HomeDir;

	public static string Mask(string? path)
	{
		if (string.IsNullOrEmpty(path) || HomeDir == null)
		{
			return path ?? "";
		}
		if (path.Length > HomeDir.Length && path.StartsWith(HomeDir, StringComparison.OrdinalIgnoreCase) && (path[HomeDir.Length] == '\\' || path[HomeDir.Length] == '/'))
		{
			return "~" + path.Substring(HomeDir.Length);
		}
		if (!string.Equals(path, HomeDir, StringComparison.OrdinalIgnoreCase))
		{
			return path;
		}
		return "~";
	}

	public static string Expand(string? displayPath)
	{
		if (string.IsNullOrEmpty(displayPath) || HomeDir == null)
		{
			return displayPath ?? "";
		}
		if (displayPath == "~")
		{
			return HomeDir;
		}
		if (displayPath.Length > 1 && displayPath[0] == '~' && (displayPath[1] == '\\' || displayPath[1] == '/'))
		{
			return HomeDir + displayPath.Substring(1);
		}
		return displayPath;
	}

	static PathDisplay()
	{
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		HomeDir = ((folderPath != null && folderPath.Length > 0) ? folderPath.TrimEnd('\\', '/') : null);
	}
}
