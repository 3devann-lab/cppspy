using System.Collections.Generic;
using CppSpy.Core;

namespace CppSpy.App.ViewModels;

public sealed class NavigatorModel
{
	public required IReadOnlyList<NavNode> Roots { get; init; }

	public required IReadOnlyDictionary<Function, NavNode> FunctionNodes { get; init; }

	public required NavNode BookmarkGroup { get; init; }
}
