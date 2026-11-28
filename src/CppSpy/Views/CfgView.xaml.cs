using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using CppSpy.Core;
using CppSpy.Core.Analysis;

namespace CppSpy.App.Views;

public partial class CfgView : UserControl
{
	private const double CodeFontSize = 12.0;

	private const double LineHeight = 16.0;

	private const double PadX = 10.0;

	private const double PadY = 6.0;

	private const double Lane = 14.0;

	private static readonly Typeface Mono = new Typeface("Cascadia Mono, Consolas, Courier New");

	private static readonly Brush Taken = new SolidColorBrush(Color.FromRgb(60, 168, 74));

	private static readonly Brush NotTaken = new SolidColorBrush(Color.FromRgb(224, 85, 79));

	private static readonly Brush Plain = new SolidColorBrush(Color.FromRgb(59, 143, 232));

	private static readonly Brush Switch = new SolidColorBrush(Color.FromRgb(168, 107, 214));

	private readonly Workspace _ws;

	private double _zoom = 1.0;

	public Function Function { get; }

	public event Action<ulong>? Navigate;

	public CfgView(Workspace ws, Function fn)
	{
		InitializeComponent();
		_ws = ws;
		Function = fn;
		Rebuild();
	}

	public void Rebuild()
	{
		Graph.Children.Clear();
		Result<Function> result = Analyzer.Prepare(_ws.Image, Function);
		if (!result.IsOk)
		{
			Info.Text = result.Error;
			return;
		}
		BasicBlockBuilder.Build(Function);
		List<BasicBlock> basicBlocks = Function.BasicBlocks;
		double charWidth = new FormattedText("M", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 12.0, Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip).WidthIncludingTrailingWhitespace;
		Dictionary<ulong, List<string>> lines = basicBlocks.ToDictionary((BasicBlock b) => b.Start, (BasicBlock b) => b.Instructions.Select(Line).ToList());
		GraphLayoutResult graphLayoutResult = GraphLayout.Compute(basicBlocks, Measure);
		Dictionary<ulong, LayoutNode> dictionary = graphLayoutResult.Nodes.ToDictionary((LayoutNode n) => n.Id);
		double outsideX = graphLayoutResult.Width + 30.0;
		foreach (LayoutEdge edge in graphLayoutResult.Edges)
		{
			if (dictionary.TryGetValue(edge.From, out var value) && dictionary.TryGetValue(edge.To, out var value2))
			{
				AddEdge(edge, value, value2, outsideX);
			}
		}
		foreach (LayoutNode node in graphLayoutResult.Nodes)
		{
			TextBlock textBlock = new TextBlock
			{
				Text = string.Join("\n", lines[node.Id]),
				FontFamily = Mono.FontFamily,
				FontSize = 12.0,
				LineHeight = 16.0,
				LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
				Margin = new Thickness(10.0, 6.0, 10.0, 6.0)
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, SystemColors.ControlTextBrushKey);
			Border border = new Border
			{
				Width = node.Width,
				Height = node.Height,
				Child = textBlock,
				BorderThickness = new Thickness(1.2),
				CornerRadius = new CornerRadius(3.0),
				Cursor = Cursors.Hand,
				ToolTip = $"Block 0x{node.Id:X}"
			};
			border.SetResourceReference(Border.BackgroundProperty, SystemColors.ControlBrushKey);
			border.SetResourceReference(Border.BorderBrushProperty, SystemColors.ControlDarkBrushKey);
			ulong id = node.Id;
			border.MouseLeftButtonDown += delegate
			{
				this.Navigate?.Invoke(id);
			};
			Canvas.SetLeft(border, node.X);
			Canvas.SetTop(border, node.Y);
			Panel.SetZIndex(border, 1);
			Graph.Children.Add(border);
		}
		int val = graphLayoutResult.Edges.Count((LayoutEdge e) => e.Lane >= 0);
		Graph.Width = graphLayoutResult.Width + 60.0 + 14.0 * (double)Math.Max(val, 1);
		Graph.Height = graphLayoutResult.Height + 20.0;
		Info.Text = $"{Function.DisplayName}: {basicBlocks.Count} blocks, {graphLayoutResult.Edges.Count} edges";
		base.Dispatcher.BeginInvoke(new Action(FitIfLarge), DispatcherPriority.Loaded);
		string Line(Instruction i)
		{
			string valueOrDefault = _ws.Image.Comments.GetValueOrDefault(i.Addr);
			string value3 = ((valueOrDefault != null && valueOrDefault.Length > 0) ? ("  ; " + valueOrDefault) : "");
			return $"{i.Addr:X}  {i.Mnemonic,-6} {i.OpStr}{value3}";
		}
		(double, double) Measure(BasicBlock b)
		{
			List<string> list = lines[b.Start];
			return ((double)list.Max((string s) => s.Length) * charWidth + 20.0 + 16.0, (double)list.Count * 16.0 + 12.0 + 4.0);
		}
	}

