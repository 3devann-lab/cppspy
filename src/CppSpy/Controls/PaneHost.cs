using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CppSpy.App.Controls;

public sealed class PaneHost : Grid
{
	public bool Stacked { get; set; }

	public void SetPanes(IReadOnlyList<(string Title, UIElement Content)> panes)
	{
		base.Children.Clear();
		base.RowDefinitions.Clear();
		base.ColumnDefinitions.Clear();
		if (panes.Count == 0)
		{
			return;
		}
		GridLength gridLength = new GridLength(1.0, GridUnitType.Star);
		switch (panes.Count)
		{
		case 1:
			base.RowDefinitions.Add(new RowDefinition
			{
				Height = gridLength
			});
			base.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = gridLength
			});
			Place(Wrap(panes[0]), 0, 0);
			break;
		case 2:
			if (Stacked)
			{
				base.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = gridLength
				});
				base.RowDefinitions.Add(new RowDefinition
				{
					Height = gridLength,
					MinHeight = 80.0
				});
				base.RowDefinitions.Add(new RowDefinition
				{
					Height = GridLength.Auto
				});
				base.RowDefinitions.Add(new RowDefinition
				{
					Height = gridLength,
					MinHeight = 80.0
				});
				Place(Wrap(panes[0]), 0, 0);
				base.Children.Add(HSplit(1, 0));
				Place(Wrap(panes[1]), 2, 0);
			}
			else
			{
				base.RowDefinitions.Add(new RowDefinition
				{
					Height = gridLength
				});
				base.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = gridLength,
					MinWidth = 160.0
				});
				base.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = GridLength.Auto
				});
				base.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = gridLength,
					MinWidth = 160.0
				});
				Place(Wrap(panes[0]), 0, 0);
				base.Children.Add(VSplit(1, 0));
				Place(Wrap(panes[1]), 0, 2);
			}
			break;
		default:
			base.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = gridLength,
				MinWidth = 160.0
			});
			base.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			base.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = gridLength,
				MinWidth = 160.0
			});
			base.RowDefinitions.Add(new RowDefinition
			{
				Height = gridLength,
				MinHeight = 80.0
			});
			base.RowDefinitions.Add(new RowDefinition
			{
				Height = GridLength.Auto
			});
			base.RowDefinitions.Add(new RowDefinition
			{
				Height = gridLength,
				MinHeight = 80.0
			});
			Place(Wrap(panes[0]), 0, 0);
			Place(Wrap(panes[1]), 0, 2);
			Place(Wrap(panes[2]), 2, 0);
			if (panes.Count > 3)
			{
				Place(Wrap(panes[3]), 2, 2);
			}
			base.Children.Add(VSplit(1, 0, 3));
			base.Children.Add(HSplit(1, 0, 3));
			break;
		}
		static GridSplitter HSplit(int row, int col, int colSpan = 1)
		{
			return new GridSplitter
			{
				Height = 5.0,
				VerticalAlignment = VerticalAlignment.Stretch,
				HorizontalAlignment = HorizontalAlignment.Stretch,
				Background = Brushes.Transparent,
				ResizeBehavior = GridResizeBehavior.PreviousAndNext
			}.With(delegate(GridSplitter g)
			{
				Grid.SetRow(g, row);
				Grid.SetColumn(g, col);
				Grid.SetColumnSpan(g, colSpan);
			});
		}
		void Place(UIElement e, int row, int col)
		{
			Grid.SetRow(e, row);
			Grid.SetColumn(e, col);
			base.Children.Add(e);
		}
		static GridSplitter VSplit(int col, int row, int rowSpan = 1)
		{
			return new GridSplitter
			{
				Width = 5.0,
				HorizontalAlignment = HorizontalAlignment.Stretch,
				Background = Brushes.Transparent,
				ResizeBehavior = GridResizeBehavior.PreviousAndNext
			}.With(delegate(GridSplitter g)
			{
				Grid.SetColumn(g, col);
				Grid.SetRow(g, row);
				Grid.SetRowSpan(g, rowSpan);
			});
		}
		static UIElement Wrap((string Title, UIElement Content) p)
		{
			DockPanel dockPanel = new DockPanel();
			Border border = new Border
			{
				BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0),
				Padding = new Thickness(10.0, 3.0, 10.0, 3.0)
			};
			border.SetResourceReference(Border.BorderBrushProperty, SystemColors.ControlLightBrushKey);
			border.Child = new TextBlock
			{
				Text = p.Title,
				FontSize = 11.0,
				FontWeight = FontWeights.SemiBold,
				Opacity = 0.7
			};
			DockPanel.SetDock(border, Dock.Top);
			dockPanel.Children.Add(border);
			dockPanel.Children.Add(p.Content);
			return dockPanel;
		}
	}
}
