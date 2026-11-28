using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using CppSpy.App.ViewModels;
using CppSpy.Core;

namespace CppSpy.App.Views;

public partial class HexView : UserControl
{
	private readonly BinaryImage _image;

	private HexRowList _rows;

	public event Action<long>? OffsetSelected;

	public event Action<long>? PatchRequested;

	public HexView(BinaryImage image)
	{
		InitializeComponent();
		_image = image;
		_rows = new HexRowList(image);
		List.ItemsSource = _rows;
	}

	public void GoToOffset(long offset)
	{
		if (_rows.Count != 0)
		{
			int num = (int)Math.Clamp(offset / 16, 0L, _rows.Count - 1);
			object obj = _rows[num];
			List.SelectedItem = obj;
			List.ScrollIntoView(_rows[Math.Min(num + 8, _rows.Count - 1)]);
			List.ScrollIntoView(obj);
			this.OffsetSelected?.Invoke(offset);
		}
	}

	public void Refresh()
	{
		long? num = (List.SelectedItem as HexRow)?.Offset;
		_rows = new HexRowList(_image);
		List.ItemsSource = _rows;
		if (num.HasValue)
		{
			long valueOrDefault = num.GetValueOrDefault();
			GoToOffset(valueOrDefault);
		}
	}

	private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (List.SelectedItem is HexRow hexRow)
		{
			this.OffsetSelected?.Invoke(hexRow.Offset);
		}
	}

	private void OnPatch(object sender, RoutedEventArgs e)
	{
		if (List.SelectedItem is HexRow hexRow)
		{
			this.PatchRequested?.Invoke(hexRow.Offset);
		}
	}

	private void OnCopyRow(object sender, RoutedEventArgs e)
	{
		if (!(List.SelectedItem is HexRow hexRow))
		{
			return;
		}
		try
		{
			Clipboard.SetText(hexRow.Text);
		}
		catch (ExternalException)
		{
		}
	}
}
