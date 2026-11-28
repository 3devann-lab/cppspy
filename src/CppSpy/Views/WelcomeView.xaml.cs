using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using CppSpy.Core;

namespace CppSpy.App.Views;

public partial class WelcomeView : UserControl
{

	public event Action? OpenRequested;

	public event Action? OpenProjectRequested;

	public event Action<string>? RecentRequested;

	public WelcomeView()
	{
		InitializeComponent();
	}

	public void SetRecent(IEnumerable<string> paths)
	{
		var list = (from p in paths
			select new
			{
				Path = p,
				Name = Path.GetFileName(p),
				Folder = PathDisplay.Mask(Path.GetDirectoryName(p))
			} into i
			where i.Name.Length > 0
			select i).Take(8).ToList();
		RecentList.ItemsSource = list;
		RecentTitle.Visibility = ((list.Count == 0) ? Visibility.Collapsed : Visibility.Visible);
	}

	private void OnOpen(object sender, RoutedEventArgs e)
	{
		this.OpenRequested?.Invoke();
	}

	private void OnOpenProject(object sender, RoutedEventArgs e)
	{
		this.OpenProjectRequested?.Invoke();
	}

	private void OnRecent(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: string tag } && File.Exists(tag))
		{
			this.RecentRequested?.Invoke(tag);
		}
	}
}
