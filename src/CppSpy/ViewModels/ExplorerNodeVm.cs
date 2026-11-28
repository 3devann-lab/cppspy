using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Media;
using CppSpy.App.Services;
using CppSpy.Core.Explorer;

namespace CppSpy.App.ViewModels;

public sealed class ExplorerNodeVm : INotifyPropertyChanged
{
	private static readonly ExplorerNodeVm PlaceholderNode = new ExplorerNodeVm(null);

	private bool _expanded;

	private bool _loaded;

	private bool _selected;

	private bool _multiSelected;

	public ExplorerNode? Model { get; }

	public string Title => Model?.Title ?? "…";

	public string? Detail => Model?.Detail;

	public string Letter { get; } = "";

	public Brush BadgeBrush { get; } = Brushes.Transparent;

	public bool HasBadge => Letter.Length > 0;

	public bool IsGroup
	{
		get
		{
			ExplorerNode model = Model;
			if (model != null)
			{
				NodeKind kind = model.Kind;
				if ((uint)kind <= 1u)
				{
					return true;
				}
			}
			return false;
		}
	}

	public ObservableCollection<ExplorerNodeVm> Children { get; } = new ObservableCollection<ExplorerNodeVm>();

	public bool IsExpanded
	{
		get
		{
			return _expanded;
		}
		set
		{
			if (_expanded != value)
			{
				_expanded = value;
				if (value)
				{
					Load();
				}
				this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("IsExpanded"));
			}
		}
	}

	public bool IsSelected
	{
		get
		{
			return _selected;
		}
		set
		{
			if (_selected != value)
			{
				_selected = value;
				this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("IsSelected"));
			}
		}
	}

	public bool IsMultiSelected
	{
		get
		{
			return _multiSelected;
		}
		set
		{
			if (_multiSelected != value)
			{
				_multiSelected = value;
				this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("IsMultiSelected"));
			}
		}
	}

	public event PropertyChangedEventHandler? PropertyChanged;

	public ExplorerNodeVm(ExplorerNode? model)
	{
		Model = model;
		if (model != null)
		{
			NodeStyle.Badge badge = NodeStyle.For(model.Kind);
			Letter = badge.Letter;
			BadgeBrush = badge.Fill;
			if (model.HasChildren)
			{
				Children.Add(PlaceholderNode);
			}
			_expanded = model.Expanded && model.HasChildren;
			if (_expanded)
			{
				Load();
			}
		}
	}

	private void Load()
	{
		if (_loaded || Model == null)
		{
			return;
		}
		_loaded = true;
		Children.Clear();
		foreach (ExplorerNode item in Model.LoadChildren())
		{
			Children.Add(new ExplorerNodeVm(item));
		}
	}
}
