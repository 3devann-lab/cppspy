using System.Windows.Media;
using CppSpy.App.Services;

namespace CppSpy.App.Dialogs;

public sealed record PaletteItem(string Title, string? Detail, NodeStyle.Badge Badge, object? Tag)
{
	public string Letter => Badge.Letter;

	public Brush Fill => Badge.Fill;

	public bool HasBadge => Badge.Letter.Length > 0;
}
