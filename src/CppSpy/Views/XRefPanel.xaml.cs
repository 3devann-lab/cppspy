using System;
using System.CodeDom.Compiler;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using CppSpy.Core;

namespace CppSpy.App.Views;

public partial class XRefPanel : UserControl
{

	public event Action<ulong>? Navigate;

	public XRefPanel()
	{
		InitializeComponent();
	}

	public void Clear()
	{
		Title.Text = "Cross-references";
		ListView toList = ToList;
		IEnumerable itemsSource = (FromList.ItemsSource = null);
		toList.ItemsSource = itemsSource;
		ToHeader.Text = "Referenced from (0)";
		FromHeader.Text = "References (0)";
	}

	public void Show(BinaryImage image, string title, IEnumerable<XRef> to, IEnumerable<XRef> from)
	{
		Title.Text = title;
		Title.ToolTip = title;
		List<XRefRow> list = (from x in to
			orderby x.Src
			select new XRefRow(x.Src, x.Src.ToString("X8"), x.Kind.ToString(), image.Describe(x.Src) ?? "")).ToList();
		List<XRefRow> list2 = (from x in @from
			orderby x.Src, x.Dst
			select new XRefRow(x.Dst, x.Dst.ToString("X8"), x.Kind.ToString(), image.Describe(x.Dst) ?? "")).ToList();
		ToList.ItemsSource = list;
		FromList.ItemsSource = list2;
		ToHeader.Text = $"Referenced from ({list.Count:N0})";
		FromHeader.Text = $"References ({list2.Count:N0})";
	}

	private void OnToDoubleClick(object sender, MouseButtonEventArgs e)
	{
		if (ToList.SelectedItem is XRefRow xRefRow)
		{
			this.Navigate?.Invoke(xRefRow.Addr);
		}
	}

	private void OnFromDoubleClick(object sender, MouseButtonEventArgs e)
	{
		if (FromList.SelectedItem is XRefRow xRefRow)
		{
			this.Navigate?.Invoke(xRefRow.Addr);
		}
	}
}
