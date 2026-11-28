using System;
using System.Collections.Generic;
using System.Linq;
using CppSpy.Core;
using CppSpy.Core.Analysis;

namespace CppSpy.App.ViewModels;

public static class NavigatorBuilder
{
	private const int MaxStringPreview = 100;

	public static NavigatorModel Build(BinaryImage image, IReadOnlyList<Bookmark> bookmarks, string? filter = null)
	{
		bool filtering = !string.IsNullOrEmpty(filter);
		Dictionary<Function, NavNode> fnNodes = new Dictionary<Function, NavNode>();
		List<NavNode> list = new List<NavNode>();
		List<Section> list2 = image.Sections.Where((Section s) => s.Name.Length > 0 && Match(s.Name)).ToList();
		list.Add(Group(Count("Sections", list2.Count, image.Sections.Count((Section s) => s.Name.Length > 0)), list2.Select((Section s) => new NavNode(s.Name, s, $"{s.Addr:X8}  {s.Size:X}  {s.Flags}"))));
		List<Segment> list3 = image.Segments.Where((Segment s) => Match(s.Type)).ToList();
		list.Add(Group(Count("Segments", list3.Count, image.Segments.Count), list3.Select((Segment s) => new NavNode(s.Type, s, $"{s.Addr:X8}  {s.MemSize:X}  {s.Flags}"))));
		List<Function> list4 = image.Functions.Where((Function f) => Match(f.DisplayName) || Match(f.Name)).ToList();
		NavNode item = Group(Count("Functions", list4.Count, image.Functions.Count), list4.Select(delegate(Function f)
		{
			NavNode navNode2 = new NavNode(f.DisplayName, f, $"{f.Addr:X8}");
			fnNodes[f] = navNode2;
			return navNode2;
		}), expand: true);
		list.Add(item);
		List<Symbol> list5 = image.Imports.Where((Symbol s) => Match(s.DisplayName)).ToList();
		list.Add(Group(Count("Imports", list5.Count, image.Imports.Count), list5.Select((Symbol s) => new NavNode(s.DisplayName, s, s.Library))));
		List<Symbol> list6 = image.Exports.Where((Symbol s) => Match(s.DisplayName)).ToList();
		list.Add(Group(Count("Exports", list6.Count, image.Exports.Count), list6.Select((Symbol s) => new NavNode(s.DisplayName, s, $"{s.Addr:X8}"))));
		List<DetectedString> list7 = image.Strings.Where((DetectedString s) => Match(s.Text)).ToList();
		list.Add(Group(Count("Strings", list7.Count, image.Strings.Count), list7.Select((DetectedString s) => new NavNode(Preview(s.Text), s, $"{s.Addr:X8}"))));
		List<JniEntry> list8 = image.JniEntries.Where((JniEntry e) => Match(e.Description) || Match(e.SymbolName)).ToList();
		List<DetectedString> list9 = (from s in JniDetector.SignatureStrings(image)
			where Match(s.Text)
			select s).ToList();
		if (image.JniEntries.Count > 0 || list9.Count > 0)
		{
			NavNode item2 = Group($"JNI ({list8.Count + list9.Count})", list8.Select((JniEntry e) => new NavNode(e.Description, e, $"{e.Addr:X8}")).Concat(list9.Select((DetectedString s) => new NavNode("sig: " + s.Text, s, $"{s.Addr:X8}"))));
			list.Add(item2);
		}
		NavNode navNode = new NavNode("Bookmarks");
		FillBookmarks(navNode, bookmarks);
		list.Add(navNode);
		if (image.Libraries.Count > 0)
		{
			list.Add(Group($"Libraries ({image.Libraries.Count})", image.Libraries.Select((string l) => new NavNode(l))));
		}
		return new NavigatorModel
		{
			Roots = list,
			FunctionNodes = fnNodes,
			BookmarkGroup = navNode
		};
		string Count(string name, int shown, int total)
		{
			if (filtering)
			{
				return $"{name} ({shown:N0} of {total:N0})";
			}
			return $"{name} ({total:N0})";
		}
		NavNode Group(string title, IEnumerable<NavNode> children, bool expand = false)
		{
			NavNode navNode2 = new NavNode(title)
			{
				IsExpanded = (expand || filtering)
			};
			foreach (NavNode child in children)
			{
				navNode2.Children.Add(child);
			}
			if (filtering)
			{
				navNode2.IsExpanded = navNode2.Children.Count > 0;
			}
			return navNode2;
		}
		bool Match(string s)
		{
			if (!string.IsNullOrEmpty(filter))
			{
				return s.Contains(filter, StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
	}

	public static void FillBookmarks(NavNode group, IReadOnlyList<Bookmark> bookmarks)
	{
		group.Children.Clear();
		foreach (Bookmark bookmark in bookmarks)
		{
			group.Children.Add(new NavNode(bookmark.Label, bookmark, $"{bookmark.Addr:X8}"));
		}
		group.Header = $"Bookmarks ({bookmarks.Count})";
		group.IsExpanded = bookmarks.Count > 0;
	}

	private static string Preview(string text)
	{
		string text2 = text.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "\\r")
			.Replace("\n", "\\n");
		if (text2.Length > 100)
		{
			return text2.Substring(0, 100) + "...";
		}
		return text2;
	}
}