	private void AddEdge(LayoutEdge e, LayoutNode a, LayoutNode b, double outsideX)
	{
		Brush brush = e.Kind switch
		{
			EdgeKind.ConditionalTrue => Taken, 
			EdgeKind.ConditionalFalse => NotTaken, 
			EdgeKind.Indirect => Switch, 
			_ => Plain, 
		};
		Point startPoint = new Point(a.X + a.Width / 2.0, a.Y + a.Height);
		Point point = new Point(b.X + b.Width / 2.0, b.Y);
		PathFigure pathFigure = new PathFigure
		{
			StartPoint = startPoint
		};
		if (e.Lane < 0)
		{
			double num = Math.Max(24.0, (point.Y - startPoint.Y) / 2.0);
			pathFigure.Segments.Add(new BezierSegment(new Point(startPoint.X, startPoint.Y + num), new Point(point.X, point.Y - num), point, isStroked: true));
		}
		else
		{
			double x = outsideX + (double)e.Lane * 14.0;
			pathFigure.Segments.Add(new BezierSegment(new Point(startPoint.X, startPoint.Y + 20.0), new Point(x, startPoint.Y + 20.0), new Point(x, (startPoint.Y + point.Y) / 2.0), isStroked: true));
			pathFigure.Segments.Add(new BezierSegment(new Point(x, point.Y - 20.0), new Point(point.X, point.Y - 20.0), point, isStroked: true));
		}
		Graph.Children.Add(new Path
		{
			Data = new PathGeometry(new PathFigure[1] { pathFigure }),
			Stroke = brush,
			StrokeThickness = 1.6,
			StrokeDashArray = ((e.IsBack || e.Kind == EdgeKind.Indirect) ? new DoubleCollection { 4.0, 3.0 } : null)
		});
		Graph.Children.Add(new Polygon
		{
			Points = new PointCollection
			{
				point,
				new Point(point.X - 5.0, point.Y - 9.0),
				new Point(point.X + 5.0, point.Y - 9.0)
			},
			Fill = brush
		});
	}

	private void SetZoom(double z)
	{
		_zoom = Math.Clamp(z, 0.02, 3.0);
		ScaleTransform scale = Scale;
		double scaleX = (Scale.ScaleY = _zoom);
		scale.ScaleX = scaleX;
		ZoomText.Text = $"{_zoom:P0}";
	}

	private void FitIfLarge()
	{
		Host.UpdateLayout();
		double num = Graph.Width + 48.0;
		double num2 = Graph.Height + 48.0;
		double num3 = Math.Min(Scroll.ViewportWidth / num, Scroll.ViewportHeight / num2);
		if (num3 > 0.0 && num3 < 1.0)
		{
			SetZoom(num3);
		}
		else
		{
			SetZoom(1.0);
		}
	}

	private void OnFit(object sender, RoutedEventArgs e)
	{
		FitIfLarge();
	}

	private void OnZoomIn(object sender, RoutedEventArgs e)
	{
		SetZoom(_zoom * 1.25);
	}

	private void OnZoomOut(object sender, RoutedEventArgs e)
	{
		SetZoom(_zoom / 1.25);
	}

	private void OnWheel(object sender, MouseWheelEventArgs e)
	{
		if ((Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.None)
		{
			SetZoom((e.Delta > 0) ? (_zoom * 1.1) : (_zoom / 1.1));
			e.Handled = true;
		}
	}
}
