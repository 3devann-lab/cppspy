using System.Collections.ObjectModel;
using System.ComponentModel;

namespace CppSpy.App.ViewModels;

public sealed class NavNode : INotifyPropertyChanged
{
	private string _header;

	public string Header
	{
		get
		{
			return _header;
		}
		set
		{
			if (!(_header == value))
			{
				_header = value;
				this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Header"));
			}
		}
	}

	public string? Detail { get; }

	public object? Tag { get; }

	public bool IsGroup => Tag == null;

	public bool IsExpanded { get; set; }

	public ObservableCollection<NavNode> Children { get; } = new ObservableCollection<NavNode>();

	public event PropertyChangedEventHandler? PropertyChanged;

	public NavNode(string header, object? tag = null, string? detail = null)
	{
		_header = header;
		Tag = tag;
		Detail = detail;
	}
}
