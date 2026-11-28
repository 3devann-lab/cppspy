using System.Windows.Media;
using CppSpy.Core.Explorer;

namespace CppSpy.App.Services;

public static class NodeStyle
{
	public readonly record struct Badge(string Letter, Brush Fill);

	private static readonly Brush Blue = B(59, 130, 214);

	private static readonly Brush DarkBlue = B(47, 98, 168);

	private static readonly Brush Green = B(46, 158, 107);

	private static readonly Brush Purple = B(154, 107, 209);

	private static readonly Brush Orange = B(217, 142, 43);

	private static readonly Brush Teal = B(31, 166, 179);

	private static readonly Brush Pink = B(200, 90, 148);

	private static readonly Brush Sky = B(79, 159, 208);

	private static readonly Brush Lime = B(94, 168, 69);

	private static readonly Brush Gray = B(119, 127, 140);

	private static readonly Brush Red = B(201, 91, 79);

	private static readonly Brush Gold = B(201, 162, 34);

	private static readonly Badge None = new Badge("", Brushes.Transparent);

	private static Brush B(byte r, byte g, byte b)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromRgb(r, g, b));
		solidColorBrush.Freeze();
		return solidColorBrush;
	}

	public static Badge For(NodeKind kind)
	{
		return kind switch
		{
			NodeKind.Group => None, 
			NodeKind.Page => new Badge("…", Gray), 
			NodeKind.Assembly => new Badge("A", Purple), 
			NodeKind.Namespace => new Badge("{}", Gray), 
			NodeKind.Class => new Badge("C", Blue), 
			NodeKind.StaticClass => new Badge("C", DarkBlue), 
			NodeKind.Struct => new Badge("S", Green), 
			NodeKind.Interface => new Badge("I", Purple), 
			NodeKind.Enum => new Badge("E", Orange), 
			NodeKind.Delegate => new Badge("D", Teal), 
			NodeKind.Script => new Badge("C#", Blue), 
			NodeKind.Method => new Badge("ƒ", Pink), 
			NodeKind.Constructor => new Badge("+", Pink), 
			NodeKind.GenericMethod => new Badge("ƒ", Purple), 
			NodeKind.Field => new Badge("F", Sky), 
			NodeKind.Property => new Badge("P", Lime), 
			NodeKind.Event => new Badge("V", Gold), 
			NodeKind.Function => new Badge("ƒ", Blue), 
			NodeKind.PltStub => new Badge("→", Gray), 
			NodeKind.String => new Badge("\"", Teal), 
			NodeKind.Literal => new Badge("\"", Green), 
			NodeKind.Section => new Badge("§", Gray), 
			NodeKind.Segment => new Badge("▭", Gray), 
			NodeKind.Import => new Badge("↓", Orange), 
			NodeKind.Export => new Badge("↑", Green), 
			NodeKind.Library => new Badge("L", Gray), 
			NodeKind.Jni => new Badge("J", Red), 
			NodeKind.Bookmark => new Badge("★", Gold), 
			NodeKind.Patch => new Badge("✎", Orange), 
			NodeKind.Secret => new Badge("!", Red), 
			_ => None, 
		};
	}
}
